using FishNet;
using UnityEngine;

namespace INTI.Net
{
    /// <summary>
    /// Botones de prueba para iniciar Host / Cliente durante la prueba de concepto.
    /// Se reemplaza más adelante por el lobby de Steam.
    /// </summary>
    public class DebugNetworkHud : MonoBehaviour
    {
        private bool _confirmNew;

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (INTI.Tribe.DialogueUI.IsOpen) return;
            var server = InstanceFinder.ServerManager;
            var client = InstanceFinder.ClientManager;
            if (server == null || client == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 240, 230), GUI.skin.box);

            bool serverOn = server.Started;
            bool clientOn = client.Started;

            GUILayout.Label($"Servidor: {(serverOn ? "ON" : "off")}  |  Cliente: {(clientOn ? "ON" : "off")}");

            if (!serverOn && !clientOn)
            {
                bool hasSave = INTI.World.GameWorld.SaveExists();
                if (_confirmNew)
                {
                    GUILayout.Label("¿Empezar de cero? (la partida actual se guarda como respaldo)");
                    if (GUILayout.Button("Sí, nueva partida", GUILayout.Height(30)))
                    {
                        _confirmNew = false;
                        INTI.World.GameWorld.StartFresh = true;
                        server.StartConnection();
                        client.StartConnection();
                    }
                    if (GUILayout.Button("Cancelar", GUILayout.Height(24))) _confirmNew = false;
                    GUILayout.EndArea();
                    return;
                }
                if (hasSave && GUILayout.Button("Host: continuar partida", GUILayout.Height(35)))
                {
                    INTI.World.GameWorld.StartFresh = false;
                    server.StartConnection();
                    client.StartConnection();
                }
                if (GUILayout.Button("Host: nueva partida", GUILayout.Height(35)))
                {
                    if (hasSave) _confirmNew = true;
                    else
                    {
                        INTI.World.GameWorld.StartFresh = true;
                        server.StartConnection();
                        client.StartConnection();
                    }
                }
                if (GUILayout.Button("Unirse como cliente", GUILayout.Height(35)))
                {
                    client.StartConnection();
                }
            }
            else
            {
                if (GUILayout.Button("Desconectar", GUILayout.Height(35)))
                {
                    // El anfitrión guarda antes de cerrar la partida
                    if (serverOn && INTI.World.GameWorld.Instance != null) INTI.World.GameWorld.Instance.ServerSave();
                    if (clientOn) client.StopConnection();
                    if (serverOn) server.StopConnection(true);
                }
            }

            GUILayout.EndArea();
        }
    }
}
