using System.Collections;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Combat;
using INTI.Enemies;
using INTI.Player;
using INTI.World;
using UnityEngine;

namespace INTI.Tribe
{
    public enum VillagerRole : byte { Curaca, Pescador, Agricultora, Artesano, Tejedora }

    /// <summary>
    /// Sprints 11-12: un aldeano con nombre, oficio y rutina de día y noche.
    ///   Día (6-18): trabaja en su lugar (pesca, chacra, taller, junto al fuego).
    ///   Tarde (18-21): se reúne alrededor del fogón comunal.
    ///   Noche (21-6): vuelve a su casa.
    /// Reacciona distinto a cada jugador según lo que la tribu recuerda de él:
    ///   huye si le tienen miedo o son hostiles, se detiene a mirarte si te tienen confianza.
    /// Con E se habla con él (Sprint 13).
    ///
    /// Necesita: NetworkObject, NetworkTransform (SIN Client Authoritative), CharacterController,
    /// Health y este componente. Opcional: WorldHealthBar.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Health))]
    public class Villager : NetworkBehaviour, IInteractable
    {
        [SerializeField] private float walkSpeed = 1.6f;
        [SerializeField] private float fleeSpeed = 3.8f;
        [SerializeField] private float reactRadius = 7f;
        [SerializeField] private float gravity = -20f;

        private readonly SyncVar<string> _name = new SyncVar<string>("");
        private readonly SyncVar<byte> _role = new SyncVar<byte>(0);
        private readonly SyncVar<byte> _home = new SyncVar<byte>(0);

        private Village _village;
        private CharacterController _cc;
        private Health _health;
        private Renderer _renderer;

        // Servidor
        private Vector3 _wanderTarget;
        private float _nextWanderPick;
        private float _nextReactCheck;
        private Transform _fleeFrom;
        private float _fleeUntil;
        private Transform _faceTarget;
        private Transform _lastAttacker;
        private float _vy;
        private bool _dead;

        // Sprint 15: chacra de un jugador que trabaja este aldeano
        public WorldPiece AssignedFarm { get; private set; }
        public string FarmOwnerKey { get; private set; } = "";
        private readonly SyncVar<bool> _working = new SyncVar<bool>(false);
        public bool IsWorker => _working.Value;

        public void ServerAssignFarm(WorldPiece farm, string ownerKey)
        {
            AssignedFarm = farm;
            FarmOwnerKey = farm != null ? (ownerKey ?? "") : "";
            _working.Value = farm != null;
        }

        public string DisplayName => _name.Value;
        public VillagerRole Role => (VillagerRole)_role.Value;
        public int Home => _home.Value;
        public bool IsDead => _dead || (_health != null && _health.IsDead);

        public static string RoleName(VillagerRole r)
        {
            switch (r)
            {
                case VillagerRole.Curaca: return "Curaca";
                case VillagerRole.Pescador: return "Pescador";
                case VillagerRole.Agricultora: return "Agricultora";
                case VillagerRole.Artesano: return "Artesano";
                default: return "Tejedora";
            }
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _health = GetComponent<Health>();
            _renderer = GetComponentInChildren<Renderer>();
        }

        /// <summary>Servidor: configurar ANTES de Spawn.</summary>
        public void ServerSetup(Village village, string name, VillagerRole role, int home)
        {
            _village = village;
            _name.Value = name;
            _role.Value = (byte)role;
            _home.Value = (byte)home;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            EnsureModel();
            if (_village == null) _village = Village.Nearest(transform.position);
            _health.Damaged += OnDamaged;
            _health.Died += OnDied;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.Damaged -= OnDamaged;
            _health.Died -= OnDied;
        }

        /// <summary>Modelo animado según el oficio (Blender). Si no existe, queda la cápsula de color.</summary>
        private void EnsureModel()
        {
            if (GetComponent<INTI.Player.CharacterAnimation>() != null) return;
            string res = "Models/Personajes/" + ModelName(Role);
            if (Resources.Load<GameObject>(res) == null) return;
            var anim = gameObject.AddComponent<INTI.Player.CharacterAnimation>();
            anim.Configure(res, new Vector3(0f, -1f, 0f));
        }

