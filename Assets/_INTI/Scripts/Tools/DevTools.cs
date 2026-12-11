using FishNet;
using INTI.Items;
using INTI.Player;
using INTI.Tribe;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Tools
{
    /// <summary>
    /// Sprints 17-18: herramientas para integrar y probar.
    ///   F1 (solo el anfitrión): panel de pruebas — cambiar la hora, lanzar un asalto,
    ///      darse materiales o comida, subir/bajar la confianza con la aldea, guardar.
    ///   F2 (todos): formulario de opinión del playtest. Se envía al anfitrión y queda
    ///      en su archivo de sesión.
    /// Se agrega solo: no hace falta ponerlo en la escena.
    /// </summary>
    public class DevTools : MonoBehaviour
    {
        private bool _devOpen, _formOpen, _sent;
        private int _noticed = -1, _fun = 0;
        private string _best = "", _change = "";
        private GUIStyle _small;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("DevTools");
            DontDestroyOnLoad(go);
            go.AddComponent<DevTools>();
        }

        private static bool IsHost => InstanceFinder.IsServerStarted && InstanceFinder.IsClientStarted;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f1Key.wasPressedThisFrame && IsHost) Toggle(ref _devOpen, ref _formOpen);
            if (kb.f2Key.wasPressedThisFrame && InstanceFinder.IsClientStarted) { Toggle(ref _formOpen, ref _devOpen); _sent = false; }
        }

        private static void Toggle(ref bool open, ref bool other)
        {
            open = !open;
            if (open) other = false;
            GameUI.MenuOpen = open;
        }

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (_small == null) { _small = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 13 }; }
            if (_devOpen && IsHost) DrawDev();
            if (_formOpen) DrawForm();
        }

        // ------------------------------------------------------------------ F1: panel del anfitrión

        private void DrawDev()
        {
            Rect r = new Rect(Screen.width - 300f, 60f, 280f, 640f);
            GUI.Box(r, "PANEL DE PRUEBAS (F1)");
            GameWorld w = GameWorld.Instance;
            Transform me = Village.LocalPlayer();
            PlayerIdentity id = me != null ? me.GetComponent<PlayerIdentity>() : null;
            PlayerInventory inv = me != null ? me.GetComponent<PlayerInventory>() : null;

            _bx = r.x + 10; _by = r.y + 28; _bw = r.width - 20;
            float x = _bx, bw = _bw;

            if (w != null)
            {
                GUI.Label(new Rect(x, _by, bw, 20), $"Hora {(int)w.Hour:00}:{(int)(w.Hour % 1 * 60):00} · Día {w.Day} · Asalto: {(w.RaidActive ? "sí" : "no")}", _small); _by += 22;
                if (B("Ir al amanecer (6:30)")) w.ServerSetHour(6.5f);
                if (B("Ir al mediodía (12:00)")) w.ServerSetHour(12f);
                if (B("Ir al anochecer (20:50)")) w.ServerSetHour(20.85f);
                if (B("Lanzar un asalto ahora")) w.ServerStartRaid();
                if (B("Terminar el asalto")) w.ServerEndRaid();
                if (B("Guardar partida")) w.ServerSave();
            }
            if (inv != null)
            {
                if (B("Darme materiales (20 de cada uno)"))
                {
                    inv.ServerAdd(ItemDatabase.Madera, 20); inv.ServerAdd(ItemDatabase.Piedra, 20); inv.ServerAdd(ItemDatabase.Fibra, 20);
                }
                if (B("Darme comida y semillas"))
                {
                    inv.ServerAdd(ItemDatabase.PescadoAsado, 5); inv.ServerAdd(ItemDatabase.Papa, 5); inv.ServerAdd(ItemDatabase.Camote, 5);
                }
                if (B("Darme 3 mullu")) inv.ServerAdd(ItemDatabase.Mullu, 3);
                if (B("Darme los 4 amuletos"))
                {
                    inv.ServerAdd(ItemDatabase.Crucifijo, 1); inv.ServerAdd(ItemDatabase.AmuletoIllapa, 1);
                    inv.ServerAdd(ItemDatabase.AmuletoQuilla, 1); inv.ServerAdd(ItemDatabase.AmuletoInti, 1);
                }
            }
            INTI.Magic.PlayerMagic magic = me != null ? me.GetComponent<INTI.Magic.PlayerMagic>() : null;
            if (magic != null)
            {
                if (B("Llenar el definitivo")) magic.ServerDevFillCharge();
                if (B("Cambiar set de magias aquí")) magic.ServerOpenSanctuary();
                GUI.Label(new Rect(x, _by, bw, 20), $"Afinidad: Fe {magic.Affinity(INTI.Magic.School.FeCatolica)} · Illapa {magic.Affinity(INTI.Magic.School.Illapa)} · Quilla {magic.Affinity(INTI.Magic.School.MamaQuilla)} · Inti {magic.Affinity(INTI.Magic.School.Inti)}", _small); _by += 20;
            }
            if (id != null) { GUI.Label(new Rect(x, _by, bw, 20), $"Crueldad (oculta): {id.Cruelty}", _small); _by += 22; }
            Village v = me != null ? Village.Nearest(me.position) : null;
            if (v != null && id != null)
            {
                if (B("+30 confianza con la aldea")) v.ServerDevAdjust(id, +30f, 0f);
                if (B("−30 confianza con la aldea")) v.ServerDevAdjust(id, -30f, 0f);
            }
            GUI.Label(new Rect(x, _by, bw, 40), "Registro: " + (PlaytestLog.CurrentFile ?? "(aún vacío)"), _small);
        }

        private float _bx, _by, _bw;

        private bool B(string label)
        {
            bool pressed = GUI.Button(new Rect(_bx, _by, _bw, 26), label);
            _by += 30;
            return pressed;
        }

        // ------------------------------------------------------------------ F2: opinión del playtest

        private void DrawForm()
        {
            Rect r = new Rect((Screen.width - 520f) * 0.5f, (Screen.height - 430f) * 0.5f, 520f, 430f);
            GUI.Box(r, "");
            GUI.Box(r, "TU OPINIÓN (F2)");
            float x = r.x + 16, y = r.y + 34, w = r.width - 32;

            if (_sent)
            {
                GUI.Label(new Rect(x, y, w, 60), "¡Gracias! Tu opinión llegó al anfitrión.", _small);
                if (GUI.Button(new Rect(x, r.yMax - 40, w, 28), "Cerrar")) { _formOpen = false; GameUI.MenuOpen = false; }
                return;
            }

            GUI.Label(new Rect(x, y, w, 40), "1. ¿Notaste que la tribu te trataba distinto según lo que hiciste?", _small); y += 38;
            string[] opts = { "Sí, claramente", "Un poco", "No" };
            _noticed = GUI.Toolbar(new Rect(x, y, w, 26), _noticed, opts); y += 36;

            GUI.Label(new Rect(x, y, w, 20), "2. ¿Qué tan divertido fue? (1 a 5)", _small); y += 22;
            _fun = GUI.Toolbar(new Rect(x, y, w, 26), _fun, new[] { "1", "2", "3", "4", "5" }); y += 36;

            GUI.Label(new Rect(x, y, w, 20), "3. ¿Qué fue lo mejor?", _small); y += 22;
            _best = GUI.TextField(new Rect(x, y, w, 26), _best, 200); y += 34;

            GUI.Label(new Rect(x, y, w, 20), "4. ¿Qué cambiarías?", _small); y += 22;
            _change = GUI.TextField(new Rect(x, y, w, 26), _change, 200); y += 40;

            GUI.enabled = _noticed >= 0;
            if (GUI.Button(new Rect(x, y, w, 30), "Enviar"))
            {
                string text =
                    $"¿Notó el trato distinto?: {opts[_noticed]}\n" +
                    $"Diversión: {_fun + 1}/5\n" +
                    $"Lo mejor: {_best}\n" +
                    $"Cambiaría: {_change}";
                if (GameWorld.Instance != null) GameWorld.Instance.SubmitFeedback(text);
                _sent = true;
            }
            GUI.enabled = true;
            if (GUI.Button(new Rect(x, y + 36, w, 26), "Cancelar")) { _formOpen = false; GameUI.MenuOpen = false; }
        }
    }
}
