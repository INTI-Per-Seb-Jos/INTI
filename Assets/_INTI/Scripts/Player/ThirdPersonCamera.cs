using FishNet;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 3: cámara en tercera persona que orbita con el mouse.
    /// - Se agrega sola a la Main Camera cuando aparece tu jugador (ver PlayerMovement).
    /// - Clic en el juego: bloquea el cursor. Esc: lo libera (para usar los botones de prueba).
    /// - Choca con paredes y objetos para no atravesarlos.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Objetivo")]
        public Transform Target;
        [SerializeField] private float pivotHeight = 1.6f;
        [SerializeField] private float shoulderOffset = 0.5f;

        [Header("Distancia")]
        [SerializeField] private float distance = 4.5f;
        [SerializeField] private float minDistance = 1.2f;
        [SerializeField] private float maxDistance = 7f;
        [SerializeField] private float zoomStep = 0.5f;

        [Header("Mouse")]
        [SerializeField] private float sensitivity = 0.12f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 70f;
        [SerializeField] private bool invertY = false;

        [Header("Colisión")]
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private LayerMask collisionMask = ~0;
        private readonly RaycastHit[] _hits = new RaycastHit[16];
        [SerializeField] private float followSharpness = 25f;

        private float _yaw;
        private float _pitch = 15f;
        private float _currentDistance;
        private Collider _targetCollider;

        /// <summary>Rotación horizontal de la cámara (para mover al jugador relativo a ella).</summary>
        public float Yaw => _yaw;

        // ---------- Primera persona (tecla C para cambiar)
        /// <summary>true = la cámara está en los ojos del personaje.</summary>
        public bool FirstPerson { get; private set; }
        private const string PrefKey = "INTI_PrimeraPersona";
        private CharacterAnimation _anim;
        private float _eyeY = float.NaN;
        private float _defaultNear = -1f;
        private string _hint;
        private float _hintUntil;

        public void SetFirstPerson(bool on)
        {
            FirstPerson = on;
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            Camera cam = GetComponent<Camera>();
            if (cam != null)
            {
                if (_defaultNear < 0f) _defaultNear = cam.nearClipPlane;
                cam.nearClipPlane = on ? 0.05f : _defaultNear;
            }
            if (_anim == null && Target != null) _anim = Target.GetComponent<CharacterAnimation>();
            _anim?.SetHeadHidden(on);
            _eyeY = float.NaN;
            if (!on) _currentDistance = Mathf.Min(_currentDistance, 1.5f);   // sale de la cabeza suavemente
            _pitch = Mathf.Clamp(_pitch, on ? -80f : minPitch, on ? 80f : maxPitch);
            _hint = on ? "Primera persona  (C: volver a tercera)" : "Tercera persona  (C: primera persona)";
            _hintUntil = Time.time + 2.5f;
        }

        public void SetTarget(Transform target)
        {
            Target = target;
            _targetCollider = null;
            if (target != null)
            {
                // El CharacterController (la cápsula puede estar desactivada)
                CharacterController cc = target.GetComponent<CharacterController>();
                _targetCollider = cc != null ? (Collider)cc : target.GetComponent<Collider>();
            }
            if (target != null) _yaw = target.eulerAngles.y;
            _currentDistance = distance;
            _anim = target != null ? target.GetComponent<CharacterAnimation>() : null;
            if (target != null && PlayerPrefs.GetInt(PrefKey, 0) == 1) StartCoroutine(RestoreFirstPerson());
        }

        // El modelo del personaje se crea en su Start: esperar un cuadro antes de esconder la cabeza
        private System.Collections.IEnumerator RestoreFirstPerson()
        {
            yield return null;
            yield return null;
            SetFirstPerson(true);
        }

        private void Update()
        {
            HandleCursor();
            Keyboard kb = Keyboard.current;
            if (kb != null && Target != null && kb.cKey.wasPressedThisFrame && !GameUI.MenuOpen && !INTI.Tribe.DialogueUI.IsOpen)
                SetFirstPerson(!FirstPerson);
        }

        private void LateUpdate()
        {
            if (Target == null) return;

            Mouse mouse = Mouse.current;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue() * sensitivity;
                _yaw += delta.x;
                _pitch += invertY ? delta.y : -delta.y;
                _pitch = Mathf.Clamp(_pitch, FirstPerson ? -80f : minPitch, FirstPerson ? 80f : maxPitch);

                float scroll = mouse.scroll.ReadValue().y;
                bool alt = Keyboard.current != null && (Keyboard.current.leftAltKey.isPressed || Keyboard.current.rightAltKey.isPressed);
                if (alt && Mathf.Abs(scroll) > 0.01f)
                    distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);
            }

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            if (FirstPerson)
            {
                // Los ojos: a la altura de la cabeza (sigue al agacharse/saltar), un poco adelante
                if (_anim == null) _anim = Target.GetComponent<CharacterAnimation>();
                Transform head = _anim != null ? _anim.Head : null;
                float feet = _targetCollider != null ? _targetCollider.bounds.min.y : Target.position.y;
                float wantY = head != null ? head.position.y + 0.12f : feet + pivotHeight;
                _eyeY = float.IsNaN(_eyeY) ? wantY : Mathf.Lerp(_eyeY, wantY, 1f - Mathf.Exp(-15f * Time.deltaTime));
                Vector3 flatFwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
                Vector3 eye = new Vector3(Target.position.x, _eyeY, Target.position.z) + flatFwd * 0.16f;
                transform.SetPositionAndRotation(eye, rotation);
                _currentDistance = 0f;
                return;
            }
            // Altura medida desde los pies del personaje
            float feetY = _targetCollider != null ? _targetCollider.bounds.min.y : Target.position.y;
            Vector3 basePos = new Vector3(Target.position.x, feetY + pivotHeight, Target.position.z);
            Vector3 pivot = basePos + rotation * Vector3.right * shoulderOffset;

            // Si algo se interpone, acerca la cámara
            // Ignora: tu propio personaje, otros personajes (jugadores, aldeanos, caníbales)
            // y cosas pequeñas (plantas, piedras chicas) para que la cámara no salte de golpe.
            float wanted = distance;
            int n = Physics.SphereCastNonAlloc(pivot, collisionRadius, rotation * Vector3.back, _hits,
                    distance, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance <= 0f || hit.distance >= wanted) continue;
                Collider c = hit.collider;
                if (c.transform.root == Target.root) continue;
                if (c is CharacterController || c.GetComponentInParent<INTI.Combat.Health>() != null) continue;
                if (c.bounds.size.magnitude < 1.6f) continue;
                // Obstáculos delgados (troncos, postes): se ve a través, no vale la pena acercarse
                if (Mathf.Max(c.bounds.size.x, c.bounds.size.z) < 1.2f) continue;
                wanted = Mathf.Max(minDistance, hit.distance);   // nunca más cerca que la distancia mínima
            }

            // Acercarse rápido (pero no de golpe), alejarse suave
            float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
            _currentDistance = wanted < _currentDistance
                ? Mathf.MoveTowards(_currentDistance, wanted, 12f * Time.deltaTime)
                : Mathf.Lerp(_currentDistance, wanted, t * 0.4f);

            transform.SetPositionAndRotation(pivot + rotation * Vector3.back * _currentDistance, rotation);
        }

        private void OnGUI()
        {
            if (Target == null) return;
            if (FirstPerson && Cursor.lockState == CursorLockMode.Locked && !GameUI.MenuOpen && !INTI.Tribe.DialogueUI.IsOpen)
            {
                // Mira pequeña en el centro
                float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(cx - 4f, cy - 1.5f, 8f, 3f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 1.5f, cy - 4f, 3f, 8f), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.92f, 0.75f, 0.9f);
                GUI.DrawTexture(new Rect(cx - 3f, cy - 0.5f, 6f, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 0.5f, cy - 3f, 1f, 6f), Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (Time.time < _hintUntil && !string.IsNullOrEmpty(_hint))
            {
                GUI.skin = INTI.UI.IntiUI.Skin;
                var r = new Rect(Screen.width * 0.5f - 160f, Screen.height - 120f, 320f, 26f);
                GUI.Box(r, _hint);
            }
        }

        private void HandleCursor()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // Con el inventario abierto, el cursor queda libre
            if (GameUI.MenuOpen)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                return;
            }

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            // Solo bloquea el cursor ya conectado, para no estorbar los botones de conexión
            bool connected = InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Started;
            if (connected && mouse != null && mouse.leftButton.wasPressedThisFrame &&
                Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