        public static string ModelName(VillagerRole r)
        {
            switch (r)
            {
                case VillagerRole.Curaca: return "Aldeano_Curaca";
                case VillagerRole.Pescador: return "Aldeano_Pescador";
                case VillagerRole.Agricultora: return "Aldeana_Agricultora";
                case VillagerRole.Artesano: return "Aldeano_Artesano";
                default: return "Aldeana_Tejedora";
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            EnsureModel();
            if (_village == null) _village = Village.Nearest(transform.position);
            if (_renderer != null) _renderer.material.color = RoleColor(Role);
            if (Role == VillagerRole.Curaca) transform.localScale = new Vector3(1.1f, 1.1f, 1.1f);
        }

        private static Color RoleColor(VillagerRole r)
        {
            switch (r)
            {
                case VillagerRole.Curaca: return new Color(0.85f, 0.7f, 0.2f);
                case VillagerRole.Pescador: return new Color(0.35f, 0.55f, 0.7f);
                case VillagerRole.Agricultora: return new Color(0.45f, 0.65f, 0.3f);
                case VillagerRole.Artesano: return new Color(0.7f, 0.45f, 0.3f);
                default: return new Color(0.75f, 0.4f, 0.6f);
            }
        }

        // ================================================================== Cerebro (servidor)

        private void Update()
        {
            if (!base.IsServerInitialized || IsDead || _village == null) return;

            if (Time.time >= _nextReactCheck)
            {
                _nextReactCheck = Time.time + 0.25f;
                CheckPlayersAround();
            }

            // 1) Huir
            if (_fleeFrom != null && Time.time < _fleeUntil)
            {
                Vector3 away = transform.position - _fleeFrom.position;
                Move(away, fleeSpeed);
                return;
            }

            // 2) Detenerse a mirar a un jugador de confianza
            if (_faceTarget != null)
            {
                Move(Vector3.zero, 0f);
                Face(_faceTarget.position);
                return;
            }

            // 3) Rutina según la hora
            Vector3 spot = RoutineSpot(out float wanderRadius);
            if (Time.time >= _nextWanderPick || FlatDistance(_wanderTarget, spot) > wanderRadius + 1f)
            {
                Vector2 r = Random.insideUnitCircle * wanderRadius;
                _wanderTarget = spot + new Vector3(r.x, 0f, r.y);
                _nextWanderPick = Time.time + Random.Range(4f, 9f);
            }

            if (FlatDistance(transform.position, _wanderTarget) > 0.4f)
                Move(_wanderTarget - transform.position, walkSpeed);
            else
                Move(Vector3.zero, 0f);
        }

        private Vector3 RoutineSpot(out float wanderRadius)
        {
            float h = GameWorld.Instance != null ? GameWorld.Instance.Hour : 12f;

            if (h < 6f || h >= 21f) { wanderRadius = 0.3f; return _village.HutDoor(Home); }      // dormir
            if (h >= 18f) { wanderRadius = 0.5f; return _village.FireRingPoint(Home); }           // junto al fogón

            // De día, si le prestaron a un jugador, trabaja su chacra
            if (AssignedFarm != null && !AssignedFarm.IsDestroyed)
            {
                wanderRadius = 1.2f;
                return AssignedFarm.transform.position;
            }

            wanderRadius = 3f;
            switch (Role)
            {
                case VillagerRole.Curaca: wanderRadius = 2f; return _village.Center + new Vector3(0f, 0f, 2.5f);
                case VillagerRole.Pescador: return _village.FishingPoint;
                case VillagerRole.Agricultora: return _village.FieldPoint;
                default: return _village.HutDoor(Home);
            }
        }

        private void CheckPlayersAround()
        {
            _faceTarget = null;

            // Sprint 16: huir de los caníbales
            foreach (EnemyAI e in EnemyAI.Active)
            {
                if (e.IsDead || Vector3.Distance(e.transform.position, transform.position) > 9f) continue;
                _fleeFrom = e.transform;
                _fleeUntil = Time.time + 2f;
                return;
            }

            Transform nearest = null;
            float best = reactRadius;

            foreach (PlayerIdentity id in PlayerIdentity.All)
            {
                if (string.IsNullOrEmpty(id.Key)) continue;
                Health h = id.GetComponent<Health>();
                if (h != null && h.IsDead) continue;
                float d = Vector3.Distance(transform.position, id.transform.position);
                if (d < best) { best = d; nearest = id.transform; }
            }
            if (nearest == null) return;

            TribeRecord r = _village.ServerGetRecord(nearest.GetComponent<PlayerIdentity>());
            Attitude a = r != null ? r.Attitude : Attitude.Desconfiado;

            if (a == Attitude.Hostil || a == Attitude.Temeroso)
            {
                _fleeFrom = nearest;
                _fleeUntil = Time.time + 1.5f;
            }
            else if (best <= 3.5f)
            {
                _faceTarget = nearest; // se detiene a mirarte
            }
        }

        private void Move(Vector3 direction, float speed)
        {
            if (!_cc.enabled) return;
            direction.y = 0f;
            Vector3 velocity = Vector3.zero;
            if (direction.sqrMagnitude > 0.01f && speed > 0f)
            {
                direction.Normalize();
                Face(transform.position + direction);
                velocity = direction * speed;
            }
            if (_cc.isGrounded && _vy < 0f) _vy = -2f;
            _vy += gravity * Time.deltaTime;
            velocity.y = _vy;
            _cc.Move(velocity * Time.deltaTime);
        }

        private void Face(Vector3 point)
        {
            Vector3 to = point - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * Time.deltaTime);
        }

