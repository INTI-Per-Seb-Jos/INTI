using System.Collections.Generic;
using INTI.Items;
using UnityEngine;

namespace INTI.UI
{
    /// <summary>
    /// Estilo visual propio de INTI para todas las interfaces (OnGUI):
    /// paneles de color tierra con borde ocre y esquinas escalonadas (motivo andino),
    /// botones de terracota, barras con marco y brillo, casillas de inventario
    /// e íconos de objetos en pixel art (16×16, estilo PS2). Todo se genera por código.
    ///
    /// Uso: al inicio de cada OnGUI → GUI.skin = IntiUI.Skin;
    /// </summary>
    public static class IntiUI
    {
        // ---------------------------------------------------------------- Paleta
        public static readonly Color Cream = new Color(0.96f, 0.91f, 0.80f);
        public static readonly Color Gold = new Color(0.86f, 0.66f, 0.28f);
        public static readonly Color Earth = new Color(0.11f, 0.08f, 0.06f, 0.93f);
        public static readonly Color Terracotta = new Color(0.52f, 0.25f, 0.14f);

        private static GUISkin _skin;
        private static Texture2D _panel, _btn, _btnHover, _btnActive, _slot, _slotHover, _pixel, _field, _thumb;
        private static readonly Dictionary<ushort, Texture2D> _icons = new Dictionary<ushort, Texture2D>();

        /// <summary>Solo se puede pedir dentro de OnGUI.</summary>
        public static GUISkin Skin
        {
            get
            {
                if (_skin != null) return _skin;
                BuildTextures();
                GUISkin baseSkin = GUI.skin;
                _skin = ScriptableObject.CreateInstance<GUISkin>();
                _skin.name = "INTI";
                _skin.font = baseSkin.font;

                _skin.label = new GUIStyle(baseSkin.label) { fontSize = 13, wordWrap = true };
                _skin.label.normal.textColor = Cream;

                _skin.box = new GUIStyle(baseSkin.box)
                {
                    fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter,
                    border = new RectOffset(9, 9, 9, 9), padding = new RectOffset(10, 10, 9, 8),
                };
                _skin.box.normal.background = _panel;
                _skin.box.normal.textColor = Gold;

                _skin.window = new GUIStyle(_skin.box);

                _skin.button = new GUIStyle(baseSkin.button)
                {
                    fontSize = 13, fontStyle = FontStyle.Bold, border = new RectOffset(4, 4, 4, 4),
                    padding = new RectOffset(6, 6, 4, 4), wordWrap = true,
                };
                _skin.button.normal.background = _btn;
                _skin.button.hover.background = _btnHover;
                _skin.button.active.background = _btnActive;
                _skin.button.focused.background = _btn;
                _skin.button.onNormal.background = _btnActive;
                _skin.button.normal.textColor = Cream;
                _skin.button.hover.textColor = Color.white;
                _skin.button.active.textColor = Gold;
                _skin.button.onNormal.textColor = Gold;

                _skin.toggle = new GUIStyle(baseSkin.toggle);
                _skin.toggle.normal.textColor = Cream;
                _skin.toggle.onNormal.textColor = Gold;

                _skin.textField = new GUIStyle(baseSkin.textField) { fontSize = 13, border = new RectOffset(3, 3, 3, 3), padding = new RectOffset(5, 5, 4, 4) };
                _skin.textField.normal.background = _field;
                _skin.textField.focused.background = _field;
                _skin.textField.hover.background = _field;
                _skin.textField.normal.textColor = Cream;
                _skin.textField.focused.textColor = Color.white;
                _skin.textArea = new GUIStyle(_skin.textField) { wordWrap = true };

                _skin.verticalScrollbar = new GUIStyle(baseSkin.verticalScrollbar) { fixedWidth = 10 };
                _skin.verticalScrollbar.normal.background = _field;
                _skin.verticalScrollbarThumb = new GUIStyle(baseSkin.verticalScrollbarThumb) { fixedWidth = 10 };
                _skin.verticalScrollbarThumb.normal.background = _thumb;
                _skin.verticalScrollbarUpButton = baseSkin.verticalScrollbarUpButton;
                _skin.verticalScrollbarDownButton = baseSkin.verticalScrollbarDownButton;
                _skin.horizontalScrollbar = baseSkin.horizontalScrollbar;
                _skin.horizontalScrollbarThumb = baseSkin.horizontalScrollbarThumb;
                _skin.horizontalScrollbarLeftButton = baseSkin.horizontalScrollbarLeftButton;
                _skin.horizontalScrollbarRightButton = baseSkin.horizontalScrollbarRightButton;
                _skin.horizontalSlider = baseSkin.horizontalSlider;
                _skin.horizontalSliderThumb = baseSkin.horizontalSliderThumb;
                _skin.verticalSlider = baseSkin.verticalSlider;
                _skin.verticalSliderThumb = baseSkin.verticalSliderThumb;
                _skin.scrollView = baseSkin.scrollView;
                _skin.customStyles = baseSkin.customStyles;
                _skin.settings.cursorColor = Gold;
                _skin.settings.selectionColor = new Color(0.86f, 0.66f, 0.28f, 0.4f);
                return _skin;
            }
        }

