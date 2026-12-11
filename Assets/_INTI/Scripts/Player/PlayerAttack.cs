using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using INTI.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 4: combate con combos.
    /// Clic izquierdo = golpes ligeros encadenados (combo del arma).
    /// Clic derecho   = golpe fuerte.
    ///
    /// Flujo en red:
    ///  1. El dueño decide el golpe (con buffer de input) y lo muestra al instante.
    ///  2. Le pide el golpe al servidor (ServerRpc).
    ///  3. El servidor valida los tiempos, espera la preparación y calcula los impactos
    ///     con un barrido en arco frente al jugador. Solo el servidor aplica daño.
    ///  4. Los demás clientes ven la animación del golpe (ObserversRpc).
    /// </summary>
    public class PlayerAttack : NetworkBehaviour
    {
        private const byte HeavyId = 255;

        [SerializeField] private WeaponData weapon;
        [SerializeField] private Animator animator;
        [Header("Resistencia")]
        [SerializeField] private float lightStaminaCost = 10f;
        [SerializeField] private float heavyStaminaCost = 25f;

        [Tooltip("Dibuja la zona de impacto en la vista Scene mientras juegas.")]
        [SerializeField] private bool debugDraw = true;

        private PlayerMovement _movement;
        private PlayerStamina _stamina;
        private PlayerDefense _defense;
        private INTI.Magic.PlayerMagic _magic;
        private CharacterAnimation _anim;
        private PlayerBuilder _builder;
        private ThirdPersonCamera _camera;

        // Estado local (dueño)
        private int _comboStep = -1;
        private float _canChainAt;      // desde aquí se puede lanzar el siguiente golpe
        private float _comboExpiresAt;  // después de esto, el combo vuelve al inicio
        private float _lockedUntil;     // movimiento reducido hasta aquí
        private bool _bufferedLight;
        private bool _bufferedHeavy;
        private float _bufferExpiresAt;

        // Estado en el servidor
        private float _serverBusyUntil;

        // Visual
        private Transform _weaponPivot;
        private Coroutine _swing;
        private readonly Collider[] _overlap = new Collider[32];

        public bool IsAttacking => Time.time < _lockedUntil;
        /// <summary>True cuando ya pasó la parte "comprometida" del golpe (se puede esquivar).</summary>
        public bool CanBeCancelled => Time.time >= _canChainAt;
        public WeaponData Weapon => CurrentWeapon;

        // Sin la espada en la mano se pelea a puñetazos
        private WeaponData _fists;
        private PlayerInventory _inventory;
        private WeaponData CurrentWeapon
        {
            get
            {
                if (_inventory == null) return weapon;
                if (_fists == null) _fists = WeaponData.CreateFists();
                return _inventory.IsArmed ? weapon : _fists;
            }
        }

        private void Awake()
        {
            if (weapon == null) weapon = WeaponData.CreateDefaultSword();
            _inventory = GetComponent<PlayerInventory>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _movement = GetComponent<PlayerMovement>();
            _stamina = GetComponent<PlayerStamina>();
            _defense = GetComponent<PlayerDefense>();
            _magic = GetComponent<INTI.Magic.PlayerMagic>();
            _anim = GetComponent<CharacterAnimation>();
            _builder = GetComponent<PlayerBuilder>();
            BuildPlaceholderWeapon();
        }

        // ------------------------------------------------------------------ Input (dueño)

        // La espada se ve en la mano solo si está seleccionada (lo ven todos los jugadores)
        private void LateUpdate()
        {
            if (_anim != null && _inventory != null) _anim.SetPropVisible("Espada", _inventory.IsArmed);
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            // Con un menú abierto o construyendo, el clic no ataca
            bool blocked = GameUI.MenuOpen || (_builder != null && _builder.IsBuilding);
            bool cursorLocked = !blocked && Cursor.lockState == CursorLockMode.Locked;
            if (cursorLocked && mouse.leftButton.wasPressedThisFrame) Buffer(light: true);
            if (cursorLocked && mouse.rightButton.wasPressedThisFrame) Buffer(light: false);

            if (Time.time > _bufferExpiresAt) _bufferedLight = _bufferedHeavy = false;

            bool busy = _defense != null && _defense.IsBusy;
            if (Time.time >= _canChainAt && !busy)
            {
                if (_bufferedHeavy) { _bufferedHeavy = _bufferedLight = false; StartHeavy(); }
                else if (_bufferedLight) { _bufferedLight = false; StartLight(); }
            }

            // Mientras ataca: se mueve más lento y no corre
            if (_movement != null)
            {
                bool attacking = IsAttacking;
                bool blocking = _defense != null && _defense.IsBlocking; // bloqueando: lento y mirando al frente
                _movement.RunBlockedByAttack = attacking || blocking;
                _movement.RotationLocked = attacking || blocking;
                if (!attacking) _movement.SpeedMultiplier = blocking ? 0.5f : 1f;
            }
        }

        private void Buffer(bool light)
        {
            // Se guarda el clic un momento para que el combo no se sienta "duro"
            if (light) _bufferedLight = true; else _bufferedHeavy = true;
            _bufferExpiresAt = Time.time + 0.3f;
        }

        private void StartLight()
        {
            WeaponData weapon = CurrentWeapon;
            if (weapon.lightCombo == null || weapon.lightCombo.Length == 0) return;

            bool continueCombo = _comboStep >= 0 && Time.time <= _comboExpiresAt;
            _comboStep = continueCombo ? (_comboStep + 1) % weapon.lightCombo.Length : 0;
            Perform((byte)_comboStep, weapon.lightCombo[_comboStep]);
        }

        private void StartHeavy()
        {
            _comboStep = -1; // el golpe fuerte reinicia el combo
            Perform(HeavyId, CurrentWeapon.heavy);
        }

        private void Perform(byte id, AttackData attack)
        {
            // Cada golpe gasta resistencia; sin resistencia no hay golpe
            float cost = id == HeavyId ? heavyStaminaCost : lightStaminaCost;
            if (_stamina != null && !_stamina.TryConsume(cost))
            {
                _comboStep = -1;
                return;
            }

            float now = Time.time;
            _canChainAt = now + attack.windup + attack.active;
            _comboExpiresAt = now + attack.Total + CurrentWeapon.comboWindow;
            _lockedUntil = now + attack.windup + attack.active + attack.recovery * 0.6f;

            // Gira hacia donde mira la cámara al empezar el golpe
            if (_camera == null && Camera.main != null) _camera = Camera.main.GetComponent<ThirdPersonCamera>();
            float yaw = _camera != null ? _camera.Yaw : transform.eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            if (_movement != null) _movement.SpeedMultiplier = attack.moveMultiplier;

            PlayVisual(attack);
            ServerAttack(id, yaw);
        }

        // ------------------------------------------------------------------ Servidor

        [ServerRpc]
        private void ServerAttack(byte id, float yaw)
        {
            AttackData attack = GetAttack(id);
            if (attack == null) return;

            // Validación: no aceptar golpes más rápidos de lo que permite el arma (con tolerancia por latencia)
            float now = Time.time;
            if (now < _serverBusyUntil)
            {
                if (debugDraw) Debug.Log($"[Combate] Golpe rechazado (muy rápido): {attack.name}");
                return;
            }
            if (debugDraw) Debug.Log($"[Combate] Servidor recibió: {attack.name}");
            _serverBusyUntil = now + (attack.windup + attack.active) * 0.75f;

            ObserversAttack(id);
            StartCoroutine(ResolveHits(attack, yaw));
        }

        private IEnumerator ResolveHits(AttackData attack, float yaw)
        {
            var alreadyHit = new HashSet<Health>();
            yield return new WaitForSeconds(attack.windup);

            // Dos revisiones durante la ventana activa: al inicio y al final
            SweepArc(attack, yaw, alreadyHit);
            yield return new WaitForSeconds(attack.active);
            SweepArc(attack, yaw, alreadyHit);
        }

        private void SweepArc(AttackData attack, float yaw, HashSet<Health> alreadyHit)
        {
            Vector3 origin = transform.position;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            int count = Physics.OverlapSphereNonAlloc(origin, attack.range + 0.5f, _overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlap[i];
                Health target = col.GetComponentInParent<Health>();
                if (target == null || alreadyHit.Contains(target)) continue;
                if (target.transform.root == transform.root) continue;          // a uno mismo no
                if (target.GetComponentInParent<PlayerMovement>() != null) continue; // sin fuego amigo (por ahora)

                // Punto más cercano del objetivo: alcance y ángulo precisos según su tamaño
                Vector3 closest = col.ClosestPoint(origin + Vector3.up);
                Vector3 toTarget = closest - origin;
                float vertical = toTarget.y;
                toTarget.y = 0f;

                if (toTarget.magnitude > attack.range) continue;
                if (vertical < -1f || vertical > 2.5f) continue;
                if (toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(forward, toTarget) > attack.arc * 0.5f) continue;

                alreadyHit.Add(target);
                // Magia y fe: críticos, bonos de daño, robo de vida, carga del definitivo
                float dmg = _magic != null ? _magic.ServerModifyOutgoing(target, attack.damage) : attack.damage;
                target.TakeDamage(dmg, transform);
                _magic?.ServerOnHitDealt(target, dmg);
                if (debugDraw) Debug.Log($"[Combate] {attack.name} impactó a {target.name}: -{dmg:0} (vida {target.Current}/{target.Max})");
            }

            // Animales (caza): mismo alcance y ángulo
            INTI.World.WildlifeSystem.ServerHitArc(origin, forward, attack.range, attack.arc,
                attack.damage, transform);

            if (debugDraw) DrawArc(origin, forward, attack, 0.3f);
        }

        // ------------------------------------------------------------------ Otros clientes

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversAttack(byte id)
        {
            AttackData attack = GetAttack(id);
            if (attack != null) PlayVisual(attack);
        }

        private AttackData GetAttack(byte id)
        {
            WeaponData weapon = CurrentWeapon;
            if (weapon == null) return null;
            if (id == HeavyId) return weapon.heavy;
            if (weapon.lightCombo == null || id >= weapon.lightCombo.Length) return null;
            return weapon.lightCombo[id];
        }

        // ------------------------------------------------------------------ Visual

        private void PlayVisual(AttackData attack)
        {
            // Avatar: la animación dura exactamente lo que dura el golpe
            if (_anim != null && !string.IsNullOrEmpty(attack.animTrigger))
                _anim.PlayAction(attack.animTrigger, attack.windup + attack.active + attack.recovery);

            if (animator != null && animator.runtimeAnimatorController != null && !string.IsNullOrEmpty(attack.animTrigger))
                animator.SetTrigger(attack.animTrigger);

            if (_weaponPivot == null) return;
            if (_swing != null) StopCoroutine(_swing);
            _swing = StartCoroutine(Swing(attack));
        }

        private IEnumerator Swing(AttackData attack)
        {
            // Preparación: lleva el arma atrás
            float t = 0f;
            Quaternion rest = _weaponPivot.localRotation;
            Quaternion from = Quaternion.Euler(0f, attack.swingFrom, 0f);
            while (t < attack.windup)
            {
                t += Time.deltaTime;
                _weaponPivot.localRotation = Quaternion.Slerp(rest, from, t / Mathf.Max(0.01f, attack.windup));
                yield return null;
            }

            // Ventana activa: barrido rápido
            t = 0f;
            while (t < attack.active)
            {
                t += Time.deltaTime;
                float angle = Mathf.Lerp(attack.swingFrom, attack.swingTo, t / Mathf.Max(0.01f, attack.active));
                _weaponPivot.localRotation = Quaternion.Euler(0f, angle, 0f);
                yield return null;
            }

            // Recuperación: vuelve a reposo
            t = 0f;
            Quaternion end = _weaponPivot.localRotation;
            Quaternion idle = Quaternion.Euler(0f, -40f, 0f);
            while (t < attack.recovery)
            {
                t += Time.deltaTime;
                _weaponPivot.localRotation = Quaternion.Slerp(end, idle, t / Mathf.Max(0.01f, attack.recovery));
                yield return null;
            }
        }

        private void BuildPlaceholderWeapon()
        {
            _weaponPivot = new GameObject("WeaponPivot").transform;
            _weaponPivot.SetParent(transform, false);
            _weaponPivot.localPosition = new Vector3(0.2f, 0.2f, 0f);
            _weaponPivot.localRotation = Quaternion.Euler(0f, -40f, 0f);

            var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blade.name = "EspadaPlaceholder";
            Destroy(blade.GetComponent<Collider>());
            blade.transform.SetParent(_weaponPivot, false);
            blade.transform.localPosition = new Vector3(0f, 0f, 0.9f);
            blade.transform.localScale = new Vector3(0.08f, 0.08f, 1.2f);
            blade.GetComponent<Renderer>().material.color = new Color(0.75f, 0.75f, 0.8f);
        }

        private static void DrawArc(Vector3 origin, Vector3 forward, AttackData attack, float duration)
        {
            Vector3 o = origin + Vector3.up * 0.1f;
            int steps = 12;
            Vector3 prev = o + Quaternion.Euler(0f, -attack.arc * 0.5f, 0f) * forward * attack.range;
            Debug.DrawLine(o, prev, Color.red, duration);
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.Lerp(-attack.arc * 0.5f, attack.arc * 0.5f, i / (float)steps);
                Vector3 p = o + Quaternion.Euler(0f, a, 0f) * forward * attack.range;
                Debug.DrawLine(prev, p, Color.red, duration);
                prev = p;
            }
            Debug.DrawLine(o, prev, Color.red, duration);
        }
    }
}
