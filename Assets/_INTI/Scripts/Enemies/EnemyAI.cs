using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using INTI.Combat;
using INTI.Items;
using INTI.Player;
using INTI.Tribe;
using INTI.World;
using UnityEngine;

namespace INTI.Enemies
{
    /// <summary>
    /// Sprint 6: primer enemigo (caníbal, placeholder).
    ///
    /// Estados (solo los calcula el servidor):
    ///  Patrulla → camina sin rumbo alrededor de su punto de inicio.
    ///  Persecución → vio a un jugador cerca y lo sigue.
    ///  Ataque → encadena un combo de golpes, cada uno con aviso (se pone naranja y levanta el garrote).
    ///  Aturdido → le hicieron parry o acumuló demasiado daño seguido.
    ///  Muerto → cae y desaparece a los pocos segundos.
    ///
    /// Sigue al jugador durante la preparación del golpe, pero deja de girar justo antes
    /// de golpear: ese es el momento para esquivar hacia un lado.
    /// Si un jugador le pega, cambia de objetivo hacia él (bueno para el co-op).
    ///
    /// Necesita: NetworkObject, NetworkTransform (sin Client Authoritative), CharacterController,
    /// Health y, opcional, WorldHealthBar.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [RequireComponent(typeof(CharacterController))]
    public class EnemyAI : NetworkBehaviour, IParryable, IStunnable
    {
        private enum State { Patrol, Chase, Attack, Stunned, Dead }

        // ---------- Sprint 16: asalto nocturno
        private bool _raiding;
        private float _nextStructureHit;
        private const float StructureDamage = 15f;

        public bool IsDead => _state == State.Dead;

        /// <summary>Enemigos presentes (Sprint 21: evita buscarlos en toda la escena).</summary>
        public static readonly List<EnemyAI> Active = new List<EnemyAI>();
        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        private void OnDisable() { Active.Remove(this); ReleaseToken(); }

        private float _nextTargetScan;

        // ---------- GDD 0.3: máximo 2 enemigos atacando al mismo jugador a la vez
        private const int MaxAttackersPerTarget = 2;
        private static readonly Dictionary<Health, int> _attackTokens = new Dictionary<Health, int>();
        private Health _tokenHolder;
        private float _strafeSign = 1f;

        // ---------- GDD 0.3: barra de equilibrio (poise) visible
        private readonly FishNet.Object.Synchronizing.SyncVar<float> _poiseRatio = new FishNet.Object.Synchronizing.SyncVar<float>(0f);
        private Transform _poiseBar;
        private Transform _poiseFill;

        private WorldPiece _raidPiece;
        private float _nextPieceScan;
        public bool IsRaider => _raiding;

        /// <summary>
        /// Servidor: convierte a este caníbal en asaltante. Va hacia el objetivo (aldea o base),
        /// ataca a jugadores y aldeanos, y rompe construcciones si no hay nadie que lo detenga.
        /// </summary>
        public void ServerStartRaid(Vector3 target)
        {
            _raiding = true;
            _home = target;
            patrolRadius = 4f;
            detectRadius = Mathf.Max(detectRadius, 12f);
            PickPatrolTarget();
        }

        /// <summary>Servidor: al amanecer, los asaltantes se retiran.</summary>
        public void ServerRetreat()
        {
            if (_state == State.Dead) return;
            _state = State.Dead;
            if (_combo != null) { StopCoroutine(_combo); _combo = null; }
            base.Despawn();
        }

        [Header("Percepción")]
        [SerializeField] private float detectRadius = 10f;
        [SerializeField] private float loseRadius = 16f;
        [SerializeField] private float attackRange = 2.2f;

        [Header("Movimiento")]
        [SerializeField] private float patrolSpeed = 1.8f;
        [SerializeField] private float chaseSpeed = 4.2f;
        [SerializeField] private float turnSpeed = 360f;
        [SerializeField] private float patrolRadius = 6f;
        [SerializeField] private float gravity = -20f;

