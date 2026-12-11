using System.Collections.Generic;
using FishNet.Object;
using INTI.Combat;
using INTI.Items;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// HUD provisional del jugador local (se reemplaza por la interfaz final en el Sprint 29):
    ///  - Vida, resistencia y comidas activas.
    ///  - Texto de interacción ("E: Talar árbol").
    ///  - Avisos (+2 Madera, ¡PARRY!, Partida guardada...).
    ///  - Modo construcción (B): pieza elegida y su costo.
    ///  - Inventario (Tab): clic en una comida para comerla.
    /// </summary>
    public class PlayerHud : NetworkBehaviour
    {
        private Health _health;
        private PlayerStamina _stamina;
        private PlayerDefense _defense;
        private PlayerInventory _inventory;
        private PlayerInteractor _interactor;
        private PlayerBuilder _builder;
        private PlayerBuffs _buffs;
        private INTI.Magic.PlayerMagic _magic;

        private readonly List<(string text, float until)> _notices = new List<(string, float)>();
        private string _bigMessage = "";
        private float _bigMessageUntil;
        private bool _inventoryOpen;
        private Texture2D _pixel;
        private GUIStyle _center, _big, _small, _count, _rich, _cd;
        private int _picked = -1;   // casilla tomada en el inventario (para moverla)

        private void Awake()
        {
            _health = GetComponent<Health>();
            _stamina = GetComponent<PlayerStamina>();
            _defense = GetComponent<PlayerDefense>();
            _inventory = GetComponent<PlayerInventory>();
            _interactor = GetComponent<PlayerInteractor>();
            _builder = GetComponent<PlayerBuilder>();
            _buffs = GetComponent<PlayerBuffs>();
            _magic = GetComponent<INTI.Magic.PlayerMagic>();
            _pixel = Texture2D.whiteTexture;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!base.IsOwner) { enabled = false; return; }
            if (_defense != null) _defense.Feedback += ShowBig;
            if (_inventory != null) _inventory.Notification += AddNotice;
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (_defense != null) _defense.Feedback -= ShowBig;
            if (_inventory != null) _inventory.Notification -= AddNotice;
            if (base.IsOwner) GameUI.MenuOpen = false;
        }

        private void Update()
        {
            if (!base.IsOwner) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame)
            {
                _inventoryOpen = !_inventoryOpen;
                GameUI.MenuOpen = _inventoryOpen;
                _picked = -1;
            }

            // Barra rápida: 1-5 o la rueda del mouse (Alt + rueda = zoom de cámara). F: usar (comer).
            bool building = _builder != null && _builder.IsBuilding;
            if (_inventory != null && kb != null && !GameUI.MenuOpen && !building)
            {
                Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };
                for (int i = 0; i < keys.Length; i++)
                    if (kb[keys[i]].wasPressedThisFrame) _inventory.RequestSelect(i);
                Mouse mouse = Mouse.current;
                bool alt = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
                if (mouse != null && !alt)
                {
                    float sc = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(sc) > 0.01f)
                    {
                        int n = PlayerInventory.HotbarSize;
                        _inventory.RequestSelect(((_inventory.Selected - (int)Mathf.Sign(sc)) % n + n) % n);
                    }
                }
                if (kb.fKey.wasPressedThisFrame)
                {
                    ItemDef sel = ItemDatabase.Get(_inventory.SelectedSlot.Id);
                    if (sel != null && sel.IsFood) _inventory.RequestUse(_inventory.Selected);
                }
            }
            _notices.RemoveAll(n => Time.time > n.until);
        }

        private void ShowBig(string text) { _bigMessage = text; _bigMessageUntil = Time.time + 0.8f; }

        private void AddNotice(string text)
        {
            _notices.Add((text, Time.time + 3f));
            if (_notices.Count > 6) _notices.RemoveAt(0);
        }

        // ------------------------------------------------------------------ Dibujo

        private void OnGUI()
        {
            if (!base.IsOwner) return;
            GUI.skin = INTI.UI.IntiUI.Skin;
            EnsureStyles();
            if (INTI.Tribe.DialogueUI.IsOpen) return;   // escena de diálogo: pantalla limpia

            // Barras estilo pixel art (medallón + marco dorado)
            const float S = 2.5f;                         // tamaño del píxel del arte
            Vector2 bar = INTI.UI.IntiUI.FancyBarSize(S);
            float x = 14f, y = Screen.height - 150f;      // fila de arriba
            float y2 = y + bar.y - 6f;                    // fila de abajo

            if (_health != null)
                INTI.UI.IntiUI.FancyBar(new Vector2(x, y), S, _health.Current / Mathf.Max(1f, _health.Max), INTI.UI.IntiUI.BarKind.Vida,
                    _health.IsDead ? "Muerto..." : $"{Mathf.CeilToInt(_health.Current)} / {Mathf.CeilToInt(_health.Max)}", _small);
            if (_stamina != null)
                INTI.UI.IntiUI.FancyBar(new Vector2(x, y2), S, _stamina.Current / Mathf.Max(1f, _stamina.Max), INTI.UI.IntiUI.BarKind.Resistencia,
                    _stamina.IsExhausted ? "¡Agotado!" : $"{Mathf.CeilToInt(_stamina.Current)} / {Mathf.CeilToInt(_stamina.Max)}", _small);

            // Magia y fe: Fe, carga del definitivo y ranuras
            if (_magic != null)
            {
                float mx = x + bar.x + 10f;
                INTI.UI.IntiUI.FancyBar(new Vector2(mx, y), S, _magic.Faith / Mathf.Max(1f, _magic.MaxFaith), INTI.UI.IntiUI.BarKind.Fe,
                    $"Fe {Mathf.FloorToInt(_magic.Faith)}", _small);
                bool ready = _magic.Charge >= 100f;
                INTI.UI.IntiUI.FancyBar(new Vector2(mx, y2), S, _magic.Charge / 100f, INTI.UI.IntiUI.BarKind.Definitivo,
                    ready ? "¡Listo! (V)" : $"{Mathf.FloorToInt(_magic.Charge)}%", _small);

            }

            // Comidas activas
            if (_buffs != null)
            {
                float fy = y - 24f;
                foreach (PlayerBuffs.ActiveFood f in _buffs.Foods)
                {
                    GUI.Label(new Rect(x, fy, 300f, 20f), $"• {ItemDatabase.NameOf(f.ItemId)}  {Mathf.CeilToInt(f.Remaining)}s", _small);
                    fy -= 18f;
                }
            }

            if (GameWorld.Instance != null)
            {
                float hr = GameWorld.Instance.Hour;
                string phase = GameWorld.Instance.IsNight ? "Noche" : hr >= 18f ? "Atardecer" : "Día";
                Rect clock = new Rect(Screen.width - 170f, Screen.height - 40f, 155f, 30f);
                GUI.Box(clock, "");
                INTI.UI.IntiUI.Shadowed(clock, $"{(int)hr:00}:{(int)((hr % 1f) * 60f):00} · {phase}", _center);
            }

            INTI.UI.IntiUI.Shadowed(new Rect(x, Screen.height - 24f, 1100f, 20f),
                "Clic izq: combo · Clic der: fuerte · Ctrl: esquivar · Q: parry (mantener: bloquear) · Z/X/V: magia · Shift: correr · E: usar · B: construir · Tab: inventario · Esc: pausa · F2: opinión · F3: PS2", _small);

            // Texto de interacción
            if (_interactor != null && !string.IsNullOrEmpty(_interactor.CurrentPrompt) && !_inventoryOpen)
                INTI.UI.IntiUI.Shadowed(new Rect(0, Screen.height * 0.62f, Screen.width, 30f), _interactor.CurrentPrompt, _center);

            // Avisos (arriba a la derecha, debajo del panel de Steam)
            float ny = 220f;
            foreach (var n in _notices)
            {
                INTI.UI.IntiUI.Shadowed(new Rect(Screen.width - 330f, ny, 320f, 22f), n.text, _small);
                ny += 20f;
            }

            // Mensaje grande (parry, esquiva)
            if (Time.time < _bigMessageUntil)
            {
                _big.normal.textColor = _bigMessage.StartsWith("¡") ? new Color(1f, 0.85f, 0.3f) : Color.white;
                INTI.UI.IntiUI.Shadowed(new Rect(0, Screen.height * 0.3f, Screen.width, 50), _bigMessage, _big);
            }

            if (_magic != null) DrawPowers();
            if (!(_builder != null && _builder.IsBuilding)) DrawHotbar();
            if (_builder != null && _builder.IsBuilding) DrawBuildPanel();
            if (_inventoryOpen) DrawInventory();
        }

        // ------------------------------------------------------------------ Barra rápida (arriba al centro)

        private void DrawHotbar()
        {
            if (_inventory == null) return;
            const float cell = 54f, gap = 8f;
            int n = PlayerInventory.HotbarSize;
            float total = n * cell + (n - 1) * gap;
            float x0 = (Screen.width - total) * 0.5f, y0 = 14f;
            for (int i = 0; i < n; i++)
            {
                ItemSlot s = _inventory.GetSlot(i);
                Texture icon = s.IsEmpty ? null : INTI.UI.IntiUI.Icon(s.Id);
                INTI.UI.IntiUI.HotbarSlot(new Rect(x0 + i * (cell + gap), y0, cell, cell), icon, s.Amount, (i + 1).ToString(),
                    i == _inventory.Selected, _small);
            }
            ItemDef sel = ItemDatabase.Get(_inventory.SelectedSlot.Id);
            string name = _inventory.SelectedSlot.IsEmpty || sel == null ? "Manos vacías (puñetazos)"
                        : sel.Id == ItemDatabase.Espada ? sel.Name + " (en la mano)"
                        : sel.IsFood ? sel.Name + "  ·  F: comer" : sel.Name;
            var st = new GUIStyle(_small) { alignment = TextAnchor.UpperCenter };
            INTI.UI.IntiUI.Shadowed(new Rect(0, y0 + cell + 6f, Screen.width, 20f), name, st);
        }

        // ------------------------------------------------------------------ Poderes (columna de la izquierda, estilo Hades)

        private void DrawPowers()
        {
            float size = 74f, x = 18f, y = Mathf.Max(260f, Screen.height * 0.3f), gap = 16f;
            byte[] ids = { _magic.Slot1, _magic.Slot2, _magic.Ultimate };
            string[] keys = { "Z", "X", "V" };
            for (int i = 0; i < 3; i++)
            {
                INTI.Magic.SpellDef d = INTI.Magic.SpellDatabase.Get(ids[i]);
                if (d == null) continue;
                Rect r = new Rect(x, y, size, size);
                Texture icon = INTI.UI.IntiUI.Icon(INTI.Magic.SpellDatabase.AmuletOf(d.School));
                Color col = INTI.Magic.PlayerMagic.SchoolColor(d.School);
                bool hasAmulet = _magic.HasAmulet(d.School);
                float frac = 0f; string center = ""; bool glow = false; bool dim = !hasAmulet;
                string info;
                if (d.Kind == INTI.Magic.SpellKind.Definitivo)
                {
                    float charge = _magic.Charge / 100f;
                    frac = 1f - charge;
                    glow = charge >= 1f && hasAmulet;
                    center = glow ? "" : $"{Mathf.FloorToInt(charge * 100f)}%";
                    info = glow ? "¡Listo!" : "Definitivo (se carga peleando)";
                }
                else if (d.Kind == INTI.Magic.SpellKind.Pasiva)
                {
                    keys[i] = "—";
                    info = "Pasiva (siempre activa)";
                }
                else
                {
                    float left = _magic.CooldownLeft(i);
                    frac = d.Cooldown > 0f ? left / d.Cooldown : 0f;
                    center = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
                    if (_magic.Faith < d.FaithCost) dim = true;
                    info = $"{d.FaithCost:0} Fe · {d.Cooldown:0} s";
                }
                INTI.UI.IntiUI.PowerTile(r, icon, col, keys[i], frac, center, glow, dim, _small, _cd);

                // nombre al costado (se lee rápido de reojo)
                INTI.UI.IntiUI.Shadowed(new Rect(x + size + 10f, y + 14f, 240f, 20f), d.Name, _small);
                var sub = new GUIStyle(_small) { fontSize = 11 };
                sub.normal.textColor = hasAmulet ? new Color(0.85f, 0.8f, 0.7f) : new Color(0.9f, 0.45f, 0.4f);
                INTI.UI.IntiUI.Shadowed(new Rect(x + size + 10f, y + 34f, 240f, 18f), hasAmulet ? info : "Falta el amuleto", sub);
                y += size + gap;
            }
        }

        private static string SpellName(byte id)
        {
            INTI.Magic.SpellDef d = INTI.Magic.SpellDatabase.Get(id);
            return d != null ? d.Name : "—";
        }

        private string SlotText(byte id, int slot)
        {
            INTI.Magic.SpellDef d = INTI.Magic.SpellDatabase.Get(id);
            if (d == null) return "—";
            if (d.Kind == INTI.Magic.SpellKind.Pasiva) return d.Name + " (pasiva)";
            float cd = _magic.CooldownLeft(slot);
            return cd > 0f ? $"{d.Name} ({cd:0}s)" : d.Name;
        }

        private void DrawBuildPanel()
        {
            Rect r = new Rect(Screen.width * 0.5f - 240f, 16f, 480f, 82f);
            INTI.UI.IntiUI.Panel(r, "");
            PieceDef sel = PieceDatabase.Get(_builder.Selected);
            GUI.Label(new Rect(r.x + 14, r.y + 10, 450, 22), $"CONSTRUIR: {sel.Name}  ({PieceDatabase.CostText(sel)})", _small);

            string list = "";
            for (int i = 0; i < PieceDatabase.BuildMenu.Length; i++)
            {
                PieceDef d = PieceDatabase.Get(PieceDatabase.BuildMenu[i]);
                list += (d.Type == sel.Type ? $"[{i + 1} {d.Name}]" : $"{i + 1} {d.Name}") + "   ";
            }
            GUI.Label(new Rect(r.x + 14, r.y + 32, 450, 22), list, _small);
            GUI.Label(new Rect(r.x + 14, r.y + 54, 450, 22), "Clic: colocar · R: girar · B: salir", _small);
        }

        private void DrawInventory()
        {
            if (_inventory == null) return;
            const int cols = 5;
            const float cell = 72f, pad = 8f;
            int rows = Mathf.CeilToInt(_inventory.Count / (float)cols);
            float pw = cols * (cell + pad) + pad + 16f, ph = rows * (cell + pad) + pad + 120f;
            Rect panel = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            INTI.UI.IntiUI.Panel(panel, "INVENTARIO");

            string hoverText = "";
            for (int i = 0; i < _inventory.Count; i++)
            {
                int cx = i % cols, cy = i / cols;
                Rect c = new Rect(panel.x + 8f + pad + cx * (cell + pad), panel.y + 34f + cy * (cell + pad), cell, cell);
                bool hover = INTI.UI.IntiUI.Slot(c);
                if (i < PlayerInventory.HotbarSize && i == _inventory.Selected)
                    INTI.UI.IntiUI.Shadowed(new Rect(c.x + 4, c.y + 2, 30, 16), "^", _small);
                if (i == _picked)
                {
                    Color oc = GUI.color; GUI.color = new Color(0.86f, 0.66f, 0.28f, 0.35f);
                    GUI.DrawTexture(c, Texture2D.whiteTexture); GUI.color = oc;
                }

                ItemSlot s = _inventory.GetSlot(i);

                // Clic izquierdo: tomar y soltar en otra casilla (para armar la barra rápida). Clic derecho: comer.
                if (hover && Event.current.type == EventType.MouseDown)
                {
                    ItemDef d0 = ItemDatabase.Get(s.Id);
                    if (Event.current.button == 1 && d0 != null && d0.IsFood) _inventory.RequestUse(i);
                    else if (Event.current.button == 0)
                    {
                        if (_picked < 0) { if (!s.IsEmpty) _picked = i; }
                        else { _inventory.RequestSwap(_picked, i); _picked = -1; }
                    }
                    Event.current.Use();
                }

                if (s.IsEmpty) continue;
                ItemDef def = ItemDatabase.Get(s.Id);

                Texture icon = def != null && def.Icon != null ? (Texture)def.Icon.texture : INTI.UI.IntiUI.Icon(s.Id);
                GUI.DrawTexture(new Rect(c.x + 12, c.y + 6, cell - 24, cell - 24), icon, ScaleMode.ScaleToFit);
                if (s.Amount > 1)
                    INTI.UI.IntiUI.Shadowed(new Rect(c.x + 4, c.y + cell - 22, cell - 8, 20), "x" + s.Amount, _count);

                if (hover && def != null)
                {
                    hoverText = $"<b>{def.Name}</b>" + (string.IsNullOrEmpty(def.Description) ? "" : "  ·  " + def.Description)
                              + (def.IsFood ? "  ·  <color=#E6B95A>clic derecho: comer</color>" : "");
                }
            }

            Rect info = new Rect(panel.x + 16f, panel.yMax - 78f, pw - 32f, 64f);
            INTI.UI.IntiUI.Slot(info);
            _rich.normal.textColor = INTI.UI.IntiUI.Cream;
            GUI.Label(new Rect(info.x + 8, info.y + 6, info.width - 16, info.height - 12),
                string.IsNullOrEmpty(hoverText)
                    ? (_picked >= 0 ? "Elige dónde ponerlo (la primera fila es tu barra rápida, teclas 1-5)."
                                    : "Clic: mover un objeto · Clic derecho: comer · La primera fila es tu barra rápida (1-5) · Tab: cerrar")
                    : hoverText, _rich);
        }

        private void Bar(Rect r, float ratio, Color color, string label)
            => INTI.UI.IntiUI.Bar(r, ratio, color, label, _small);

        private void EnsureStyles()
        {
            if (_center != null) return;
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            _small.normal.textColor = Color.white;
            _center = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _center.normal.textColor = new Color(1f, 0.95f, 0.8f);
            _big = new GUIStyle(GUI.skin.label) { fontSize = 32, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _count = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            _count.normal.textColor = Color.white;
            _rich = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = true };
            _cd = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _cd.normal.textColor = Color.white;
        }
    }
}
