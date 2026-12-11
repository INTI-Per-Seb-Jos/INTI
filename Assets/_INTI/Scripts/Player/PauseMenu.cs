using System.Collections;
using FishNet;
using INTI.Net;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// GDD 0.3: el guardado ya no depende de la cama. Esc abre la pausa:
    ///   Continuar · Guardar · Guardar y salir.
    /// Guarda el anfitrión (los clientes se lo piden). En co-op el mundo no se detiene.
    /// Se crea solo al iniciar el juego.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        private bool _open;
        private bool _menuWasOpen;      // otro menú abierto el frame anterior (Esc lo cierra a él, no abre la pausa)
        private string _message = "";
        private float _messageUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("PauseMenu");
            DontDestroyOnLoad(go);
            go.AddComponent<PauseMenu>();
        }

        private static bool Connected => InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Started;
        private static bool IsHost => InstanceFinder.ServerManager != null && InstanceFinder.ServerManager.Started;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && Connected)
            {
                if (_open) SetOpen(false);
                else if (!_menuWasOpen && !GameUI.MenuOpen) SetOpen(true);
            }
            if (_open && !Connected) SetOpen(false);
        }

        private void LateUpdate() => _menuWasOpen = GameUI.MenuOpen && !_open;

        private void SetOpen(bool open)
        {
            _open = open;
            GameUI.MenuOpen = open;
            if (open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }

        private void Say(string text) { _message = text; _messageUntil = Time.unscaledTime + 3f; }

        private void Save()
        {
            if (GameWorld.Instance == null) { Say("No hay mundo que guardar"); return; }
            if (IsHost) { GameWorld.Instance.ServerSave(); Say("Partida guardada"); }
            else { GameWorld.Instance.RequestSave(); Say("Le pediste al anfitrión que guarde"); }
        }

        private IEnumerator SaveAndQuit()
        {
            Save();
            if (!IsHost) yield return new WaitForSecondsRealtime(0.5f); // que llegue el pedido
            SetOpen(false);

            SteamLobby lobby = FindAnyObjectByType<SteamLobby>();
            if (lobby != null) { lobby.LeaveLobby(); yield break; }
            if (InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Started) InstanceFinder.ClientManager.StopConnection();
            if (IsHost) InstanceFinder.ServerManager.StopConnection(true);
        }

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (!_open) return;
            Rect r = new Rect((Screen.width - 300f) * 0.5f, (Screen.height - 230f) * 0.5f, 300f, 230f);
            GUI.Box(r, "");
            GUI.Box(r, "PAUSA");
            float x = r.x + 20, w = r.width - 40, y = r.y + 36;

            if (GUI.Button(new Rect(x, y, w, 34), "Continuar")) SetOpen(false);
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Guardar")) Save();
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Guardar y salir")) StartCoroutine(SaveAndQuit());
            y += 44;

            string info = Time.unscaledTime < _messageUntil ? _message
                        : IsHost ? "El mundo sigue corriendo para tus amigos." : "Guarda el anfitrión de la partida.";
            GUI.Label(new Rect(x, y, w, 40), info);
        }
    }
}