        [Header("Combate")]
        [Tooltip("Si está vacío, usa un garrote por defecto.")]
        [SerializeField] private WeaponData weapon;
        [SerializeField] private float comboPause = 1.4f;
        [Tooltip("Sigue al objetivo durante la preparación salvo los últimos X segundos.")]
        [SerializeField] private float trackingLockBeforeHit = 0.18f;
        [SerializeField] private float trackingTurnSpeed = 220f;
        [Tooltip("Daño seguido que lo hace tambalear.")]
        [SerializeField] private float poise = 40f;
        [SerializeField] private float staggerTime = 0.5f;
        [SerializeField] private float parryStun = 2f;
        [SerializeField] private float despawnDelay = 4f;

        [Header("Colores de aviso")]
        [SerializeField] private Color telegraphColor = new Color(1f, 0.55f, 0.1f);
        [SerializeField] private Color stunColor = new Color(0.4f, 0.6f, 1f);

        private State _state = State.Patrol;
        private CharacterAnimation _anim;
        private Health _health;
        private CharacterController _cc;
        private Renderer _renderer;
        private Color _baseColor;
        private Transform _clubPivot;

        private Vector3 _home;
        private Vector3 _patrolTarget;
        private float _patrolWaitUntil;
        private Health _target;
        private float _stateUntil;
        private float _poiseDamage;
        private float _lastHitTime;
        private Transform _lastAttacker;
        private float _vy;
        private Coroutine _combo;
        private readonly Collider[] _overlap = new Collider[32];

        private void Awake()
        {
            _health = GetComponent<Health>();
            _cc = GetComponent<CharacterController>();
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null) _baseColor = _renderer.material.color;
            if (weapon == null) weapon = CreateDefaultClub();
            BuildClub();
            // Modelo animado (Blender). Si no existe, queda la cápsula de siempre.
            _anim = GetComponent<CharacterAnimation>();
            if (_anim == null && Resources.Load<GameObject>("Models/Personajes/Canibal") != null)
            {
                _anim = gameObject.AddComponent<CharacterAnimation>();
                _anim.Configure("Models/Personajes/Canibal", new Vector3(0f, -1f, 0f));
            }
            BuildPoiseBar();
            _strafeSign = Random.value < 0.5f ? -1f : 1f;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _home = transform.position;
            _health.Died += OnDied;
            _health.Damaged += OnDamaged;
            PickPatrolTarget();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.Died -= OnDied;
            _health.Damaged -= OnDamaged;
        }

        // ------------------------------------------------------------------ Cerebro (servidor)

        private void Update()
        {
            if (!base.IsServerInitialized || _state == State.Dead) return;

            switch (_state)
            {
                case State.Patrol:
                    if (Time.time >= _nextTargetScan)
                    {
                        _nextTargetScan = Time.time + 0.2f;
                        _target = FindNearestPlayer(detectRadius);
                    }
                    if (_target != null) { _state = State.Chase; break; }

                    // Asaltante sin nadie cerca: va al objetivo y rompe construcciones
                    if (_raiding && RaidStep()) break;

                    if (Time.time < _patrolWaitUntil) { Move(Vector3.zero, 0f); break; }
                    if (FlatDistance(transform.position, _patrolTarget) < 0.5f)
                    {
                        _patrolWaitUntil = Time.time + Random.Range(1f, 2.5f);
                        PickPatrolTarget();
                    }
                    Move(_patrolTarget - transform.position, patrolSpeed);
                    break;

                case State.Chase:
                    if (!IsValidTarget(_target, loseRadius))
                    {
                        _target = FindNearestPlayer(detectRadius);
                        if (_target == null) { _state = State.Patrol; PickPatrolTarget(); break; }
                    }

                    if (FlatDistance(transform.position, _target.transform.position) <= attackRange)
                    {
                        Move(Vector3.zero, 0f);
                        if (TryTakeToken(_target))
                        {
                            _state = State.Attack;
                            _combo = StartCoroutine(ComboRoutine());
                        }
                        else
                        {
                            // Ya hay 2 atacándolo: espera su turno rodeándolo
                            Vector3 to = _target.transform.position - transform.position; to.y = 0f;
                            Vector3 side = Vector3.Cross(Vector3.up, to.normalized) * _strafeSign;
                            Move(side - to.normalized * 0.6f, patrolSpeed);
                            FaceTarget(turnSpeed);
                        }
                    }
                    else if (FlatDistance(transform.position, _target.transform.position) <= attackRange + 2.5f && TokensOn(_target) >= MaxAttackersPerTarget)
                    {
                        // Esperando turno a media distancia
                        Vector3 to = _target.transform.position - transform.position; to.y = 0f;
                        Move(Vector3.Cross(Vector3.up, to.normalized) * _strafeSign, patrolSpeed);
                        FaceTarget(turnSpeed);
                    }
                    else
                    {
                        Move(_target.transform.position - transform.position, chaseSpeed);
                    }
                    break;

                case State.Attack:
                    Move(Vector3.zero, 0f); // el combo maneja el giro
                    break;

                case State.Stunned:
                    Move(Vector3.zero, 0f);
                    if (Time.time >= _stateUntil)
                        _state = IsValidTarget(_target, loseRadius) ? State.Chase : State.Patrol;
                    break;
            }

            // El tambaleo se olvida si deja de recibir golpes un rato
            if (Time.time - _lastHitTime > 2f) _poiseDamage = 0f;
            float ratio = Mathf.Clamp01(_poiseDamage / poise);
            if (Mathf.Abs(ratio - _poiseRatio.Value) > 0.02f) _poiseRatio.Value = ratio;
        }

