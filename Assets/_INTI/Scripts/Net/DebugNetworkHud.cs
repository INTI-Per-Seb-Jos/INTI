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
        private void OnGUI()
        {
            var server = InstanceFinder.ServerManager;
            var client = InstanceFinder.ClientManager;
            if (server == null || client == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 220, 200), GUI.skin.box);

            bool serverOn = server.Started;
            bool clientOn = client.Started;

            GUILayout.Label($"Servidor: {(serverOn ? "ON" : "off")}  |  Cliente: {(clientOn ? "ON" : "off")}");

            if (!serverOn && !clientOn)
            {
                if (GUILayout.Button("Host (servidor + cliente)", GUILayout.Height(35)))
                {
                    server.StartConnection();
                    client.StartConnection();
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
                    if (clientOn) client.StopConnection();
                    if (serverOn) server.StopConnection(true);
                }
            }

            GUILayout.EndArea();
        }
    }
}
