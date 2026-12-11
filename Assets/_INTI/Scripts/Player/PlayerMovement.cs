using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 3: movimiento en tercera persona sincronizado con FishNet.
    /// WASD = caminar · Shift = correr · Espacio = saltar.
    /// Solo el dueño lee el input; el NetworkTransform replica la posición a los demás.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : NetworkBehaviour
    {
        [Header("Movimiento")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float runSpeed = 7f;
        [SerializeField] private float acceleration = 12f;
        [SerializeField] private float turnSpeed = 720f;

        [Header("Salto y gravedad")]
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float jumpHeight = 1.2f;
        [SerializeField] private float coyoteTime = 0.12f;

        private CharacterController _controller;
        private ThirdPersonCamera _camera;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private float _lastGroundedTime;
        private float _nextRescue;

        /// <summary>Velocidad horizontal actual (m/s).</summary>
        public float CurrentSpeed => _planarVelocity.magnitude;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsRunning { get; private set; }

        /// <summary>Bloqueos de correr: mientras ataca o sin resistencia.</summary>
        public bool RunBlockedByAttack { get; set; }
        public bool RunBlockedByStamina { get; set; }
        public bool CanRun => !RunBlockedByAttack && !RunBlockedByStamina;

        /// <summary>
        /// Si es true, el input del jugador se ignora y se usa ExternalVelocity
        /// (esquiva, aturdimiento, muerte).
        /// </summary>
        public bool InputLocked { get; set; }
        public Vector3 ExternalVelocity { get; set; }

        /// <summary>Dirección de input actual relativa a la cámara (para la esquiva).</summary>
        public Vector3 WishDirection { get; private set; }

        /// <summary>Yaw de la cámara local (o del personaje si no hay cámara).</summary>
        public float CameraYaw => _camera != null ? _camera.Yaw : transform.eulerAngles.y;

        /// <summary>Multiplicador de velocidad (ej. 0.3 mientras ataca). Lo controla PlayerAttack.</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        /// <summary>Si es true, el personaje no gira hacia donde camina (ej. durante un golpe).</summary>
        public bool RotationLocked { get; set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (!base.IsOwner)
            {
                enabled = false;
                return;
            }

            // La Main Camera pasa a seguir a tu jugador
            Camera cam = Camera.main;
            if (cam != null)
            {
                _camera = cam.GetComponent<ThirdPersonCamera>();
                if (_camera == null) _camera = cam.gameObject.AddComponent<ThirdPersonCamera>();
                _camera.SetTarget(transform);
            }
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (base.IsOwner && _camera != null && _camera.Target == transform)
                _camera.SetTarget(null);
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            // Red de seguridad: si cae al vacío, vuelve a su cama o al inicio
            if (transform.position.y < -30f && Time.time >= _nextRescue)
            {
                _nextRescue = Time.time + 2f;
                _verticalVelocity = 0f;
                GetComponent<PlayerRespawn>()?.RequestRescue();
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // ---------- Input
            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed) input.y -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
            input = Vector2.ClampMagnitude(input, 1f);

            IsRunning = !InputLocked && CanRun && kb.leftShiftKey.isPressed && input.sqrMagnitude > 0.01f;

            // ---------- Dirección relativa a la cámara
            float yaw = _camera != null ? _camera.Yaw : transform.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wishDir = yawRot * new Vector3(input.x, 0f, input.y);
            WishDirection = wishDir;

            float targetSpeed = (IsRunning ? runSpeed : walkSpeed) * SpeedMultiplier;
            Vector3 targetVelocity = wishDir * targetSpeed;
            if (InputLocked)
                _planarVelocity = ExternalVelocity;
            else
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetVelocity, acceleration * targetSpeed * Time.deltaTime);

            // ---------- Girar hacia donde camina
            // Primera persona: el cuerpo siempre mira hacia donde mira la cámara
            if (_camera != null && _camera.FirstPerson && !InputLocked)
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            else if (!InputLocked && !RotationLocked && wishDir.sqrMagnitude > 0.01f)
            {
                Quaternion target = Quaternion.LookRotation(wishDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
            }

            // ---------- Gravedad y salto (con "coyote time")
            if (_controller.isGrounded)
            {
                _lastGroundedTime = Time.time;
                if (_verticalVelocity < 0f) _verticalVelocity = -2f;
            }

            bool canJump = Time.time - _lastGroundedTime <= coyoteTime;
            if (!InputLocked && canJump && kb.spaceKey.wasPressedThisFrame)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _lastGroundedTime = -1f;
            }
            _verticalVelocity += gravity * Time.deltaTime;

            Vector3 move = _planarVelocity;
            move.y = _verticalVelocity;
            _controller.Move(move * Time.deltaTime);
        }
    }
}
