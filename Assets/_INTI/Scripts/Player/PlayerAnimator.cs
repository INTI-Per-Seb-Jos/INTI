using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 3: conecta el movimiento con el Animator del modelo.
    /// Calcula la velocidad a partir de cuánto se movió el personaje, así funciona igual
    /// para tu jugador y para los demás (que se mueven por el NetworkTransform),
    /// sin enviar nada extra por la red.
    ///
    /// Parámetros que debe tener el Animator Controller (Sebastiam):
    ///   Speed    (float)  velocidad horizontal en m/s
    ///   Grounded (bool)   tocando el suelo
    ///   VerticalSpeed (float)  para saltar / caer
    /// Si todavía no hay modelo ni Animator, el script no hace nada.
    /// </summary>
    public class PlayerAnimator : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private float speedSmoothing = 10f;
        [SerializeField] private float groundCheckDistance = 0.25f;
        [SerializeField] private LayerMask groundMask = ~0;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int VerticalSpeedHash = Animator.StringToHash("VerticalSpeed");

        private Vector3 _lastPosition;
        private float _speed;
        private Collider _collider;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _lastPosition = transform.position;
            _collider = GetComponent<Collider>();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 delta = transform.position - _lastPosition;
            _lastPosition = transform.position;

            float planar = new Vector3(delta.x, 0f, delta.z).magnitude / dt;
            _speed = Mathf.Lerp(_speed, planar, 1f - Mathf.Exp(-speedSmoothing * dt));

            if (animator == null || animator.runtimeAnimatorController == null) return;

            // Desde los pies, funcione el pivote del modelo donde funcione
            Vector3 origin = _collider != null
                ? new Vector3(_collider.bounds.center.x, _collider.bounds.min.y + 0.1f, _collider.bounds.center.z)
                : transform.position + Vector3.up * 0.1f;
            bool grounded = Physics.Raycast(origin, Vector3.down,
                0.1f + groundCheckDistance, groundMask, QueryTriggerInteraction.Ignore);

            animator.SetFloat(SpeedHash, _speed);
            animator.SetBool(GroundedHash, grounded);
            animator.SetFloat(VerticalSpeedHash, delta.y / dt);
        }
    }
}
