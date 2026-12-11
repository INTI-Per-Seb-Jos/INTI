using System.Collections;
using FishNet.Object;
using INTI.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 5: esquiva y parry.
    ///
    /// ESQUIVA (Ctrl izquierdo): sale disparado hacia donde presionas (o hacia atrás si no
    /// presionas nada). Durante una parte de la esquiva eres invulnerable ("i-frames").
    ///
    /// GDD 0.3: ventana de parry de 180 ms. Si MANTIENES Q después de la ventana, bloqueas:
    /// los golpes de frente no te dañan pero gastan estamina; sin estamina se rompe la guardia.
    ///
    /// PARRY (Q): levanta el arma un instante. Si te golpean justo en esa ventana y el golpe
    /// viene de frente, no recibes daño, recuperas resistencia y el atacante queda aturdido.
    /// Si fallas el timing, quedas expuesto un momento.
    ///
    /// Red: el dueño ejecuta la acción al instante y avisa al servidor. El servidor guarda
    /// las ventanas (con un margen por la latencia) y decide si el golpe se anula.
    /// </summary>
    public class PlayerDefense : NetworkBehaviour, IDamageInterceptor
    {
        [Header("Esquiva")]
        [SerializeField] private float dodgeDistance = 4f;
        [SerializeField] private float dodgeDuration = 0.35f;
        [Tooltip("Inicio y fin de la invulnerabilidad, en segundos desde que empieza la esquiva.")]
        [SerializeField] private Vector2 iFrames = new Vector2(0.03f, 0.28f);
        [SerializeField] private float dodgeCooldown = 0.15f;
        [SerializeField] private float dodgeStaminaCost = 25f;

        [Header("Parry")]
        [Tooltip("Tiempo antes de que el parry esté activo.")]
        [SerializeField] private float parryStartup = 0.05f;
        [Tooltip("Duración de la ventana de parry.")]
        [SerializeField] private float parryWindow = 0.18f;
        [Tooltip("Tiempo vulnerable si el parry falla.")]
        [SerializeField] private float parryRecovery = 0.35f;
        [Tooltip("Ángulo frontal en el que se puede desviar un golpe.")]
        [SerializeField] private float parryArc = 140f;
        [SerializeField] private float parryStaminaCost = 10f;
        [SerializeField] private float parryStaminaRefund = 25f;

        [Header("Bloqueo (mantener Q)")]
        [Tooltip("Estamina por punto de daño bloqueado.")]
        [SerializeField] private float blockStaminaPerDamage = 0.8f;
        [SerializeField] private float blockMinStaminaCost = 8f;
        [SerializeField] private float blockArc = 150f;
        [Tooltip("Tiempo aturdido cuando se rompe la guardia.")]
        [SerializeField] private float guardBreakStun = 0.9f;

        [Header("Red")]
        [Tooltip("Margen extra para compensar la latencia del cliente.")]
        [SerializeField] private float latencyGrace = 0.1f;

        private PlayerMovement _movement;
        private PlayerStamina _stamina;
        private PlayerAttack _attack;
        private Transform _parryVisual;
        private CharacterAnimation _anim;

        // Dueño
        private float _dodgeEndsAt;
        private float _nextDodgeAt;
        private float _parryBusyUntil;
        private Coroutine _dodgeRoutine;

        // Bloqueo (dueño)
        private bool _parryPending;
        private float _parryWindowEndLocal;
        private bool _blocking;
        private float _guardBrokenUntil;

        // Servidor
        private bool _serverBlocking;
        private float _serverBlockStamina;
        private float _serverGraceUntil;
        private float _serverFullInvulnUntil;
        private float _serverInvulnFrom, _serverInvulnUntil;
        private float _serverParryFrom, _serverParryUntil;
        private float _serverParryYaw;

        /// <summary>Esquivando o en medio de un parry: no puede atacar.</summary>
        public bool IsBusy => Time.time < _dodgeEndsAt || Time.time < _parryBusyUntil || _blocking || Time.time < _guardBrokenUntil;
        public bool IsBlocking => _blocking;
        public bool IsDodging => Time.time < _dodgeEndsAt;

        /// <summary>Avisa al HUD del dueño: "¡Parry!" / "Esquivado".</summary>
        public event System.Action<string> Feedback;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _stamina = GetComponent<PlayerStamina>();
            _attack = GetComponent<PlayerAttack>();
            _anim = GetComponent<CharacterAnimation>();
            BuildParryVisual();
        }

        // ------------------------------------------------------------------ Input (dueño)

        private void Update()
        {
            if (!base.IsOwner) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool attackCommitted = _attack != null && _attack.IsAttacking && !_attack.CanBeCancelled;

            if (kb.leftCtrlKey.wasPressedThisFrame && !IsBusy && !attackCommitted && Time.time >= _nextDodgeAt)
                TryDodge();

            if (kb.qKey.wasPressedThisFrame && !IsBusy && !attackCommitted)
                TryParry();

            // Terminó la ventana de parry: si sigue apretando Q, pasa a bloquear
            if (_parryPending && Time.time >= _parryWindowEndLocal)
            {
                _parryPending = false;
                if (kb.qKey.isPressed && Time.time >= _guardBrokenUntil) StartBlock();
            }

            if (_blocking)
            {
                // Mira hacia donde apunta la cámara mientras bloquea
                float yaw = _movement != null ? _movement.CameraYaw : transform.eulerAngles.y;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                if (!kb.qKey.isPressed) StopBlock();
            }
        }

        private void StartBlock()
        {
            _blocking = true;
            _anim?.SetBlocking(true);
            _parryBusyUntil = 0f; // sin castigo de recuperación: está bloqueando
            if (_parryVisual != null) _parryVisual.gameObject.SetActive(true);
            ServerSetBlock(true, _stamina != null ? _stamina.Current : 100f);
        }

        private void StopBlock()
        {
            if (!_blocking) return;
            _blocking = false;
            _anim?.SetBlocking(false);
            if (_parryVisual != null) _parryVisual.gameObject.SetActive(false);
            ServerSetBlock(false, 0f);
        }

        private void TryDodge()
        {
            if (_stamina != null && !_stamina.TryConsume(dodgeStaminaCost)) return;

            Vector3 dir = _movement != null ? _movement.WishDirection : Vector3.zero;
            if (dir.sqrMagnitude < 0.01f)
            {
                // Sin dirección: paso atrás respecto a la cámara
                float yaw = _movement != null ? _movement.CameraYaw : transform.eulerAngles.y;
                dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            }
            dir.Normalize();

            if (_dodgeRoutine != null) StopCoroutine(_dodgeRoutine);
            _dodgeRoutine = StartCoroutine(DodgeRoutine(dir));
            _anim?.PlayAction("Dodge", dodgeDuration);
            ServerDodge();
        }

        private IEnumerator DodgeRoutine(Vector3 dir)
        {
            _dodgeEndsAt = Time.time + dodgeDuration;
            _nextDodgeAt = _dodgeEndsAt + dodgeCooldown;

            if (_movement != null) _movement.InputLocked = true;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            float t = 0f;
            float baseSpeed = dodgeDistance / dodgeDuration;
            while (t < dodgeDuration)
            {
                t += Time.deltaTime;
                // Rápido al inicio, frena al final
                float speed = baseSpeed * Mathf.Lerp(1.5f, 0.3f, t / dodgeDuration);
                if (_movement != null) _movement.ExternalVelocity = dir * speed;
                yield return null;
            }

            if (_movement != null)
            {
                _movement.ExternalVelocity = Vector3.zero;
                _movement.InputLocked = false;
            }
        }

        private void TryParry()
        {
            if (_stamina != null && !_stamina.TryConsume(parryStaminaCost)) return;

            float yaw = _movement != null ? _movement.CameraYaw : transform.eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            _parryBusyUntil = Time.time + parryStartup + parryWindow + parryRecovery;
            _parryWindowEndLocal = Time.time + parryStartup + parryWindow;
            _parryPending = true;
            ShowParryPose();
            ServerParry(yaw);
        }

        // ------------------------------------------------------------------ Servidor

        [ServerRpc]
        private void ServerDodge()
        {
            float now = Time.time;
            _serverInvulnFrom = now + iFrames.x - latencyGrace;
            _serverInvulnUntil = now + iFrames.y + latencyGrace;
            ObserversDodge();
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversDodge() => _anim?.PlayAction("Dodge", dodgeDuration);

        [ServerRpc]
        private void ServerParry(float yaw)
        {
            float now = Time.time;
            _serverParryFrom = now + parryStartup - latencyGrace;
            _serverParryUntil = now + parryStartup + parryWindow + latencyGrace;
            _serverParryYaw = yaw;
            ObserversParryPose();
        }

        [ServerRpc]
        private void ServerSetBlock(bool on, float ownerStamina)
        {
            _serverBlocking = on;
            _serverBlockStamina = ownerStamina;
            ObserversBlock(on);
        }

        /// <summary>Servidor: invulnerable total un momento (ej. Salto del rayo).</summary>
        public void ServerGrantInvulnerability(float seconds)
        {
            _serverFullInvulnUntil = Mathf.Max(_serverFullInvulnUntil, Time.time + seconds);
        }

        /// <summary>Servidor: periodo de gracia (90% menos daño), ej. al recuperar tu tumba.</summary>
        public void ServerGrantGrace(float seconds)
        {
            _serverGraceUntil = Mathf.Max(_serverGraceUntil, Time.time + seconds);
            TargetFeedback(base.Owner, $"Gracia: {seconds:0} s protegido");
        }

        /// <summary>Lo llama Health en el servidor antes de aplicar daño.</summary>
        public bool Intercept(ref float damage, Transform attacker)
        {
            float now = Time.time;

            if (now <= _serverFullInvulnUntil) return true;

            // Esquiva: invulnerable
            if (now >= _serverInvulnFrom && now <= _serverInvulnUntil)
            {
                TargetFeedback(base.Owner, "Esquivado");
                return true;
            }

            // Parry: solo golpes que vienen de frente
            if (now >= _serverParryFrom && now <= _serverParryUntil && attacker != null)
            {
                Vector3 toAttacker = attacker.position - transform.position;
                toAttacker.y = 0f;
                Vector3 facing = Quaternion.Euler(0f, _serverParryYaw, 0f) * Vector3.forward;
                if (toAttacker.sqrMagnitude < 0.0001f || Vector3.Angle(facing, toAttacker) <= parryArc * 0.5f)
                {
                    _serverParryUntil = 0f; // un parry desvía un solo golpe
                    IParryable parryable = attacker.GetComponentInParent<IParryable>();
                    parryable?.OnParried(transform);
                    TargetParrySuccess(base.Owner);
                    ObserversParrySpark();
                    return true;
                }
            }

            // Bloqueo: golpes de frente no dañan, pero gastan estamina
            if (_serverBlocking && attacker != null)
            {
                Vector3 toAttacker = attacker.position - transform.position;
                toAttacker.y = 0f;
                if (toAttacker.sqrMagnitude < 0.0001f || Vector3.Angle(transform.forward, toAttacker) <= blockArc * 0.5f)
                {
                    float cost = Mathf.Max(blockMinStaminaCost, damage * blockStaminaPerDamage);
                    if (_serverBlockStamina >= cost)
                    {
                        _serverBlockStamina -= cost;
                        TargetBlockHit(base.Owner, cost);
                        ObserversParrySpark();
                        return true;
                    }

                    // Guardia rota: recibe la mitad y queda aturdido
                    _serverBlocking = false;
                    damage *= 0.5f;
                    TargetGuardBreak(base.Owner);
                    ObserversBlock(false);
                }
            }

            // Periodo de gracia
            if (now <= _serverGraceUntil) damage *= 0.1f;

            return false;
        }

        [FishNet.Object.TargetRpc]
        private void TargetBlockHit(FishNet.Connection.NetworkConnection conn, float cost)
        {
            if (_stamina != null && !_stamina.TryConsume(cost)) _stamina.TryConsume(_stamina.Current);
            Feedback?.Invoke("Bloqueado");
        }

        [FishNet.Object.TargetRpc]
        private void TargetGuardBreak(FishNet.Connection.NetworkConnection conn)
        {
            _blocking = false;
            _anim?.SetBlocking(false);
            _anim?.PlayAction("Hit", guardBreakStun);
            if (_parryVisual != null) _parryVisual.gameObject.SetActive(false);
            if (_stamina != null) _stamina.TryConsume(_stamina.Current);
            _guardBrokenUntil = Time.time + guardBreakStun;
            StartCoroutine(GuardBreakLock());
            Feedback?.Invoke("¡Guardia rota!");
        }

        private IEnumerator GuardBreakLock()
        {
            if (_movement == null) yield break;
            _movement.InputLocked = true;
            yield return new WaitForSeconds(guardBreakStun);
            _movement.InputLocked = false;
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversBlock(bool on)
        {
            _anim?.SetBlocking(on);
            if (_parryVisual != null) _parryVisual.gameObject.SetActive(on);
        }

        // ------------------------------------------------------------------ Respuestas

        [FishNet.Object.TargetRpc]
        private void TargetParrySuccess(FishNet.Connection.NetworkConnection conn)
        {
            _stamina?.Refund(parryStaminaRefund);
            _parryBusyUntil = Mathf.Min(_parryBusyUntil, Time.time + 0.1f); // se puede contraatacar ya
            Feedback?.Invoke("¡PARRY!");
        }

        [FishNet.Object.TargetRpc]
        private void TargetFeedback(FishNet.Connection.NetworkConnection conn, string text)
        {
            Feedback?.Invoke(text);
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversParryPose()
        {
            ShowParryPose();
        }

        [ObserversRpc]
        private void ObserversParrySpark()
        {
            StartCoroutine(Spark());
        }

        // ------------------------------------------------------------------ Visual placeholder

        private void ShowParryPose()
        {
            _anim?.PlayAction("Parry", parryStartup + parryWindow + 0.2f);
            if (_parryVisual == null) return;
            StopCoroutine(nameof(ParryPose));
            StartCoroutine(nameof(ParryPose));
        }

        private IEnumerator ParryPose()
        {
            _parryVisual.gameObject.SetActive(true);
            yield return new WaitForSeconds(parryStartup + parryWindow);
            _parryVisual.gameObject.SetActive(false);
        }

        private IEnumerator Spark()
        {
            var spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(spark.GetComponent<Collider>());
            spark.transform.position = transform.position + Vector3.up * 0.5f + transform.forward * 0.8f;
            spark.GetComponent<Renderer>().material.color = new Color(1f, 0.9f, 0.4f);
            float t = 0f;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                spark.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1.2f, t / 0.2f);
                yield return null;
            }
            Destroy(spark);
        }

        private void BuildParryVisual()
        {
            // Una "guardia" cruzada frente al personaje mientras el parry está activo
            var guard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            guard.name = "ParryGuard";
            Destroy(guard.GetComponent<Collider>());
            guard.transform.SetParent(transform, false);
            guard.transform.localPosition = new Vector3(0f, 0.4f, 0.6f);
            guard.transform.localRotation = Quaternion.Euler(0f, 0f, 70f);
            guard.transform.localScale = new Vector3(0.08f, 1.1f, 0.08f);
            guard.GetComponent<Renderer>().material.color = new Color(0.6f, 0.85f, 1f);
            guard.SetActive(false);
            _parryVisual = guard.transform;
        }
    }
}
