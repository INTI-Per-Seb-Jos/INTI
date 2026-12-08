using System.Collections;
using FishNet.Object;
using UnityEngine;

namespace INTI.Combat
{
    /// <summary>
    /// Muñeco de práctica: muestra su barra de vida, parpadea al recibir golpes
    /// y se recupera solo unos segundos después de "morir".
    /// Necesita en el mismo objeto: NetworkObject, Health y un Collider.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class TrainingDummy : NetworkBehaviour
    {
        [SerializeField] private float respawnDelay = 3f;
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
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.Died -= OnDiedServer;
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
            if (_barFill == null || _health.Max <= 0f) return;
            float ratio = Mathf.Clamp01(_health.Current / _health.Max);
            _barFill.localScale = new Vector3(1.2f * ratio, 0.12f, 0.05f);
            _barFill.localPosition = new Vector3(-0.6f * (1f - ratio), 0f, -0.03f);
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
