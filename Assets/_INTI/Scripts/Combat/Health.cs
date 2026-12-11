using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace INTI.Combat
{
    /// <summary>
    /// Vida sincronizada. Solo el servidor la modifica; todos los clientes reciben el valor.
    /// Sirve para el muñeco de prueba, enemigos y (más adelante) jugadores.
    /// </summary>
    public class Health : NetworkBehaviour
    {
        [SerializeField] private float maxHealth = 100f;

        private readonly SyncVar<float> _current = new SyncVar<float>(100f);

        /// <summary>(vidaAnterior, vidaNueva) — se dispara en servidor y clientes.</summary>
        public event Action<float, float> HealthChanged;
        /// <summary>Solo en el servidor, cuando la vida llega a 0.</summary>
        public event Action Died;
        /// <summary>Solo en el servidor: (daño aplicado, atacante). Para aggro, aturdimiento, etc.</summary>
        public event Action<float, Transform> Damaged;

        private IDamageInterceptor[] _interceptors;

        public float Current => _current.Value;
        public float Max => maxHealth;
        public bool IsDead => _current.Value <= 0f;

        private void Awake()
        {
            _interceptors = GetComponents<IDamageInterceptor>();
            _current.OnChange += OnHealthChange;
        }

        private void OnDestroy()
        {
            _current.OnChange -= OnHealthChange;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _current.Value = maxHealth;
        }

        /// <summary>
        /// Aplica daño. Solo tiene efecto si se llama en el servidor.
        /// attacker: quién golpea (para el parry y, más adelante, la reputación).
        /// </summary>
        public void TakeDamage(float amount, Transform attacker = null)
        {
            if (!base.IsServerInitialized || IsDead || amount <= 0f) return;

            // Esquiva, parry, armaduras... pueden reducir o anular el golpe
            if (_interceptors != null)
            {
                foreach (IDamageInterceptor interceptor in _interceptors)
                {
                    if (interceptor.Intercept(ref amount, attacker)) return;
                    if (amount <= 0f) return;
                }
            }

            _current.Value = Mathf.Max(0f, _current.Value - amount);
            Damaged?.Invoke(amount, attacker);
            if (_current.Value <= 0f)
                Died?.Invoke();
        }

        /// <summary>Cura una cantidad. Solo servidor.</summary>
        public void Heal(float amount)
        {
            if (!base.IsServerInitialized || IsDead || amount <= 0f) return;
            _current.Value = Mathf.Min(maxHealth, _current.Value + amount);
        }

        /// <summary>Restaura la vida completa. Solo servidor.</summary>
        public void ResetHealth()
        {
            if (!base.IsServerInitialized) return;
            _current.Value = maxHealth;
        }

        private float _lastNotified = float.NaN;

        private void OnHealthChange(float prev, float next, bool asServer)
        {
            // En el host este callback llega dos veces (como servidor y como cliente) y,
            // según el caso, solo una de ellas. Avisamos una sola vez por cada valor nuevo.
            if (!float.IsNaN(_lastNotified) && Mathf.Approximately(next, _lastNotified)) return;
            float previous = float.IsNaN(_lastNotified) ? prev : _lastNotified;
            _lastNotified = next;
            HealthChanged?.Invoke(previous, next);
        }
    }
}
