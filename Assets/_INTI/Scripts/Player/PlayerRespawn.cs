using System.Collections;
using FishNet.Connection;
using FishNet.Object;
using INTI.Combat;
using INTI.World;
using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 10: muerte y reaparición.
    ///  - Al morir dejas una tumba con todo tu inventario donde caíste.
    ///  - Pierdes las comidas activas.
    ///  - Reapareces en tu cama (la última donde dormiste) o en el inicio si no tienes.
    ///  - Si mueres cerca de una aldea, la tribu te pierde algo de respeto (Fase 4).
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class PlayerRespawn : NetworkBehaviour
    {
        [SerializeField] private float respawnDelay = 3f;
        [SerializeField] private Vector3 defaultSpawn = new Vector3(0f, 1f, 0f);

        private Health _health;
        private PlayerMovement _movement;
        private CharacterController _controller;

        // Servidor
        private Vector3 _spawnPoint;
        private bool _hasCustomSpawn;

        public bool HasCustomSpawn => _hasCustomSpawn;
        public Vector3 SpawnPoint => _hasCustomSpawn ? _spawnPoint : defaultSpawn;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _movement = GetComponent<PlayerMovement>();
            _controller = GetComponent<CharacterController>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _health.Died += OnDiedServer;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _health.Died -= OnDiedServer;
        }

        /// <summary>Servidor: fija la cama como punto de reaparición.</summary>
        public void ServerSetSpawn(Vector3 point)
        {
            _spawnPoint = point;
            _hasCustomSpawn = true;
        }

        /// <summary>Servidor: mueve al jugador (lo hace su dueño, por el NetworkTransform del cliente).</summary>
        public void ServerTeleport(Vector3 position)
        {
            TargetTeleport(base.Owner, position);
        }

        /// <summary>Dueño: se cayó del mapa; pide volver a su cama o al inicio.</summary>
        public void RequestRescue()
        {
            if (base.IsOwner) ServerRescue();
        }

        [ServerRpc]
        private void ServerRescue()
        {
            TargetTeleport(base.Owner, SpawnPoint);
        }

        private void OnDiedServer()
        {
            // Tumba con todo el inventario
            PlayerInventory inv = GetComponent<PlayerInventory>();
            if (inv != null && GameWorld.Instance != null)
            {
                string name = GetComponent<PlayerIdentity>()?.DisplayName ?? "";
                var items = inv.ServerTakeAll();
                if (items == null || items.Count == 0) inv.ServerNotify("No llevabas nada: no queda tumba");
                GameWorld.Instance.ServerSpawnGrave(transform.position, items, name);
            }
            GetComponent<PlayerBuffs>()?.ServerClear();

            // Fase 4: pierdes algo de respeto con la tribu cercana
            PlayerIdentity identity = GetComponent<PlayerIdentity>();
            INTI.Tools.PlaytestLog.Event($"Murió {(identity != null ? identity.DisplayName : "?")}");
            if (identity != null) INTI.Tribe.Village.ServerNotifyPlayerDied(identity, transform.position);

            TargetSetDead(base.Owner, true);
            StartCoroutine(RespawnAfterDelay());
        }

        private IEnumerator RespawnAfterDelay()
        {
            yield return new WaitForSeconds(respawnDelay);
            _health.ResetHealth();
            TargetSetDead(base.Owner, false);
            TargetTeleport(base.Owner, SpawnPoint);
            GetComponent<PlayerInventory>()?.ServerNotify(_hasCustomSpawn ? "Despertaste en tu cama" : "Reapareciste");
        }

        [TargetRpc]
        private void TargetSetDead(NetworkConnection conn, bool dead)
        {
            if (_movement == null) return;
            _movement.InputLocked = dead;
            _movement.ExternalVelocity = Vector3.zero;
        }

        [TargetRpc]
        private void TargetTeleport(NetworkConnection conn, Vector3 position)
        {
            // Con NetworkTransform "Client Authoritative", el dueño mueve su personaje
            if (_controller != null) _controller.enabled = false;
            transform.position = position;
            if (_controller != null) _controller.enabled = true;
        }
    }
}
