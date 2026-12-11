using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using INTI.Combat;
using INTI.Items;
using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 8: bonificaciones de comida (estilo Valheim, pero sin hambre que castigue).
    /// - Hasta 3 comidas distintas activas a la vez.
    /// - No puedes repetir la misma comida mientras siga activa.
    /// - Cada comida da: regeneración de vida, recuperación de resistencia más rápida
    ///   y resistencia máxima extra, durante un tiempo.
    /// El servidor decide y cura; el dueño recibe la lista para su resistencia y su HUD.
    /// </summary>
    public class PlayerBuffs : NetworkBehaviour
    {
        public const int MaxFoods = 3;

        public class ActiveFood
        {
            public ushort ItemId;
            public float EndsAt;
            public FoodEffect Effect;
            public float Remaining => Mathf.Max(0f, EndsAt - Time.time);
        }

        private readonly List<ActiveFood> _foods = new List<ActiveFood>(); // en servidor y en el dueño
        private Health _health;
        private PlayerStamina _stamina;
        private float _healAcc, _nextHeal;

        public IReadOnlyList<ActiveFood> Foods => _foods;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _stamina = GetComponent<PlayerStamina>();
        }

        private void Update()
        {
            // Quitar las que vencieron (servidor y dueño por separado)
            bool changed = _foods.RemoveAll(f => f.Remaining <= 0f) > 0;

            if (base.IsServerInitialized && _health != null && !_health.IsDead)
            {
                float regen = 0f;
                foreach (ActiveFood f in _foods) regen += f.Effect.HealthRegen;
                // Se acumula y se aplica 1 vez por segundo (Sprint 21: menos tráfico de red)
                if (regen > 0f && _health.Current < _health.Max) _healAcc += regen * Time.deltaTime;
                if (_healAcc > 0f && Time.time >= _nextHeal)
                {
                    _nextHeal = Time.time + 1f;
                    _health.Heal(_healAcc);
                    _healAcc = 0f;
                }
            }

            if (base.IsOwner && (changed || Time.frameCount % 30 == 0)) ApplyToStamina();
        }

        // ------------------------------------------------------------------ Servidor

        public bool ServerCanEat(ItemDef def)
        {
            if (def?.Food == null) return false;
            if (_foods.Count >= MaxFoods) return false;
            foreach (ActiveFood f in _foods) if (f.ItemId == def.Id) return false;
            return true;
        }

        public void ServerApplyFood(ItemDef def)
        {
            if (!ServerCanEat(def)) return;
            _foods.Add(new ActiveFood { ItemId = def.Id, Effect = def.Food, EndsAt = Time.time + def.Food.Duration });
            TargetFoodAdded(base.Owner, def.Id, def.Food.Duration);
        }

        /// <summary>Al morir se pierden las comidas activas.</summary>
        public void ServerClear()
        {
            _foods.Clear();
            TargetClear(base.Owner);
        }

        // ------------------------------------------------------------------ Dueño

        [TargetRpc]
        private void TargetFoodAdded(NetworkConnection conn, ushort itemId, float duration)
        {
            if (base.IsServerInitialized) { ApplyToStamina(); return; } // host: ya está en la lista
            ItemDef def = ItemDatabase.Get(itemId);
            if (def?.Food == null) return;
            _foods.RemoveAll(f => f.ItemId == itemId);
            _foods.Add(new ActiveFood { ItemId = itemId, Effect = def.Food, EndsAt = Time.time + duration });
            ApplyToStamina();
        }

        [TargetRpc]
        private void TargetClear(NetworkConnection conn)
        {
            _foods.Clear();
            ApplyToStamina();
        }

        private void ApplyToStamina()
        {
            if (_stamina == null) return;
            float mult = 1f, bonus = 0f;
            foreach (ActiveFood f in _foods)
            {
                mult *= Mathf.Max(0.1f, f.Effect.StaminaRegenMult);
                bonus += f.Effect.MaxStaminaBonus;
            }
            _stamina.RegenMultiplier = mult;
            _stamina.MaxBonus = bonus;
        }
    }
}
