using System.Collections;
using FishNet.Object;
using INTI.Player;
using UnityEngine;

namespace INTI.Combat
{
    /// <summary>
    /// Muñeco de práctica: muestra su barra de vida, parpadea al recibir golpes
    /// y se recupera solo unos segundos después de "morir".
    /// Necesita en el mismo objeto: NetworkObject, Health y un Collider.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class TrainingDummy : NetworkBehaviour, IParryable, IStunnable
    {
        [SerializeField] private float respawnDelay = 3f;

        [Header("Contraataque (para practicar esquiva y parry)")]
        [SerializeField] private bool attackPlayers = true;
        [SerializeField] private float attackInterval = 2.5f;
        [SerializeField] private float attackRange = 2.6f;
        [SerializeField] private float attackDamage = 15f;
        [Tooltip("Aviso antes del golpe: el muñeco se pone amarillo.")]
        [SerializeField] private float telegraphTime = 0.6f;
        [SerializeField] private float stunOnParry = 2f;
        [SerializeField] private Color telegraphColor = new Color(1f, 0.85f, 0.1f);
        [SerializeField] private Color stunColor = new Color(0.4f, 0.6f, 1f);

        private float _stunnedUntil;
        private Coroutine _attackLoop;
        [SerializeField] private float barHeight = 2.4f;
        [SerializeField] private Color hitColor = new Color(1f, 0.35f, 0.2f);

        private Health _health;
        private Renderer _renderer;
        private Color _baseColor;
        private Transform _barFill;
        private Coroutine _flash;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null) _baseColor = _renderer.material.color;
            BuildHealthBar();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _health.Died += OnDiedServer;
            if (attackPlayers) _attackLoop = StartCoroutine(AttackLoop());
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.Died -= OnDiedServer;
            if (_attackLoop != null) StopCoroutine(_attackLoop);
        }

        // ---------- Contraataque (servidor)

        private IEnumerator AttackLoop()
        {
            var wait = new WaitForSeconds(0.2f);
            while (true)
            {
                yield return wait;
                if (_health.IsDead || Time.time < _stunnedUntil) continue;

                Health target = FindPlayerInRange();
                if (target == null) continue;

                // Aviso visible para todos
                ObserversTelegraph(telegraphTime);
                yield return new WaitForSeconds(telegraphTime);

                // Si lo aturdieron o murió durante el aviso, se cancela
                if (_health.IsDead || Time.time < _stunnedUntil) continue;

                // Golpea a todos los jugadores que sigan cerca
                foreach (Health h in FindPlayersInRange())
                    h.TakeDamage(attackDamage, transform);
                ObserversSwing();

                yield return new WaitForSeconds(attackInterval);
            }
        }

        private Health FindPlayerInRange()
        {
            foreach (Health h in FindPlayersInRange()) return h;
            return null;
        }

        private System.Collections.Generic.IEnumerable<Health> FindPlayersInRange()
        {
            Collider[] cols = Physics.OverlapSphere(transform.position, attackRange, ~0, QueryTriggerInteraction.Ignore);
            var seen = new System.Collections.Generic.HashSet<Health>();
            foreach (Collider c in cols)
            {
                if (c.GetComponentInParent<PlayerMovement>() == null) continue;
                Health h = c.GetComponentInParent<Health>();
                if (h != null && !h.IsDead && seen.Add(h)) yield return h;
            }
        }

        /// <summary>Magia: queda aturdido (no contraataca).</summary>
        public void ServerStun(float seconds)
        {
            _stunnedUntil = Mathf.Max(_stunnedUntil, Time.time + seconds);
            ObserversStunned(seconds);
        }

        /// <summary>Le hicieron parry: queda aturdido y su golpe se cancela.</summary>
        public void OnParried(Transform byWhom)
        {
            _stunnedUntil = Time.time + stunOnParry;
            ObserversStunned(stunOnParry);
        }

        [ObserversRpc]
        private void ObserversTelegraph(float duration)
        {
            StartCoroutine(TintFor(telegraphColor, duration));
        }

        [ObserversRpc]
        private void ObserversStunned(float duration)
        {
            StopCoroutine(nameof(TintFor));
            StartCoroutine(TintFor(stunColor, duration));
        }

        [ObserversRpc]
        private void ObserversSwing()
        {
            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(Flash());
        }

        private IEnumerator TintFor(Color color, float duration)
        {
            if (_renderer == null) yield break;
            _renderer.material.color = color;
            yield return new WaitForSeconds(duration);
            _renderer.material.color = _health.IsDead ? Color.gray : _baseColor;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _health.HealthChanged += OnHealthChanged;
            UpdateBar();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            _health.HealthChanged -= OnHealthChanged;
        }

        private void OnDiedServer()
        {
            StartCoroutine(RespawnAfterDelay());
        }

        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);
            _health.ResetHealth();
        }

        private void OnHealthChanged(float prev, float next)
        {
            UpdateBar();
            if (next < prev)
            {
                if (_flash != null) StopCoroutine(_flash);
                _flash = StartCoroutine(Flash());
            }
        }

        private IEnumerator Flash()
        {
            if (_renderer == null) yield break;
            _renderer.material.color = hitColor;
            Vector3 basePos = _renderer.transform.localPosition;
            float t = 0f;
            while (t < 0.15f)
            {
                t += Time.deltaTime;
                _renderer.transform.localPosition = basePos + Random.insideUnitSphere * 0.05f;
                yield return null;
            }
            _renderer.transform.localPosition = basePos;
            _renderer.material.color = _health.IsDead ? Color.gray : _baseColor;
        }

        // ---------- Barra de vida simple (sin UI ni TextMeshPro) ----------

        private void BuildHealthBar()
        {
            var root = new GameObject("HealthBar").transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(0f, barHeight, 0f);

            var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bg.name = "Fondo";
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(root, false);
            bg.transform.localScale = new Vector3(1.2f, 0.15f, 0.05f);
            bg.GetComponent<Renderer>().material.color = new Color(0.15f, 0.15f, 0.15f);

            var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fill.name = "Vida";
            Destroy(fill.GetComponent<Collider>());
            fill.transform.SetParent(root, false);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.03f);
            fill.transform.localScale = new Vector3(1.2f, 0.12f, 0.05f);
            fill.GetComponent<Renderer>().material.color = new Color(0.3f, 0.85f, 0.3f);
            _barFill = fill.transform;
        }

        private void UpdateBar()
        {
            _shownHealth = _health.Current;
            if (_barFill == null || _health.Max <= 0f) return;
            float ratio = Mathf.Clamp01(_health.Current / _health.Max);
            _barFill.localScale = new Vector3(1.2f * ratio, 0.12f, 0.05f);
            _barFill.localPosition = new Vector3(-0.6f * (1f - ratio), 0f, -0.03f);
        }

        private float _shownHealth = -1f;

        private void Update()
        {
            // Respaldo: si por algún motivo no llegó el evento, la barra igual se actualiza.
            if (_health != null && !Mathf.Approximately(_health.Current, _shownHealth))
            {
                float prev = _shownHealth < 0f ? _health.Current : _shownHealth;
                OnHealthChanged(prev, _health.Current);
            }
        }

        private void LateUpdate()
        {
            // La barra siempre mira a la cámara
            if (_barFill == null || Camera.main == null) return;
            Transform bar = _barFill.parent;
            bar.rotation = Quaternion.LookRotation(bar.position - Camera.main.transform.position);
        }
    }
}
