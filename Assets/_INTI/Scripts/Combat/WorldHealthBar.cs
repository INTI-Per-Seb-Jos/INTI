using System.Collections;
using UnityEngine;

namespace INTI.Combat
{
    /// <summary>
    /// Barra de vida flotante y parpadeo al recibir golpes, para enemigos y objetos.
    /// No necesita UI ni TextMeshPro: se arma sola con cubos. Se ve igual en todos los clientes.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class WorldHealthBar : MonoBehaviour
    {
        [SerializeField] private float height = 2.4f;
        [SerializeField] private float width = 1.2f;
        [SerializeField] private bool hideWhenFull = true;
        [SerializeField] private Color fillColor = new Color(0.85f, 0.25f, 0.2f);
        [SerializeField] private Color hitColor = new Color(1f, 0.35f, 0.2f);

        private Health _health;
        private Renderer _renderer;
        private Color _baseColor;
        private Transform _root;
        private Transform _fill;
        private float _shown = -1f;
        private Coroutine _flash;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null) _baseColor = _renderer.material.color;
            Build();
        }

        private void Update()
        {
            if (Mathf.Approximately(_health.Current, _shown)) return;

            bool tookDamage = _shown >= 0f && _health.Current < _shown;
            _shown = _health.Current;

            float ratio = _health.Max > 0f ? Mathf.Clamp01(_health.Current / _health.Max) : 0f;
            _fill.localScale = new Vector3(width * ratio, 0.12f, 0.05f);
            _fill.localPosition = new Vector3(-width * 0.5f * (1f - ratio), 0f, -0.03f);
            _root.gameObject.SetActive(!(hideWhenFull && ratio >= 0.999f) && ratio > 0f);

            if (tookDamage && _renderer != null)
            {
                if (_flash != null) StopCoroutine(_flash);
                _flash = StartCoroutine(Flash());
            }
        }

        private void LateUpdate()
        {
            if (Camera.main == null || !_root.gameObject.activeSelf) return;
            _root.position = transform.position + Vector3.up * height;
            _root.rotation = Quaternion.LookRotation(_root.position - Camera.main.transform.position);
        }

        private IEnumerator Flash()
        {
            Color before = _renderer.material.color;
            _renderer.material.color = hitColor;
            yield return new WaitForSeconds(0.1f);
            // Si otro sistema cambió el color mientras tanto (aviso, aturdido), respetarlo
            if (_renderer.material.color == hitColor) _renderer.material.color = before;
        }

        private void Build()
        {
            // La barra no es hija del objeto para que no gire ni se caiga con él
            _root = new GameObject($"{name}_HealthBar").transform;

            var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(_root, false);
            bg.transform.localScale = new Vector3(width, 0.15f, 0.05f);
            bg.GetComponent<Renderer>().material.color = new Color(0.12f, 0.12f, 0.12f);

            var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(fill.GetComponent<Collider>());
            fill.transform.SetParent(_root, false);
            fill.GetComponent<Renderer>().material.color = fillColor;
            _fill = fill.transform;
        }

        // Si el objeto se desactiva (FishNet desactiva los objetos de escena al hacer despawn),
        // la barra también se oculta.
        private void OnDisable()
        {
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            _shown = -1f; // fuerza a redibujar la barra
        }

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root.gameObject);
        }
    }
}
