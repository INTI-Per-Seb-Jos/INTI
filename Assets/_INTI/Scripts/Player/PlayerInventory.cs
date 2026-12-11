using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Items;
using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 7: inventario del jugador.
    /// Solo el servidor lo modifica; el dueño lo ve sincronizado (SyncList).
    /// Así nadie se duplica objetos y la partida guardada siempre coincide.
    /// </summary>
    public class PlayerInventory : NetworkBehaviour
    {
        public const int SlotCount = 20;

        private readonly SyncList<ItemSlot> _slots = new SyncList<ItemSlot>();

        // ---------- Barra rápida (estilo Minecraft): las 5 primeras casillas
        public const int HotbarSize = 5;
        private readonly SyncVar<byte> _selected = new SyncVar<byte>(0);
        public int Selected => _selected.Value;
        public ItemSlot SelectedSlot => GetSlot(_selected.Value);
        /// <summary>¿Lleva la espada en la mano?</summary>
        public bool IsArmed => SelectedSlot.Id == ItemDatabase.Espada && !SelectedSlot.IsEmpty;

        public void RequestSelect(int index)
        {
            if (!base.IsOwner) return;
            index = Mathf.Clamp(index, 0, HotbarSize - 1);
            if (index != _selected.Value) ServerSelect((byte)index);
        }

        [ServerRpc]
        private void ServerSelect(byte index) => _selected.Value = (byte)Mathf.Clamp(index, 0, HotbarSize - 1);

        /// <summary>Mover/intercambiar dos casillas (para armar tu barra rápida).</summary>
        public void RequestSwap(int a, int b)
        {
            if (base.IsOwner && a != b) ServerSwap((byte)a, (byte)b);
        }

        [ServerRpc]
        private void ServerSwap(byte a, byte b)
        {
            if (a >= _slots.Count || b >= _slots.Count) return;
            ItemSlot sa = _slots[a], sb = _slots[b];
            // Misma cosa: juntar pilas
            if (!sa.IsEmpty && sa.Id == sb.Id)
            {
                ItemDef def = ItemDatabase.Get(sa.Id);
                int max = def != null ? def.MaxStack : 1;
                int total = sa.Amount + sb.Amount;
                _slots[b] = new ItemSlot(sb.Id, Mathf.Min(max, total));
                _slots[a] = total > max ? new ItemSlot(sa.Id, total - max) : ItemSlot.Empty;
                return;
            }
            _slots[a] = sb;
            _slots[b] = sa;
        }

        /// <summary>Solo en el dueño: aviso de "+2 Madera" para el HUD.</summary>
        public event System.Action<string> Notification;

        public int Count => _slots.Count;
        public ItemSlot GetSlot(int i) => i >= 0 && i < _slots.Count ? _slots[i] : ItemSlot.Empty;

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (_slots.Count == 0)
                for (int i = 0; i < SlotCount; i++) _slots.Add(ItemSlot.Empty);
        }

        // ------------------------------------------------------------------ Consultas

        public int CountOf(ushort id)
        {
            int total = 0;
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Id == id) total += _slots[i].Amount;
            return total;
        }

        public bool Has(ushort id, int amount) => CountOf(id) >= amount;

        // ------------------------------------------------------------------ Servidor

        /// <summary>Agrega objetos. Devuelve lo que NO cupo.</summary>
        public int ServerAdd(ushort id, int amount, bool notify = true)
        {
            if (!base.IsServerInitialized || amount <= 0) return amount;
            ItemDef def = ItemDatabase.Get(id);
            if (def == null) return amount;

            int remaining = amount;

            // Primero completa pilas existentes
            for (int i = 0; i < _slots.Count && remaining > 0; i++)
            {
                ItemSlot s = _slots[i];
                if (s.Id != id || s.Amount >= def.MaxStack) continue;
                int add = Mathf.Min(def.MaxStack - s.Amount, remaining);
                _slots[i] = new ItemSlot(id, s.Amount + add);
                remaining -= add;
            }

            // Luego casilleros vacíos
            for (int i = 0; i < _slots.Count && remaining > 0; i++)
            {
                if (!_slots[i].IsEmpty) continue;
                int add = Mathf.Min(def.MaxStack, remaining);
                _slots[i] = new ItemSlot(id, add);
                remaining -= add;
            }

            int added = amount - remaining;
            if (notify && added > 0) TargetNotify(base.Owner, $"+{added} {def.Name}");
            if (notify && remaining > 0) TargetNotify(base.Owner, "Inventario lleno");
            return remaining;
        }

        /// <summary>Quita objetos si hay suficientes. Devuelve false (sin quitar nada) si no alcanza.</summary>
        public bool ServerRemove(ushort id, int amount)
        {
            if (!base.IsServerInitialized) return false;
            if (!Has(id, amount)) return false;

            int remaining = amount;
            for (int i = _slots.Count - 1; i >= 0 && remaining > 0; i--)
            {
                ItemSlot s = _slots[i];
                if (s.Id != id) continue;
                int take = Mathf.Min(s.Amount, remaining);
                int left = s.Amount - take;
                _slots[i] = left > 0 ? new ItemSlot(id, left) : ItemSlot.Empty;
                remaining -= take;
            }
            return true;
        }

        /// <summary>Quita un objeto de un casillero concreto.</summary>
        public bool ServerRemoveFromSlot(int index, int amount = 1)
        {
            if (!base.IsServerInitialized || index < 0 || index >= _slots.Count) return false;
            ItemSlot s = _slots[index];
            if (s.IsEmpty || s.Amount < amount) return false;
            int left = s.Amount - amount;
            _slots[index] = left > 0 ? new ItemSlot(s.Id, left) : ItemSlot.Empty;
            return true;
        }

        /// <summary>Vacía todo el inventario y devuelve lo que tenía (para la tumba al morir).</summary>
        public List<ItemSlot> ServerTakeAll()
        {
            var list = new List<ItemSlot>();
            if (!base.IsServerInitialized) return list;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!_slots[i].IsEmpty) list.Add(_slots[i]);
                _slots[i] = ItemSlot.Empty;
            }
            return list;
        }

        /// <summary>Copia del contenido (para guardar).</summary>
        public List<ItemSlot> Snapshot()
        {
            var list = new List<ItemSlot>();
            for (int i = 0; i < _slots.Count; i++) list.Add(_slots[i]);
            return list;
        }

        /// <summary>Reemplaza el contenido (al cargar una partida).</summary>
        public void ServerLoad(List<ItemSlot> slots)
        {
            if (!base.IsServerInitialized || slots == null) return;
            for (int i = 0; i < _slots.Count; i++)
                _slots[i] = i < slots.Count ? slots[i] : ItemSlot.Empty;
        }

        // ------------------------------------------------------------------ Usar objetos (dueño → servidor)

        /// <summary>El dueño pide usar un casillero (por ahora: comer).</summary>
        public void RequestUse(int slotIndex)
        {
            if (base.IsOwner) ServerUse(slotIndex);
        }

        [ServerRpc]
        private void ServerUse(int slotIndex)
        {
            ItemSlot s = GetSlot(slotIndex);
            ItemDef def = ItemDatabase.Get(s.Id);
            if (def == null || !def.IsFood) return;

            PlayerBuffs buffs = GetComponent<PlayerBuffs>();
            if (buffs == null) return;

            if (!buffs.ServerCanEat(def))
            {
                TargetNotify(base.Owner, "Ya estás lleno de eso");
                return;
            }
            if (ServerRemoveFromSlot(slotIndex, 1))
            {
                buffs.ServerApplyFood(def);
                TargetNotify(base.Owner, $"Comiste {def.Name}");
            }
        }

        /// <summary>Dueño: muestra un aviso local sin pasar por el servidor.</summary>
        public void LocalNotify(string text)
        {
            if (base.IsOwner) Notification?.Invoke(text);
        }

        /// <summary>Servidor: muestra un aviso en la pantalla de este jugador.</summary>
        public void ServerNotify(string text)
        {
            if (base.IsServerInitialized) TargetNotify(base.Owner, text);
        }

        [TargetRpc]
        private void TargetNotify(NetworkConnection conn, string text)
        {
            Notification?.Invoke(text);
        }
    }
}