        private static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ================================================================== Golpes y muerte (servidor)

        private void OnDamaged(float amount, Transform attacker)
        {
            if (attacker == null) return;
            _lastAttacker = attacker;
            _fleeFrom = attacker;
            _fleeUntil = Time.time + 4f;
            _village?.ServerOnVillagerDamaged(this, attacker);
        }

        private void OnDied()
        {
            _dead = true;
            if (AssignedFarm != null) AssignedFarm.ServerSetWorker("");
            _village?.ServerOnVillagerKilled(this, _lastAttacker);
            _cc.enabled = false;
            if (GetComponent<INTI.Player.CharacterAnimation>() == null)   // con modelo, cae con su animación
            {
                transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
                transform.position += Vector3.down * 0.5f;
            }
            StartCoroutine(DespawnLater());
        }

        private IEnumerator DespawnLater()
        {
            yield return new WaitForSeconds(4f);
            if (base.IsServerInitialized) base.Despawn();
        }

        // ================================================================== Interacción

        public string GetPrompt(PlayerInteractor who) => IsDead ? "" : $"Hablar con {DisplayName}";

        public void ServerInteract(PlayerInteractor who)
        {
            if (IsDead || _village == null) return;
            _village.ServerOpenDialogue(who, this);
        }

        // ================================================================== Nombre y reacción (cliente)

        private GUIStyle _nameStyle, _emoteStyle;

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (!base.IsClientInitialized || IsDead || DialogueUI.IsOpen) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 head = transform.position + Vector3.up * 1.4f;
            float camDist = Vector3.Distance(cam.transform.position, head);
            if (camDist > 18f) return;

            Vector3 sp = cam.WorldToScreenPoint(head);
            if (sp.z < 0f) return;
            float x = sp.x, y = Screen.height - sp.y;

            if (_nameStyle == null)
            {
                _nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13, fontStyle = FontStyle.Bold };
                _emoteStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13, wordWrap = true };
            }

            _nameStyle.normal.textColor = Role == VillagerRole.Curaca ? new Color(1f, 0.85f, 0.3f) : Color.white;
            string extra = IsWorker ? " · trabaja una chacra" : "";
            GUI.Label(new Rect(x - 150, y - 40, 300, 20), $"{DisplayName} · {RoleName(Role)}{extra}", _nameStyle);

            // Reacción hacia TI (cada jugador ve algo distinto)
            Transform me = Village.LocalPlayer();
            if (me == null || _village == null || Vector3.Distance(me.position, transform.position) > reactRadius) return;

            TribeRecord rec = _village.LocalRecord;
            Attitude a = rec != null ? rec.Attitude : Attitude.Desconfiado;
            int lang = rec != null ? rec.LanguageLevel : 0;
            _emoteStyle.normal.textColor = Attitudes.Color(a);
            GUI.Label(new Rect(x - 140, y - 64, 280, 24), Language.Garble(Attitudes.Emote(a), lang), _emoteStyle);
        }
    }
}