        // ------------------------------------------------------------------ Turnos de ataque (servidor)

        private static int TokensOn(Health target) =>
            target != null && _attackTokens.TryGetValue(target, out int n) ? n : 0;

        private bool TryTakeToken(Health target)
        {
            if (_tokenHolder == target) return true;
            ReleaseToken();
            if (TokensOn(target) >= MaxAttackersPerTarget) return false;
            _attackTokens[target] = TokensOn(target) + 1;
            _tokenHolder = target;
            return true;
        }

        private void ReleaseToken()
        {
            if (_tokenHolder == null) return;
            int n = TokensOn(_tokenHolder) - 1;
            if (n <= 0) _attackTokens.Remove(_tokenHolder); else _attackTokens[_tokenHolder] = n;
            _tokenHolder = null;
        }

        /// <summary>Magia y golpes especiales: queda aturdido (público, GDD 0.3).</summary>
        public void ServerStun(float seconds) => Interrupt(seconds);

        private IEnumerator ComboRoutine()
        {
            AttackData[] combo = weapon.lightCombo;
            for (int i = 0; i < combo.Length; i++)
            {
                AttackData atk = combo[i];
                ObserversTelegraph((byte)i);

                // Preparación: gira hacia el objetivo, menos al final (ventana para esquivar)
                float t = 0f;
                while (t < atk.windup)
                {
                    if (_state != State.Attack) yield break;
                    t += Time.deltaTime;
                    if (atk.windup - t > trackingLockBeforeHit) FaceTarget(trackingTurnSpeed);
                    yield return null;
                }

                // Golpe: dos revisiones durante la ventana activa
                var alreadyHit = new HashSet<Health>();
                Sweep(atk, alreadyHit);
                yield return new WaitForSeconds(atk.active);
                if (_state != State.Attack) yield break;
                Sweep(atk, alreadyHit);

                yield return new WaitForSeconds(atk.recovery);
                if (_state != State.Attack) yield break;

                // Solo sigue el combo si el objetivo sigue cerca
                if (!IsValidTarget(_target, attackRange + 1f)) break;
            }

            // Respiro entre combos: momento para contraatacar
            float pauseEnd = Time.time + comboPause;
            while (Time.time < pauseEnd)
            {
                if (_state != State.Attack) yield break;
                yield return null;
            }
            if (_state == State.Attack) _state = State.Chase;
            ReleaseToken(); // deja que otro tome su turno
        }

