using FishNet.Object;
using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 5: resistencia del jugador.
    /// Correr, atacar, esquivar y hacer parry la gastan; se recupera sola tras una pausa.
    /// Si llegas a cero quedas "agotado" y no puedes correr hasta recuperar un poco.
    /// La lleva el dueño del personaje (es co-op, no hace falta validarla en el servidor).
    /// </summary>
    public class PlayerStamina : NetworkBehaviour
    {
        [SerializeField] private float max = 100f;
        [SerializeField] private float regenPerSecond = 30f;
        [Tooltip("Pausa sin gastar antes de empezar a recuperar.")]
        [SerializeField] private float regenDelay = 0.8f;
        [SerializeField] private float runCostPerSecond = 15f;
        [Tooltip("Al agotarse, no puede correr hasta llegar a este valor.")]
        [SerializeField] private float exhaustedRecoverAt = 30f;

        private PlayerMovement _movement;
        private float _current;
        private float _lastSpendTime;

        public float Current => _current;
        public float Max => max + MaxBonus + MagicMaxBonus;

        /// <summary>Bonificaciones de comida (Sprint 8). Las controla PlayerBuffs.</summary>
        public float RegenMultiplier { get; set; } = 1f;
        public float MaxBonus { get; set; }
        /// <summary>Bonificaciones de magia (GDD 0.3). Las controla PlayerMagic.</summary>
        public float MagicRegenMultiplier { get; set; } = 1f;
        public float MagicMaxBonus { get; set; }
        public bool IsExhausted { get; private set; }

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _current = max;
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            // Correr gasta poco a poco
            if (_movement != null && _movement.IsRunning)
                Spend(runCostPerSecond * Time.deltaTime);

            // Recuperación
            if (Time.time - _lastSpendTime >= regenDelay)
                _current = Mathf.Min(Max, _current + regenPerSecond * RegenMultiplier * MagicRegenMultiplier * Time.deltaTime);
            _current = Mathf.Min(_current, Max); // por si terminó una comida

            if (IsExhausted && _current >= exhaustedRecoverAt) IsExhausted = false;
            if (_movement != null) _movement.RunBlockedByStamina = IsExhausted;
        }

        /// <summary>Gasta si alcanza. Devuelve false (y no gasta) si no hay suficiente.</summary>
        public bool TryConsume(float amount)
        {
            if (amount <= 0f) return true;
            if (_current < amount) return false;
            Spend(amount);
            return true;
        }

        /// <summary>Devuelve resistencia (ej. al hacer un parry perfecto).</summary>
        public void Refund(float amount)
        {
            _current = Mathf.Min(Max, _current + amount);
        }

        private void Spend(float amount)
        {
            _current = Mathf.Max(0f, _current - amount);
            _lastSpendTime = Time.time;
            if (_current <= 0f) IsExhausted = true;
        }
    }
}
