using INTI.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Magic
{
    /// <summary>
    /// Ventana del lugar sagrado: elegir el set de magias (1 definitivo + 2 ranuras libres).
    /// Se abre al rezar en tu cama. Solo puedes elegir hechizos de escuelas cuyo amuleto llevas.
    /// Placeholder con OnGUI (luego irá en el diario).
    /// </summary>
    public class MagicUI : MonoBehaviour
    {
        private static MagicUI _instance;
        private PlayerMagic _magic;
        private byte _ult, _s1, _s2;
        private Vector2 _scroll;
        private string _hover = "";
        private GUIStyle _small, _title;

        public static bool IsOpen => _instance != null && _instance._magic != null;

        public static void Open(PlayerMagic magic)
        {
            if (_instance == null)
            {
                var go = new GameObject("MagicUI");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<MagicUI>();
            }
            _instance._magic = magic;
            _instance._ult = magic.Ultimate;
            _instance._s1 = magic.Slot1;
            _instance._s2 = magic.Slot2;
            GameUI.MenuOpen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Close()
        {
            _magic = null;
            GameUI.MenuOpen = false;
        }

        private void Update()
        {
            if (_magic == null) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
        }

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (_magic == null) return;
            if (_small == null)
            {
                _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
                _title = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            }

            Rect r = new Rect((Screen.width - 640f) * 0.5f, (Screen.height - 520f) * 0.5f, 640f, 520f);
            GUI.Box(r, "");
            GUI.Box(r, "LUGAR SAGRADO — SET DE MAGIAS");
            float x = r.x + 14, w = r.width - 28, y = r.y + 28;

            GUI.Label(new Rect(x, y, w, 20), $"Definitivo: {NameOf(_ult)}   ·   Ranura 1 (Z): {NameOf(_s1)}   ·   Ranura 2 (X): {NameOf(_s2)}", _small);
            y += 22;
            GUI.Label(new Rect(x, y, w, 20),
                $"Afinidad — Fe {_magic.Affinity(School.FeCatolica)} · Illapa {_magic.Affinity(School.Illapa)} · Quilla {_magic.Affinity(School.MamaQuilla)} · Inti {_magic.Affinity(School.Inti)}", _small);
            y += 24;

            Rect view = new Rect(x, y, w, r.yMax - y - 90);
            Rect content = new Rect(0, 0, w - 20, 4 * (24 + 5 * 26) + 10);
            _scroll = GUI.BeginScrollView(view, _scroll, content);
            float cy = 0f;
            _hover = "";
            for (int s = 0; s < 4; s++)
            {
                School school = (School)s;
                bool has = _magic.HasAmulet(school);
                GUI.color = PlayerMagic.SchoolColor(school);
                GUI.Label(new Rect(0, cy, content.width, 22), SpellDatabase.SchoolName(school) + (has ? "" : "   (necesitas el amuleto)"), _title);
                GUI.color = Color.white;
                cy += 24;

                GUI.enabled = has;
                foreach (int idx in new[] { 0, 1, 2, 3, 9 })
                {
                    SpellDef d = SpellDatabase.Get((byte)(s * 10 + idx));
                    if (d == null) continue;
                    string kind = d.Kind == SpellKind.Activa ? $"activa · {d.FaithCost:0} Fe · {d.Cooldown:0} s"
                                : d.Kind == SpellKind.Pasiva ? "pasiva" : "definitivo";
                    Rect lr = new Rect(10, cy, content.width - 230, 24);
                    GUI.Label(lr, $"{d.Name}  <{kind}>", _small);
                    if (lr.Contains(Event.current.mousePosition)) _hover = d.Name + ": " + d.Description;

                    if (d.Kind == SpellKind.Definitivo)
                    {
                        if (GUI.Button(new Rect(content.width - 215, cy, 205, 22), _ult == d.Id ? "> Definitivo" : "Elegir definitivo")) _ult = d.Id;
                    }
                    else
                    {
                        if (GUI.Button(new Rect(content.width - 215, cy, 100, 22), _s1 == d.Id ? "> Ranura 1" : "Ranura 1"))
                        { _s1 = d.Id; if (_s2 == d.Id) _s2 = SpellDatabase.None; }
                        if (GUI.Button(new Rect(content.width - 110, cy, 100, 22), _s2 == d.Id ? "> Ranura 2" : "Ranura 2"))
                        { _s2 = d.Id; if (_s1 == d.Id) _s1 = SpellDatabase.None; }
                    }
                    cy += 26;
                }
                GUI.enabled = true;
            }
            GUI.EndScrollView();

            GUI.Label(new Rect(x, r.yMax - 86, w, 40), string.IsNullOrEmpty(_hover) ? "Pasa el mouse sobre un hechizo para ver qué hace. Las pasivas también ocupan una ranura." : _hover, _small);
            if (GUI.Button(new Rect(x, r.yMax - 40, w * 0.5f - 5, 28), "Guardar set"))
            {
                _magic.RequestLoadout(_ult, _s1, _s2);
                Close();
            }
            if (GUI.Button(new Rect(x + w * 0.5f + 5, r.yMax - 40, w * 0.5f - 5, 28), "Cerrar (Esc)")) Close();
        }

        private static string NameOf(byte id)
        {
            SpellDef d = SpellDatabase.Get(id);
            return d != null ? d.Name : "—";
        }
    }
}
