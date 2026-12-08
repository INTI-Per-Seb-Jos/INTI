using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Prueba de concepto (Sprint 0/1): movimiento básico sincronizado con FishNet.
    /// Solo el dueño del objeto lee el input; el NetworkTransform replica la posición a los demás.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : NetworkBehaviour
    {
        [Header("Movimiento")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float turnSpeed = 720f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float jumpHeight = 1.2f;

        [Header("Cámara")]
        [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 3f, -6f);

        private CharacterController _controller;
        private Transform _camera;
        private float _verticalVelocity;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            // Solo el jugador local controla este personaje y se lleva la cámara.
            if (!base.IsOwner)
            {
                enabled = false;
                return;
            }

            if (Camera.main != null)
                _camera = Camera.main.transform;
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // Input WASD
            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed) input.y -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
            input = Vector2.ClampMagnitude(input, 1f);

            // Movimiento relativo a la cámara
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;
            if (_camera != null)
            {
                forward = Vector3.ProjectOnPlane(_camera.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(_camera.right, Vector3.up).normalized;
            }
            Vector3 move = (forward * input.y + right * input.x) * moveSpeed;

            // Girar hacia donde camina
            if (move.sqrMagnitude > 0.01f)
            {
                Quaternion target = Quaternion.LookRotation(move, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
            }

            // Gravedad y salto
            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            if (_controller.isGrounded && kb.spaceKey.wasPressedThisFrame)
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;

            _controller.Move(move * Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (!base.IsOwner || _camera == null) return;

            // Cámara simple en tercera persona (se reemplaza luego por Cinemachine)
            Vector3 desired = transform.position + cameraOffset;
            _camera.position = Vector3.Lerp(_camera.position, desired, 10f * Time.deltaTime);
            _camera.LookAt(transform.position + Vector3.up * 1.5f);
        }
    }
}
