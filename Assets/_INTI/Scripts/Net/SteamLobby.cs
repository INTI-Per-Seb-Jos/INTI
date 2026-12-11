using FishNet;
using Steamworks;
using UnityEngine;

namespace INTI.Net
{
    /// <summary>
    /// Sprint 2: lobby de Steam para el cooperativo.
    /// - Inicia Steam (no hace falta importar SteamManager.unitypackage).
    /// - "Crear lobby": crea un lobby solo para amigos y arranca como Host.
    /// - "Invitar amigos": abre el overlay de Steam para invitar.
    /// - Al aceptar una invitación, se une automáticamente al Host.
    /// Requiere: Steam abierto, Steamworks.NET, y FishySteamworks como transporte del NetworkManager.
    /// Durante el desarrollo se usa el AppID 480 (Spacewar) del archivo steam_appid.txt.
    /// </summary>
    public class SteamLobby : MonoBehaviour
    {
        private const string HostAddressKey = "HostAddress";

        [SerializeField] private int maxPlayers = 8;

        public static bool SteamReady { get; private set; }
        public CSteamID CurrentLobby { get; private set; } = CSteamID.Nil;
        private bool _confirmNew;

        private Callback<LobbyCreated_t> _lobbyCreated;
        private Callback<GameLobbyJoinRequested_t> _joinRequested;
        private Callback<LobbyEnter_t> _lobbyEntered;
        private string _status = "";

        // ---------------------------------------------------------- Steam

        private void Awake()
        {
            if (SteamReady) return;

            try
            {
                SteamReady = SteamAPI.Init();
            }
            catch (System.DllNotFoundException e)
            {
                Debug.LogError("[SteamLobby] No se encontró steam_api64.dll: " + e.Message);
                SteamReady = false;
            }

            if (!SteamReady)
            {
                _status = "Steam no inició. ¿Está Steam abierto?";
                Debug.LogError("[SteamLobby] " + _status);
                return;
            }

            _lobbyCreated = Callback<LobbyCreated_t>.Create(OnLobbyCreated);
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            _lobbyEntered = Callback<LobbyEnter_t>.Create(OnLobbyEntered);

            _status = "Steam listo: " + SteamFriends.GetPersonaName();
            Debug.Log("[SteamLobby] " + _status);
        }

        private void Update()
        {
            if (SteamReady) SteamAPI.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            LeaveLobby();
            if (SteamReady)
            {
                SteamAPI.Shutdown();
                SteamReady = false;
            }
        }

        // ---------------------------------------------------------- Lobby

        public void CreateLobby()
        {
            if (!SteamReady) return;
            _status = "Creando lobby...";
            SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxPlayers);
        }

        public void InviteFriends()
        {
            if (!SteamReady || CurrentLobby == CSteamID.Nil) return;
            SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobby);
        }

        public void LeaveLobby()
        {
            // El anfitrión guarda antes de cerrar la partida
            if (InstanceFinder.ServerManager != null && InstanceFinder.ServerManager.Started)
                INTI.World.GameWorld.Instance?.ServerSave();

            var client = InstanceFinder.ClientManager;
            var server = InstanceFinder.ServerManager;
            if (client != null && client.Started) client.StopConnection();
            if (server != null && server.Started) server.StopConnection(true);

            if (SteamReady && CurrentLobby != CSteamID.Nil)
                SteamMatchmaking.LeaveLobby(CurrentLobby);

            CurrentLobby = CSteamID.Nil;
            _status = SteamReady ? "Fuera del lobby" : _status;
        }

        private void OnLobbyCreated(LobbyCreated_t data)
        {
            if (data.m_eResult != EResult.k_EResultOK)
            {
                _status = "No se pudo crear el lobby: " + data.m_eResult;
                Debug.LogError("[SteamLobby] " + _status);
                return;
            }

            CurrentLobby = new CSteamID(data.m_ulSteamIDLobby);
            // Los clientes se conectan al SteamID del host.
            SteamMatchmaking.SetLobbyData(CurrentLobby, HostAddressKey, SteamUser.GetSteamID().ToString());
            SteamMatchmaking.SetLobbyData(CurrentLobby, "name", SteamFriends.GetPersonaName() + " · INTI");

            InstanceFinder.ServerManager.StartConnection();
            InstanceFinder.ClientManager.StartConnection();
            _status = "Lobby creado. Invita a tus amigos.";
            Debug.Log("[SteamLobby] Lobby " + CurrentLobby + " creado; host iniciado.");
        }

        private void OnJoinRequested(GameLobbyJoinRequested_t data)
        {
            // El jugador aceptó una invitación o hizo "Unirse a la partida" desde Steam.
            _status = "Uniéndose al lobby...";
            SteamMatchmaking.JoinLobby(data.m_steamIDLobby);
        }

        private void OnLobbyEntered(LobbyEnter_t data)
        {
            CurrentLobby = new CSteamID(data.m_ulSteamIDLobby);

            // El host también recibe este callback al crear su lobby: él no se conecta como cliente remoto.
            // (No basta con revisar ServerManager.Started: el servidor tarda unos frames en arrancar.)
            if (SteamMatchmaking.GetLobbyOwner(CurrentLobby) == SteamUser.GetSteamID()) return;

            string hostAddress = SteamMatchmaking.GetLobbyData(CurrentLobby, HostAddressKey);
            if (string.IsNullOrEmpty(hostAddress))
            {
                _status = "El lobby no tiene dirección del host.";
                Debug.LogError("[SteamLobby] " + _status);
                return;
            }

            InstanceFinder.TransportManager.Transport.SetClientAddress(hostAddress);
            InstanceFinder.ClientManager.StartConnection();
            _status = "Conectando con el host...";
            Debug.Log("[SteamLobby] Conectando con el host " + hostAddress);
        }

        // ---------------------------------------------------------- UI de prueba

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (INTI.Tribe.DialogueUI.IsOpen) return;
            GUILayout.BeginArea(new Rect(Screen.width - 250, 10, 240, 230), GUI.skin.box);
            GUILayout.Label("STEAM");
            GUILayout.Label(_status);

            if (SteamReady)
            {
                if (CurrentLobby == CSteamID.Nil)
                {
                    bool hasSave = INTI.World.GameWorld.SaveExists();
                    if (_confirmNew)
                    {
                        GUILayout.Label("¿Empezar de cero? La partida actual se guarda como respaldo.");
                        if (GUILayout.Button("Sí, nueva partida", GUILayout.Height(30)))
                        {
                            _confirmNew = false;
                            INTI.World.GameWorld.StartFresh = true;
                            CreateLobby();
                        }
                        if (GUILayout.Button("Cancelar", GUILayout.Height(24))) _confirmNew = false;
                    }
                    else
                    {
                        if (hasSave && GUILayout.Button("Continuar partida (Host)", GUILayout.Height(32)))
                        {
                            INTI.World.GameWorld.StartFresh = false;
                            CreateLobby();
                        }
                        if (GUILayout.Button("Nueva partida (Host)", GUILayout.Height(32)))
                        {
                            if (hasSave) _confirmNew = true;
                            else { INTI.World.GameWorld.StartFresh = true; CreateLobby(); }
                        }
                        GUILayout.Label("Para unirte: acepta la invitación de tu amigo en Steam.");
                    }
                }
                else
                {
                    if (GUILayout.Button("Invitar amigos", GUILayout.Height(32)))
                        InviteFriends();
                    if (GUILayout.Button("Salir del lobby", GUILayout.Height(28)))
                        LeaveLobby();
                }
            }

            GUILayout.EndArea();
        }
    }
}
