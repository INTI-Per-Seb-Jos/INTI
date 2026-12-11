using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Net;
using INTI.World;
using Steamworks;
using UnityEngine;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 10: identifica a cada jugador para guardar su progreso.
    /// Con Steam usa su SteamID (el mismo en cada partida). Sin Steam (pruebas en el editor)
    /// usa "local_" + su número de conexión.
    /// </summary>
    public class PlayerIdentity : NetworkBehaviour
    {
        /// <summary>Todos los jugadores presentes (más rápido que buscarlos en la escena).</summary>
        public static readonly System.Collections.Generic.List<PlayerIdentity> All = new System.Collections.Generic.List<PlayerIdentity>();

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        private readonly SyncVar<string> _displayName = new SyncVar<string>("");

        /// <summary>Clave única del jugador. Solo existe en el servidor.</summary>
        public string Key { get; private set; } = "";
        public string DisplayName => _displayName.Value;

        /// <summary>
        /// GDD 0.3: medidor OCULTO de crueldad (solo el servidor lo conoce, el jugador no lo ve).
        /// Sube al dañar o matar aldeanos y al robar. Lo usarán los finales y la reacción del mundo.
        /// </summary>
        public int Cruelty { get; private set; }

        public void ServerAddCruelty(int amount, string reason)
        {
            if (amount == 0) return;
            Cruelty = Mathf.Max(0, Cruelty + amount);
            INTI.Tools.PlaytestLog.Event($"Crueldad {DisplayName}: {(amount > 0 ? "+" : "")}{amount} ({reason}) = {Cruelty}");
        }

        public void ServerLoadCruelty(int value) => Cruelty = Mathf.Max(0, value);

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!base.IsOwner) return;

            string key, name;
            if (SteamLobby.SteamReady)
            {
                key = SteamUser.GetSteamID().ToString();
                name = SteamFriends.GetPersonaName();
            }
            else
            {
                key = "local_" + base.OwnerId;
                name = "Jugador " + (base.OwnerId + 1);
            }
            ServerRegister(key, name);
        }

        [ServerRpc]
        private void ServerRegister(string key, string name)
        {
            if (!string.IsNullOrEmpty(Key)) return; // solo una vez
            if (string.IsNullOrEmpty(key)) key = "local_" + base.OwnerId;

            // Dos jugadores con la misma clave (ej. pruebas en la misma PC): se distinguen
            foreach (PlayerIdentity other in All)
                if (other != this && other.Key == key) { key += "_" + base.OwnerId; break; }

            Key = key;
            _displayName.Value = string.IsNullOrEmpty(name) ? "Jugador" : name;
            GameWorld.Instance?.ServerOnPlayerJoined(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            // Al desconectarse, guarda su estado en memoria para el próximo guardado
            if (!string.IsNullOrEmpty(Key)) GameWorld.Instance?.ServerCapturePlayer(this);
        }
    }
}
