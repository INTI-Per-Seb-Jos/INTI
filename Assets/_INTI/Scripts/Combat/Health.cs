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

        public float Current => _current.Value;
        public float Max => maxHealth;
        public bool IsDead => _current.Value <= 0f;

        private void Awake()
        {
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

        /// <summary>Aplica daño. Solo tiene efecto si se llama en el servidor.</summary>
        public void TakeDamage(float amount)
        {
            if (!base.IsServerInitialized || IsDead || amount <= 0f) return;

            _current.Value = Mathf.Max(0f, _current.Value - amount);
            if (_current.Value <= 0f)
                Died?.Invoke();
        }

        /// <summary>Restaura la vida completa. Solo servidor.</summary>
        public void ResetHealth()
        {
            if (!base.IsServerInitialized) return;
            _current.Value = maxHealth;
        }

        private void OnHealthChange(float prev, float next, bool asServer)
        {
            // Evita disparar el evento dos veces en el host (servidor + cliente en la misma PC).
            if (asServer && base.IsClientInitialized) return;
            HealthChanged?.Invoke(prev, next);
        }
    }
}