        private void Sweep(AttackData atk, HashSet<Health> alreadyHit)
        {
            Vector3 origin = transform.position;
            Vector3 forward = transform.forward; forward.y = 0f; forward.Normalize();

            int count = Physics.OverlapSphereNonAlloc(origin, atk.range + 0.5f, _overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlap[i];
                if (!IsValidVictim(col)) continue; // jugadores (y aldeanos si es un asalto)
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || alreadyHit.Contains(h)) continue;

                Vector3 to = col.ClosestPoint(origin + Vector3.up) - origin;
                float vertical = to.y; to.y = 0f;
                if (to.magnitude > atk.range || vertical < -1f || vertical > 2.5f) continue;
                if (to.sqrMagnitude > 0.0001f && Vector3.Angle(forward, to) > atk.arc * 0.5f) continue;

                alreadyHit.Add(h);
                h.TakeDamage(atk.damage, transform); // puede ser esquivado o desviado con parry
            }
        }

        // ------------------------------------------------------------------ Reacciones (servidor)

        private void OnDamaged(float amount, Transform attacker)
        {
            _lastHitTime = Time.time;
            if (attacker != null) _lastAttacker = attacker;

            // Aggro: se enfoca en quien le pegó
            if (attacker != null && attacker.GetComponentInParent<PlayerMovement>() != null)
            {
                Health h = attacker.GetComponentInParent<Health>();
                if (h != null && !h.IsDead) _target = h;
                if (_state == State.Patrol) _state = State.Chase;
            }

            // Tambaleo por daño acumulado
            _poiseDamage += amount;
            if (_poiseDamage >= poise)
            {
                _poiseDamage = 0f;
                Interrupt(staggerTime);
            }
        }

        public void OnParried(Transform byWhom)
        {
            Interrupt(parryStun);
        }

        private void Interrupt(float duration)
        {
            if (_state == State.Dead) return;
            if (_combo != null) { StopCoroutine(_combo); _combo = null; }
            ReleaseToken();
            _state = State.Stunned;
            _stateUntil = Time.time + duration;
            ObserversStunned(duration);
        }

        private void OnDied()
        {
            // Sprint 8: quien lo mató se lleva carne cruda para cocinar
            PlayerInventory inv = _lastAttacker != null ? _lastAttacker.GetComponentInParent<PlayerInventory>() : null;
            if (inv != null) inv.ServerAdd(ItemDatabase.CarneCruda, Random.Range(1, 3));

            // Fase 4: la aldea cercana lo recuerda (defensa) y cuenta para los favores de ayni
            INTI.Tribe.Village.ServerNotifyEnemyKilled(transform.position, _lastAttacker);

            _state = State.Dead;
            ReleaseToken();
            _poiseRatio.Value = 0f;
            if (_combo != null) { StopCoroutine(_combo); _combo = null; }
            _cc.enabled = false;

            // Cae al suelo (se replica por el NetworkTransform). Con modelo animado lo hace la animación.
            if (_anim == null)
            {
                transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
                transform.position += Vector3.down * 0.5f;
            }
            ObserversDied();
            StartCoroutine(DespawnLater());
        }

        private IEnumerator DespawnLater()
        {
            yield return new WaitForSeconds(despawnDelay);
            if (base.IsServerInitialized) base.Despawn();
        }

        // ------------------------------------------------------------------ Movimiento (servidor)

        private void Move(Vector3 direction, float speed)
        {
            if (!_cc.enabled) return;

            direction.y = 0f;
            Vector3 velocity = Vector3.zero;
            if (direction.sqrMagnitude > 0.01f && speed > 0f)
            {
                direction.Normalize();
                Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
                velocity = direction * speed;
            }

            if (_cc.isGrounded && _vy < 0f) _vy = -2f;
            _vy += gravity * Time.deltaTime;
            velocity.y = _vy;
            _cc.Move(velocity * Time.deltaTime);
        }

        private void FaceTarget(float degreesPerSecond)
        {
            if (_target == null) return;
            Vector3 to = _target.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            Quaternion look = Quaternion.LookRotation(to, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, degreesPerSecond * Time.deltaTime);
        }

        private void PickPatrolTarget()
        {
            Vector2 r = Random.insideUnitCircle * patrolRadius;
            _patrolTarget = _home + new Vector3(r.x, 0f, r.y);
        }

        private Health FindNearestPlayer(float radius)
        {
            Health best = null;
            float bestDist = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(transform.position, radius, _overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsValidVictim(_overlap[i])) continue;
                Health h = _overlap[i].GetComponentInParent<Health>();
                if (h == null || h.IsDead) continue;
                float d = FlatDistance(transform.position, h.transform.position);
                if (d < bestDist) { bestDist = d; best = h; }
            }
            return best;
        }

        private bool IsValidVictim(Collider c)
        {
            if (c.GetComponentInParent<PlayerMovement>() != null)
            {
                // Velo nocturno / Eclipse: los jugadores en sigilo no son detectados
                INTI.Magic.PlayerMagic m = c.GetComponentInParent<INTI.Magic.PlayerMagic>();
                return m == null || !m.IsStealthed;
            }
            return _raiding && c.GetComponentInParent<Villager>() != null;
        }

        /// <summary>Asalto: caminar al objetivo y golpear la construcción más cercana. Devuelve true si actuó.</summary>
        private bool RaidStep()
        {
            if (FlatDistance(transform.position, _home) > 4f)
            {
                Move(_home - transform.position, chaseSpeed * 0.8f);
                return true;
            }

            if (Time.time >= _nextPieceScan || _raidPiece == null || _raidPiece.IsDestroyed)
            {
                _nextPieceScan = Time.time + 0.5f;
                _raidPiece = null;
                float bestD = 14f;
                foreach (WorldPiece p in WorldPiece.All)
                {
                    if (p == null || p.IsDestroyed || p.Type == PieceType.Tumba) continue;
                    float d = FlatDistance(transform.position, p.transform.position);
                    if (d < bestD) { bestD = d; _raidPiece = p; }
                }
            }
            WorldPiece nearest = _raidPiece;
            if (nearest == null) return false;
            float best = FlatDistance(transform.position, nearest.transform.position);

            if (best > 2.2f)
            {
                Move(nearest.transform.position - transform.position, patrolSpeed * 1.5f);
                return true;
            }

            Move(Vector3.zero, 0f);
            FaceTowards(nearest.transform.position);
            if (Time.time >= _nextStructureHit)
            {
                _nextStructureHit = Time.time + 1.8f;
                ObserversTelegraph(0);
                nearest.ServerDamage(StructureDamage, transform);
            }
            return true;
        }

        private void FaceTowards(Vector3 point)
        {
            Vector3 to = point - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
        }

        private bool IsValidTarget(Health h, float maxDistance)
        {
            if (h == null || h.IsDead || FlatDistance(transform.position, h.transform.position) > maxDistance) return false;
            INTI.Magic.PlayerMagic m = h.GetComponent<INTI.Magic.PlayerMagic>();
            return m == null || !m.IsStealthed;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ------------------------------------------------------------------ Visual (todos)

        private Coroutine _visual;

        [ObserversRpc]
        private void ObserversTelegraph(byte attackIndex)
        {
            AttackData atk = weapon.lightCombo[Mathf.Clamp(attackIndex, 0, weapon.lightCombo.Length - 1)];
            StopVisual();
            _anim?.PlayAction("Light" + (Mathf.Clamp(attackIndex, 0, 2) + 1), atk.windup + atk.active + atk.recovery);
            _visual = StartCoroutine(TelegraphVisual(atk));
        }

        [ObserversRpc]
        private void ObserversStunned(float duration)
        {
            StopVisual();
            _anim?.PlayAction("Hit", Mathf.Min(duration, 0.6f));
            _visual = StartCoroutine(TintFor(stunColor, duration));
        }

        // ------------------------------------------------------------------ Barra de equilibrio (todos)

        private void BuildPoiseBar()
        {
            var bar = new GameObject("PoiseBar");
            bar.transform.SetParent(transform, false);
            bar.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(bar.transform, false);
            bg.transform.localScale = new Vector3(1f, 0.06f, 0.02f);
            bg.GetComponent<Renderer>().material.color = new Color(0.15f, 0.15f, 0.15f);
            var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(fill.GetComponent<Collider>());
            fill.transform.SetParent(bar.transform, false);
            fill.transform.localScale = new Vector3(0f, 0.07f, 0.03f);
            fill.GetComponent<Renderer>().material.color = new Color(1f, 0.85f, 0.2f);
            _poiseBar = bar.transform;
            _poiseFill = fill.transform;
            bar.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_poiseBar == null) return;
            float r = _state == State.Dead ? 0f : _poiseRatio.Value;
            bool show = r > 0.01f;
            if (_poiseBar.gameObject.activeSelf != show) _poiseBar.gameObject.SetActive(show);
            if (!show) return;
            _poiseFill.localScale = new Vector3(r, 0.07f, 0.03f);
            _poiseFill.localPosition = new Vector3((r - 1f) * 0.5f, 0f, -0.01f);
            Camera cam = Camera.main;
            if (cam != null) _poiseBar.rotation = Quaternion.LookRotation(_poiseBar.position - cam.transform.position);
        }

        [ObserversRpc]
        private void ObserversDied()
        {
            StopVisual();
            if (_poiseBar != null) _poiseBar.gameObject.SetActive(false);
            if (_renderer != null) _renderer.material.color = Color.gray;
            _anim?.Tint(Color.gray, 0.4f);
            if (_clubPivot != null) _clubPivot.gameObject.SetActive(false);
        }

        /// <summary>Corta solo la animación visual (en el host, la IA del servidor sigue intacta).</summary>
        private void StopVisual()
        {
            if (_visual != null) { StopCoroutine(_visual); _visual = null; }
            if (_renderer != null) _renderer.material.color = _baseColor;
            if (_clubPivot != null) _clubPivot.localRotation = Quaternion.Euler(-20f, 0f, 0f);
        }

        private IEnumerator TelegraphVisual(AttackData atk)
        {
            if (_renderer != null) _renderer.material.color = telegraphColor;
            _anim?.Tint(telegraphColor, 0.55f);

            // Levanta el garrote durante la preparación
            float t = 0f;
            while (t < atk.windup)
            {
                t += Time.deltaTime;
                if (_clubPivot != null)
                    _clubPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-20f, -110f, t / atk.windup), 0f, 0f);
                yield return null;
            }

            // Baja de golpe
            if (_renderer != null) _renderer.material.color = _baseColor;
            _anim?.ClearTint();
            t = 0f;
            while (t < atk.active)
            {
                t += Time.deltaTime;
                if (_clubPivot != null)
                    _clubPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-110f, 60f, t / atk.active), 0f, 0f);
                yield return null;
            }

            yield return new WaitForSeconds(atk.recovery * 0.5f);
            if (_clubPivot != null) _clubPivot.localRotation = Quaternion.Euler(-20f, 0f, 0f);
        }

        private IEnumerator TintFor(Color color, float duration)
        {
            _anim?.Tint(color, 0.5f);
            if (_renderer != null) _renderer.material.color = color;
            yield return new WaitForSeconds(duration);
            if (_state != State.Dead) _anim?.ClearTint();
            if (_renderer != null && _state != State.Dead && _renderer.material.color == color) _renderer.material.color = _baseColor;
        }

        private void BuildClub()
        {
            _clubPivot = new GameObject("ClubPivot").transform;
            _clubPivot.SetParent(transform, false);
            _clubPivot.localPosition = new Vector3(0.45f, 0.5f, 0.1f);
            _clubPivot.localRotation = Quaternion.Euler(-20f, 0f, 0f);

            var club = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            club.name = "GarrotePlaceholder";
            Destroy(club.GetComponent<Collider>());
            club.transform.SetParent(_clubPivot, false);
            club.transform.localPosition = new Vector3(0f, 0f, 0.6f);
            club.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            club.transform.localScale = new Vector3(0.14f, 0.6f, 0.14f);
            club.GetComponent<Renderer>().material.color = new Color(0.4f, 0.25f, 0.12f);
        }

        private static WeaponData CreateDefaultClub()
        {
            var w = ScriptableObject.CreateInstance<WeaponData>();
            w.name = "GarroteCanibal (por defecto)";
            w.displayName = "Garrote";
            w.lightCombo = new[]
            {
                new AttackData { name = "Garrotazo 1", damage = 12f, windup = 0.55f, active = 0.15f, recovery = 0.35f, range = 2.2f, arc = 100f },
                new AttackData { name = "Garrotazo 2", damage = 12f, windup = 0.35f, active = 0.15f, recovery = 0.4f,  range = 2.2f, arc = 100f },
                new AttackData { name = "Golpe final", damage = 22f, windup = 0.7f,  active = 0.2f,  recovery = 0.8f,  range = 2.6f, arc = 140f },
            };
            w.heavy = w.lightCombo[2];
            return w;
        }
    }
}