        // ================================================================ Piezas para el HUD

        /// <summary>Barra con marco oscuro, relleno con brillo arriba y marcas cada 10%.</summary>
        public static void Bar(Rect r, float ratio, Color fill, string label, GUIStyle labelStyle)
        {
            BuildTextures();
            Color old = GUI.color;
            GUI.color = new Color(0.04f, 0.03f, 0.02f, 0.9f);
            GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), _pixel);
            GUI.color = new Color(0.22f, 0.16f, 0.11f, 0.95f);
            GUI.DrawTexture(r, _pixel);
            float w = r.width * Mathf.Clamp01(ratio);
            GUI.color = fill;
            GUI.DrawTexture(new Rect(r.x, r.y, w, r.height), _pixel);
            GUI.color = Color.Lerp(fill, Color.white, 0.35f);
            GUI.DrawTexture(new Rect(r.x, r.y, w, Mathf.Max(2f, r.height * 0.3f)), _pixel);
            GUI.color = new Color(0f, 0f, 0f, 0.25f);
            for (int i = 1; i < 10; i++) GUI.DrawTexture(new Rect(r.x + r.width * i / 10f, r.y, 1f, r.height), _pixel);
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.8f);
            GUI.DrawTexture(new Rect(r.x - 2, r.y - 2, r.width + 4, 1f), _pixel);
            GUI.color = old;
            if (!string.IsNullOrEmpty(label))
            {
                Shadowed(new Rect(r.x + 5f, r.y - 2f, r.width, r.height + 4f), label, labelStyle);
            }
        }

        /// <summary>Texto con sombra (se lee sobre cualquier fondo).</summary>
        public static void Shadowed(Rect r, string text, GUIStyle style)
        {
            Color c = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
        }

        /// <summary>Casilla de inventario (resaltada si el mouse está encima).</summary>
        private static GUIStyle _slotStyle, _slotHoverStyle;

        public static bool Slot(Rect r)
        {
            BuildTextures();
            if (_slotStyle == null)
            {
                _slotStyle = new GUIStyle { border = new RectOffset(1, 1, 1, 1) };
                _slotStyle.normal.background = _slot;
                _slotHoverStyle = new GUIStyle { border = new RectOffset(1, 1, 1, 1) };
                _slotHoverStyle.normal.background = _slotHover;
            }
            bool hover = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint) (hover ? _slotHoverStyle : _slotStyle).Draw(r, false, false, false, false);
            return hover;
        }

        /// <summary>Panel con título (sin texto en el GUI.Box para dibujar el título con sombra).</summary>
        public static void Panel(Rect r, string title)
        {
            GUI.Box(r, "");
            if (string.IsNullOrEmpty(title)) return;
            var st = new GUIStyle(Skin.box) { normal = { background = null, textColor = Gold } };
            Shadowed(new Rect(r.x, r.y + 2, r.width, 24), title, st);
        }


        // ================================================================ Barras de pixel art (medallón + marco dorado)

        public enum BarKind { Vida, Resistencia, Fe, Definitivo }
        private const int BW = 104, BH = 24;
        private static readonly Dictionary<BarKind, Texture2D> _barFrames = new Dictionary<BarKind, Texture2D>();

        /// <summary>
        /// Barra estilo pixel art: medallón con ícono, marco dorado con remates escalonados (andenes),
        /// chakana en el centro y punta. pos = esquina superior izquierda; scale = tamaño del píxel.
        /// </summary>
        public static void FancyBar(Vector2 pos, float scale, float ratio, BarKind kind, string label, GUIStyle labelStyle)
        {
            BuildTextures();
            if (!_barFrames.TryGetValue(kind, out Texture2D frame)) { frame = BarFrame(kind); _barFrames[kind] = frame; }
            float s = scale;
            GUI.DrawTexture(new Rect(pos.x, pos.y, BW * s, BH * s), frame);

            Color fill, hl, sh;
            switch (kind)
            {
                case BarKind.Vida: fill = C(214, 52, 64); hl = C(240, 110, 120); sh = C(150, 30, 44); break;
                case BarKind.Resistencia: fill = C(90, 180, 70); hl = C(150, 220, 120); sh = C(50, 110, 40); break;
                case BarKind.Fe: fill = C(214, 170, 60); hl = C(250, 214, 120); sh = C(150, 110, 30); break;
                default: fill = C(240, 130, 30); hl = C(255, 190, 90); sh = C(170, 80, 20); break;
            }
            int px = Mathf.RoundToInt(70 * Mathf.Clamp01(ratio));   // en píxeles del arte: se llena "a saltos"
            if (px > 0)
            {
                float x = pos.x + 24 * s, w = px * s;
                Color old = GUI.color;
                GUI.color = hl; GUI.DrawTexture(new Rect(x, pos.y + 9 * s, w, s), _pixel);
                GUI.color = fill; GUI.DrawTexture(new Rect(x, pos.y + 10 * s, w, 3 * s), _pixel);
                GUI.color = sh; GUI.DrawTexture(new Rect(x, pos.y + 13 * s, w, 2 * s), _pixel);
                GUI.color = old;
            }
            if (!string.IsNullOrEmpty(label))
                Shadowed(new Rect(pos.x + 27 * s, pos.y + 8 * s, 66 * s, 8 * s), label, labelStyle);
        }

        private static readonly Dictionary<Color, Texture2D> _hearts = new Dictionary<Color, Texture2D>();

        /// <summary>Corazón de pixel art del color de la actitud de la tribu.</summary>
        public static Texture2D AttitudeIcon(Color c)
        {
            if (_hearts.TryGetValue(c, out Texture2D t)) return t;
            string[] heart = { "..........", ".kk...kk..", "kcck.kcck.", "kcwckccck.", "kcccccccDk", ".kccccDk..", "..kccDk...", "...kDk....", "....k.....", ".........." };
            Color dark = new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 1f), light = Color.Lerp(c, Color.white, 0.6f);
            t = new Texture2D(10, 10, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 10; y++)
                for (int x = 0; x < 10; x++)
                {
                    char ch = heart[y][x];
                    Color col = ch == 'k' ? new Color(0.08f, 0.05f, 0.03f, 1f) : ch == 'c' ? new Color(c.r, c.g, c.b, 1f)
                              : ch == 'D' ? dark : ch == 'w' ? light : Color.clear;
                    t.SetPixel(x, 9 - y, col);
                }
            t.Apply();
            _hearts[c] = t;
            return t;
        }

        public static Vector2 FancyBarSize(float scale) => new Vector2(BW * scale, BH * scale);

        private static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        private static Texture2D BarFrame(BarKind kind)
        {
            Color K = C(20, 12, 8), G = C(222, 168, 64), GL = C(250, 214, 120), GD = C(160, 106, 36);
            Color BR = C(150, 96, 64), BRL = C(178, 120, 84), WELL = C(42, 28, 22);
            var px = new Color[BW * BH];
            System.Action<int, int, Color> put = (x, y, col) =>
            {
                if (x < 0 || y < 0 || x >= BW || y >= BH) return;
                px[(BH - 1 - y) * BW + x] = col;     // y hacia abajo
            };

            // Medallón
            float cx = 12f, cy = 12f;
            for (int y = 0; y < BH; y++)
                for (int x = 0; x < 26; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    if (d > 10.6f) continue;
                    Color col;
                    if (d > 9.6f) col = K;
                    else if (d > 8.0f) col = y > cy + 2 ? GD : (y < cy - 5 ? GL : G);
                    else if (d > 7.2f) col = K;
                    else col = x < cx ? BRL : BR;
                    put(x, y, col);
                }
            // Remates escalonados (andenes) arriba, abajo y a la izquierda del medallón
            for (int k = 0; k < 3; k++)
                for (int t = -k; t <= k; t++)
                {
                    Color col = k == 2 ? GD : G;
                    put(12 + t, k, col); put(12 + t, 23 - k, col); put(k, 12 + t, col);
                }
            // Cuerpo de la barra
            const int x0 = 22, x1 = 96;
            for (int x = x0; x < x1; x++)
            {
                put(x, 6, K); put(x, 17, K);
                put(x, 7, GL); put(x, 8, G); put(x, 15, G); put(x, 16, GD);
                for (int y = 9; y < 15; y++) put(x, y, WELL);
            }
            for (int y = 9; y < 15; y++) put(95, y, K);
            // Punta escalonada
            for (int i = 0; i < 8; i++)
            {
                int x = 96 + i;
                int half = Mathf.Max(0, 5 - i) + (i < 6 ? 1 : 0);
                int ya = Mathf.FloorToInt(11.5f - half), yb = Mathf.FloorToInt(12.5f + half);
                for (int y = ya; y < yb; y++)
                {
                    bool edge = y == ya || y == yb - 1 || x == BW - 1;
                    put(x, y, edge ? K : (y < 12 ? GL : GD));
                }
            }
            // Chakana escalonada en el centro (arriba y abajo)
            int sx = 59;
            int[] widths = { 5, 3, 1 };
            for (int k = 0; k < 3; k++)
                for (int t = -(widths[k] / 2); t <= widths[k] / 2; t++)
                {
                    put(sx + t, 5 - k, k < 2 ? G : GL);
                    put(sx + t, 18 + k, k < 2 ? G : GL);
                }
            put(sx - 3, 5, K); put(sx + 3, 5, K); put(sx - 3, 18, K); put(sx + 3, 18, K);

            // Ícono 10×10 dentro del medallón
            string[] icon;
            switch (kind)
            {
                case BarKind.Vida: icon = new[] { "..........", ".kk...kk..", "krrk.krrk.", "krwrkrrrk.", "krrrrrrRk.", ".krrrrRk..", "..krrRk...", "...kRk....", "....k.....", ".........." }; break;
                case BarKind.Resistencia: icon = new[] { "......kk..", ".....kgk..", "....kgk...", "...kggk...", "..kggggk..", "...kgGk...", "..kgGk....", "..kGk.....", ".kk.......", ".........." }; break;
                case BarKind.Fe: icon = new[] { "....kk....", "...kyyk...", "...kyYk...", ".kkkyYkkk.", "kyyyyyyYYk", "kYYYyYYYYk", ".kkkyYkkk.", "...kyYk...", "...kyYk...", "....kk...." }; break;
                default: icon = new[] { "k...kk...k", ".k.kook.k.", "..kooook..", ".koooOOok.", "koooOOOOok", "koooOOOOok", ".kooOOOok.", "..koOOok..", ".k.kook.k.", "k...kk...k" }; break;
            }
            for (int j = 0; j < 10; j++)
                for (int i = 0; i < 10; i++)
                {
                    char ch = icon[j][i];
                    if (ch == '.') continue;
                    Color col = ch == 'k' ? K : ch == 'r' ? C(214, 52, 64) : ch == 'R' ? C(150, 30, 44) : ch == 'w' ? C(255, 210, 210)
                              : ch == 'g' ? C(110, 200, 90) : ch == 'G' ? C(50, 120, 50) : ch == 'y' ? GL : ch == 'Y' ? C(190, 130, 40)
                              : ch == 'o' ? C(255, 170, 40) : C(200, 110, 20);
                    put(7 + i, 7 + j, col);
                }

            var t2 = new Texture2D(BW, BH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t2.SetPixels(px); t2.Apply();
            return t2;
        }

        // ================================================================ Tejido andino (franjas decorativas)

        private static Texture2D _textile, _vignette;

        /// <summary>Patrón de tejido: rombos escalonados rojo/ocre/crema sobre fondo oscuro (24×12, se repite).</summary>
        public static Texture2D Textile
        {
            get
            {
                if (_textile != null) return _textile;
                const int w = 24, h = 12;
                _textile = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                Color bg = new Color(0.12f, 0.07f, 0.05f), red = new Color(0.66f, 0.16f, 0.10f), ochre = new Color(0.86f, 0.62f, 0.22f),
                      cream = new Color(0.93f, 0.86f, 0.70f), dark = new Color(0.30f, 0.12f, 0.08f);
                for (int x = 0; x < w; x++)
                    for (int y = 0; y < h; y++)
                    {
                        int cx = x % 12 - 6, cy = y - 6;
                        int d = Mathf.Abs(cx) + Mathf.Abs(cy);                 // rombo
                        int step = (Mathf.Abs(cx) / 2 + Mathf.Abs(cy) / 2);   // escalonado
                        Color c = bg;
                        if (d <= 1) c = cream;
                        else if (step <= 1) c = ochre;
                        else if (step == 2) c = red;
                        else if (d == 7) c = dark;
                        if (y == 0 || y == h - 1) c = ochre;                    // filetes
                        _textile.SetPixel(x, y, c);
                    }
                _textile.Apply();
                return _textile;
            }
        }

        /// <summary>Franja de tejido repetida (escala = tamaño del píxel).</summary>
        public static void TextileBand(Rect r, float scale = 2f)
        {
            Texture2D t = Textile;
            GUI.DrawTextureWithTexCoords(r, t, new Rect(0, 0, r.width / (t.width * scale), r.height / (t.height * scale)));
        }

        /// <summary>Oscurece la pantalla de abajo hacia arriba (para escenas de diálogo).</summary>
        public static void Vignette(float strength)
        {
            if (_vignette == null)
            {
                _vignette = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) _vignette.SetPixel(0, y, new Color(0, 0, 0, Mathf.Pow(1f - y / 63f, 1.6f)));
                _vignette.Apply();
            }
            Color old = GUI.color; GUI.color = new Color(1, 1, 1, strength);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _vignette);
            GUI.color = new Color(0, 0, 0, strength * 0.25f);
            BuildTextures(); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _pixel);
            GUI.color = old;
        }

        public enum OptionIconKind { Hablar, Regalo, Trueque, Ayni, Adios, Volver }
        private static readonly Dictionary<OptionIconKind, Texture2D> _optIcons = new Dictionary<OptionIconKind, Texture2D>();

        public static Texture2D OptionIcon(OptionIconKind k)
        {
            if (_optIcons.TryGetValue(k, out Texture2D t)) return t;
            string[] art;
            switch (k)
            {
                case OptionIconKind.Hablar: art = new[] { "..kkkkkk..", ".kccccccк.", "kccccccccк", "kckckckcck", "kccccccccк", ".kccccccк.", "..kkcckk..", "....kck...", ".....kk...", ".........." }; break;
                case OptionIconKind.Regalo: art = new[] { "..kk..kk..", ".kyyk kyyk", "kkkkkkkkkk", "krrrryrrrk", "kkkkkkkkkk", ".krrryrrk.", ".krrryrrk.", ".krrryrrk.", ".kkkkkkkk.", ".........." }; break;
                case OptionIconKind.Trueque: art = new[] { "....k.....", "...kyk....", "..kyyyyyk.", "...kyk....", "....k.....", ".....k....", "....kck...", ".kcccck...", "....kck...", ".....k...." }; break;
                case OptionIconKind.Ayni: art = new[] { "...kkkk...", "...kyyk...", ".kkkyykkk.", ".kyyyyyyk.", "kkyyrryykk", "kkyyrryykk", ".kyyyyyyk.", ".kkkyykkk.", "...kyyk...", "...kkkk..." }; break;
                case OptionIconKind.Adios: art = new[] { ".kkkkkk...", ".kbbbbk...", ".kbbbbk...", ".kbbbykk..", ".kbbbbkck.", ".kbbbbk.ck", ".kbbbbkck.", ".kbbbbkk..", ".kkkkkk...", ".........." }; break;
                default: art = new[] { "..........", "....k.....", "...kck....", "..kcck....", ".kcccckkk.", "..kccccck.", "...kck..k.", "....k.....", "..........", ".........." }; break;
            }
            t = new Texture2D(10, 10, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 10; y++)
                for (int x = 0; x < 10; x++)
                {
                    char ch = x < art[y].Length ? art[y][x] : '.';
                    Color col = ch == 'k' || ch == 'к' ? new Color(0.08f, 0.05f, 0.03f) : ch == 'c' ? Cream : ch == 'y' ? Gold
                              : ch == 'r' ? new Color(0.70f, 0.18f, 0.12f) : ch == 'b' ? new Color(0.45f, 0.30f, 0.18f) : Color.clear;
                    t.SetPixel(x, 9 - y, col);
                }
            t.Apply();
            _optIcons[k] = t;
            return t;
        }

        // ================================================================ Barra rápida y poderes

        /// <summary>Casilla de la barra rápida: borde dorado grueso si está seleccionada.</summary>
        public static void HotbarSlot(Rect r, Texture icon, int amount, string key, bool selected, GUIStyle small)
        {
            BuildTextures();
            Color old = GUI.color;
            GUI.color = selected ? Gold : new Color(0.05f, 0.04f, 0.03f, 0.9f);
            float b = selected ? 3f : 2f;
            GUI.DrawTexture(new Rect(r.x - b, r.y - b, r.width + 2 * b, r.height + 2 * b), _pixel);
            GUI.color = selected ? new Color(0.22f, 0.15f, 0.09f, 0.95f) : new Color(0.10f, 0.07f, 0.05f, 0.85f);
            GUI.DrawTexture(r, _pixel);
            GUI.color = old;
            if (icon != null) GUI.DrawTexture(new Rect(r.x + 6, r.y + 6, r.width - 12, r.height - 12), icon, ScaleMode.ScaleToFit);
            Shadowed(new Rect(r.x + 3, r.y + 1, 20, 16), key, small);
            if (amount > 1)
            {
                var st = new GUIStyle(small) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
                Shadowed(new Rect(r.x, r.y, r.width - 3, r.height - 1), amount.ToString(), st);
            }
        }

        /// <summary>
        /// Casilla de un poder (columna de la izquierda, estilo Hades): ícono de la escuela, tecla,
        /// sombra que baja mientras recarga (con los segundos) y brillo cuando está listo.
        /// </summary>
        public static void PowerTile(Rect r, Texture icon, Color schoolColor, string key, float cooldownFraction,
                                     string centerText, bool glow, bool dim, GUIStyle small, GUIStyle big)
        {
            BuildTextures();
            Color old = GUI.color;
            float pulse = glow ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            // marco: rombo de fondo (gira el dibujo 45°) + cuadro
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, r.center);
            GUI.color = Color.Lerp(new Color(0.05f, 0.04f, 0.03f, 0.95f), schoolColor, glow ? 0.5f + 0.4f * pulse : 0f);
            float d = r.width * 0.78f;
            GUI.DrawTexture(new Rect(r.center.x - d / 2 - 3, r.center.y - d / 2 - 3, d + 6, d + 6), _pixel);
            GUI.color = Gold;
            GUI.DrawTexture(new Rect(r.center.x - d / 2 - 1, r.center.y - d / 2 - 1, d + 2, d + 2), _pixel);
            GUI.color = new Color(schoolColor.r * 0.35f, schoolColor.g * 0.35f, schoolColor.b * 0.35f, 0.95f);
            GUI.DrawTexture(new Rect(r.center.x - d / 2, r.center.y - d / 2, d, d), _pixel);
            GUI.matrix = m;

            GUI.color = dim ? new Color(0.55f, 0.55f, 0.55f, 1f) : Color.white;
            if (icon != null) GUI.DrawTexture(new Rect(r.x + r.width * 0.22f, r.y + r.height * 0.22f, r.width * 0.56f, r.height * 0.56f), icon, ScaleMode.ScaleToFit);

            // recarga: sombra desde arriba que va bajando
            if (cooldownFraction > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                float h = r.height * 0.56f * Mathf.Clamp01(cooldownFraction);
                GUI.DrawTexture(new Rect(r.x + r.width * 0.22f, r.y + r.height * 0.22f, r.width * 0.56f, h), _pixel);
            }
            GUI.color = old;
            if (!string.IsNullOrEmpty(centerText)) Shadowed(r, centerText, big);

            // tecla en un rombito abajo
            Rect k = new Rect(r.center.x - 11, r.yMax - 16, 22, 20);
            GUI.color = new Color(0.05f, 0.04f, 0.03f, 0.95f); GUI.DrawTexture(k, _pixel);
            GUI.color = Gold; GUI.DrawTexture(new Rect(k.x, k.y, k.width, 1), _pixel); GUI.DrawTexture(new Rect(k.x, k.yMax - 1, k.width, 1), _pixel);
            GUI.color = old;
            var st = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            Shadowed(k, key, st);
        }

        // ================================================================ Íconos de objetos (pixel art)

        public static Texture2D Icon(ushort id)
        {
            if (_icons.TryGetValue(id, out Texture2D t)) return t;
            t = DrawIcon(id);
            _icons[id] = t;
            return t;
        }

        private static Texture2D DrawIcon(ushort id)
        {
            var p = new Px();
            Color brown = new Color(0.45f, 0.29f, 0.15f), brownL = new Color(0.62f, 0.44f, 0.25f);
            Color gray = new Color(0.55f, 0.55f, 0.56f), grayL = new Color(0.75f, 0.75f, 0.76f);
            Color steam = new Color(1f, 1f, 1f, 0.8f);
            switch (id)
            {
                case ItemDatabase.Madera:
                    p.Rect(2, 5, 12, 6, brown); p.Rect(2, 9, 12, 2, new Color(0.35f, 0.22f, 0.12f));
                    p.Ellipse(12.5f, 8f, 2.5f, 3.2f, brownL); p.Ellipse(12.5f, 8f, 1.2f, 1.6f, brown);
                    break;
                case ItemDatabase.Piedra:
                    p.Ellipse(8f, 8.5f, 6f, 4.8f, gray); p.Ellipse(6.5f, 6.5f, 2.5f, 1.6f, grayL);
                    break;
                case ItemDatabase.Fibra:
                    for (int i = 0; i < 6; i++) p.Rect(4 + i * 1.5f, 2 + (i % 2), 1, 12, new Color(0.78f, 0.68f, 0.40f));
                    p.Rect(3, 7, 10, 2, new Color(0.55f, 0.20f, 0.12f));
                    break;
                case ItemDatabase.Papa:
                    Potato(p, new Color(0.70f, 0.55f, 0.32f)); break;
                case ItemDatabase.PapaAsada:
                    Potato(p, new Color(0.50f, 0.33f, 0.16f)); Steam(p, steam); break;
                case ItemDatabase.Camote:
                    p.Ellipse(8f, 9f, 6.5f, 3.2f, new Color(0.62f, 0.25f, 0.32f)); p.Ellipse(6f, 8f, 2.2f, 1f, new Color(0.80f, 0.42f, 0.48f)); break;
                case ItemDatabase.CamoteAsado:
                    p.Ellipse(8f, 9f, 6.5f, 3.2f, new Color(0.42f, 0.17f, 0.15f)); Steam(p, steam); break;
                case ItemDatabase.CarneCruda:
                    Meat(p, new Color(0.78f, 0.18f, 0.18f), new Color(0.95f, 0.85f, 0.80f)); break;
                case ItemDatabase.CarneAsada:
                    Meat(p, new Color(0.48f, 0.25f, 0.12f), new Color(0.70f, 0.52f, 0.30f)); Steam(p, steam); break;
                case ItemDatabase.Mullu:   // concha spondylus
                    p.Ellipse(8f, 8.5f, 6f, 5.5f, new Color(0.88f, 0.35f, 0.20f));
                    for (int i = 0; i < 5; i++) p.Rect(3.5f + i * 2f, 4 + (i % 2), 1, 8, new Color(0.98f, 0.55f, 0.35f));
                    p.Rect(6, 13, 4, 2, new Color(0.75f, 0.28f, 0.15f));
                    break;
                case ItemDatabase.HachaCobre:
                    p.Line(3, 14, 11, 4, brown, 2);
                    p.Ellipse(11.5f, 5f, 3.2f, 3f, new Color(0.80f, 0.45f, 0.22f)); p.Ellipse(12.5f, 4.5f, 1.4f, 1.2f, new Color(0.95f, 0.65f, 0.40f));
                    break;
                case ItemDatabase.Pescado:
                    Fish(p, new Color(0.55f, 0.68f, 0.80f), grayL); break;
                case ItemDatabase.PescadoAsado:
                    Fish(p, new Color(0.62f, 0.42f, 0.22f), new Color(0.80f, 0.62f, 0.36f)); Steam(p, steam); break;
                case ItemDatabase.Espada:
                    p.Line(4, 12, 13, 3, grayL, 2); p.Line(5, 12, 13, 4, Color.white, 1);
                    p.Line(2, 10, 6, 14, new Color(0.45f, 0.35f, 0.2f), 2);          // guarda
                    p.Line(1, 15, 3, 13, new Color(0.40f, 0.26f, 0.14f), 2);         // mango
                    p.Rect(0, 15, 1, 1, Gold);
                    break;
                case ItemDatabase.Crucifijo:
                    p.Rect(7, 2, 2, 12, Gold); p.Rect(4, 5, 8, 2, Gold); p.Rect(7, 2, 1, 12, new Color(1f, 0.85f, 0.45f));
                    break;
                case ItemDatabase.AmuletoIllapa:   // rayo
                    p.Line(10, 1, 5, 8, new Color(0.55f, 0.78f, 1f), 2); p.Line(5, 8, 11, 8, new Color(0.55f, 0.78f, 1f), 2);
                    p.Line(11, 8, 6, 15, new Color(0.55f, 0.78f, 1f), 2); p.Line(10, 1, 5, 8, Color.white, 1);
                    break;
                case ItemDatabase.AmuletoQuilla:   // media luna
                    p.Ellipse(8f, 8f, 6f, 6f, new Color(0.85f, 0.87f, 0.98f)); p.Ellipse(10.5f, 6.5f, 5f, 5f, Color.clear, erase: true);
                    break;
                case ItemDatabase.AmuletoInti:     // sol
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        p.Line(8 + Mathf.Cos(a) * 4, 8 + Mathf.Sin(a) * 4, 8 + Mathf.Cos(a) * 7, 8 + Mathf.Sin(a) * 7, new Color(1f, 0.70f, 0.15f), 1);
                    }
                    p.Ellipse(8f, 8f, 4f, 4f, new Color(1f, 0.82f, 0.25f)); p.Rect(6, 7, 1, 1, brown); p.Rect(9, 7, 1, 1, brown); p.Rect(7, 10, 2, 1, brown);
                    break;
                default:
                    ItemDef def = ItemDatabase.Get(id);
                    p.Rect(3, 3, 10, 10, def != null ? def.Color : Color.white);
                    break;
            }
            return p.Finish();
        }

        private static void Potato(Px p, Color c)
        {
            p.Ellipse(8f, 9f, 5.5f, 4.2f, c);
            p.Rect(5, 8, 1, 1, new Color(0.3f, 0.2f, 0.1f)); p.Rect(9, 7, 1, 1, new Color(0.3f, 0.2f, 0.1f)); p.Rect(11, 10, 1, 1, new Color(0.3f, 0.2f, 0.1f));
        }

        private static void Meat(Px p, Color c, Color fat)
        {
            p.Ellipse(7f, 9f, 5.5f, 4.5f, c); p.Line(4, 8, 10, 11, fat, 1);
            p.Rect(11, 4, 4, 2, new Color(0.92f, 0.88f, 0.78f)); p.Ellipse(14.5f, 4f, 1.2f, 1.2f, new Color(0.92f, 0.88f, 0.78f));
        }

        private static void Fish(Px p, Color c, Color belly)
        {
            p.Ellipse(7f, 8f, 5f, 3f, c); p.Ellipse(7f, 9f, 4f, 1.2f, belly);
            p.Line(12, 8, 15, 5, c, 2); p.Line(12, 8, 15, 11, c, 2);
            p.Rect(4, 7, 1, 1, Color.black);
        }

        private static void Steam(Px p, Color c)
        {
            p.Rect(5, 1, 1, 3, c); p.Rect(8, 0, 1, 3, c); p.Rect(11, 1, 1, 3, c);
        }

        /// <summary>Lienzo de 16×16 con contorno oscuro automático (look de ícono retro).</summary>
        private class Px
        {
            private const int N = 16;
            private readonly Color[] _c = new Color[N * N];

            public void Set(int x, int y, Color c)
            {
                if (x < 0 || y < 0 || x >= N || y >= N) return;
                _c[(N - 1 - y) * N + x] = c;   // y hacia abajo, como se dibuja a mano
            }

            public void Rect(float x, float y, float w, float h, Color c)
            {
                for (int i = Mathf.FloorToInt(x); i < Mathf.CeilToInt(x + w); i++)
                    for (int j = Mathf.FloorToInt(y); j < Mathf.CeilToInt(y + h); j++) Set(i, j, c);
            }

            public void Ellipse(float cx, float cy, float rx, float ry, Color c, bool erase = false)
            {
                for (int x = 0; x < N; x++)
                    for (int y = 0; y < N; y++)
                    {
                        float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                        if (dx * dx + dy * dy <= 1f) Set(x, y, erase ? Color.clear : c);
                    }
            }

            public void Line(float x0, float y0, float x1, float y1, Color c, int thick)
            {
                int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2f) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)), y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                    for (int a = 0; a < thick; a++) for (int b = 0; b < thick; b++) Set(x + a, y + b, c);
                }
            }

            public Texture2D Finish()
            {
                // Contorno: píxel vacío junto a uno pintado → casi negro
                var outC = new Color[N * N];
                System.Array.Copy(_c, outC, _c.Length);
                for (int x = 0; x < N; x++)
                    for (int y = 0; y < N; y++)
                    {
                        if (_c[y * N + x].a > 0.1f) continue;
                        bool edge = false;
                        for (int dx = -1; dx <= 1 && !edge; dx++)
                            for (int dy = -1; dy <= 1 && !edge; dy++)
                            {
                                if (Mathf.Abs(dx) + Mathf.Abs(dy) != 1) continue;
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || ny < 0 || nx >= N || ny >= N) continue;
                                if (_c[ny * N + nx].a > 0.5f) edge = true;
                            }
                        if (edge) outC[y * N + x] = new Color(0.08f, 0.05f, 0.03f, 1f);
                    }
                var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                t.SetPixels(outC); t.Apply();
                return t;
            }
        }

        // ================================================================ Texturas de la interfaz

        private static void BuildTextures()
        {
            if (_pixel != null) return;
            _pixel = Solid(Color.white);
            _panel = PanelTex(32);
            _btn = ButtonTex(Terracotta);
            _btnHover = ButtonTex(new Color(0.64f, 0.34f, 0.19f));
            _btnActive = ButtonTex(new Color(0.38f, 0.17f, 0.10f));
            _slot = SlotTex(new Color(0.07f, 0.05f, 0.04f, 0.88f), new Color(0.45f, 0.33f, 0.18f));
            _slotHover = SlotTex(new Color(0.16f, 0.11f, 0.07f, 0.92f), Gold);
            _field = SlotTex(new Color(0.05f, 0.04f, 0.03f, 0.9f), new Color(0.35f, 0.26f, 0.15f));
            _thumb = ButtonTex(new Color(0.60f, 0.45f, 0.22f));
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        private static Texture2D NewTex(int n) => new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };

        /// <summary>Panel: fondo tierra, borde ocre doble y esquinas escalonadas (andenes / greca).</summary>
        private static Texture2D PanelTex(int n)
        {
            Texture2D t = NewTex(n);
            Color dark = new Color(0.04f, 0.03f, 0.02f, 0.95f);
            Color gold = Gold, goldD = new Color(0.58f, 0.42f, 0.17f, 1f);
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                    Color c = Earth;
                    // textura sutil tipo tejido
                    if (((x + y) & 3) == 0) c = new Color(c.r * 1.12f, c.g * 1.12f, c.b * 1.12f, c.a);
                    if (e == 0) c = dark;
                    else if (e == 1) c = gold;
                    else if (e == 2) c = goldD;
                    else if (e == 4) c = new Color(gold.r, gold.g, gold.b, 0.35f);
                    // escalones en las esquinas
                    int cx = Mathf.Min(x, n - 1 - x), cy = Mathf.Min(y, n - 1 - y);
                    if (cx < 8 && cy < 8 && e > 2 && (cx + cy) < 9 && (cx == 3 || cy == 3 || (cx == 5 && cy < 6) || (cy == 5 && cx < 6))) c = gold;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        private static Texture2D ButtonTex(Color c)
        {
            const int n = 12;
            Texture2D t = NewTex(n);
            Color dark = new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, 1f), light = Color.Lerp(c, Color.white, 0.25f);
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                    Color col = c;
                    if (e == 0) col = dark;
                    else if (e == 1 && y >= n / 2) col = light;     // brillo arriba
                    else if (e == 1) col = Color.Lerp(c, dark, 0.5f);
                    t.SetPixel(x, y, col);
                }
            t.Apply();
            return t;
        }

        private static Texture2D SlotTex(Color fill, Color border)
        {
            const int n = 8;
            Texture2D t = NewTex(n);
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                    t.SetPixel(x, y, e == 0 ? border : fill);
                }
            t.Apply();
            return t;
        }
    }
}
