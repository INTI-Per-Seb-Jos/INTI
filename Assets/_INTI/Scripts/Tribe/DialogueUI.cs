using System.Collections.Generic;
using INTI.Items;
using INTI.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Tribe
{
    /// <summary>
    /// Sprints 13-14: diálogo con un aldeano, estilo novela visual:
    /// retrato 3D del aldeano a la izquierda, etiqueta con su nombre y actitud, texto que aparece
    /// letra por letra (clic/E/Espacio para completarlo) y las respuestas en recuadros a la derecha.
    ///  - Lo que dicen se entiende según tu nivel de idioma con esa tribu.
    ///  - Recuerdan lo que hiciste (los últimos hechos).
    ///  - Opciones: conversar, regalar, comerciar, ayni (con el curaca) y despedirse.
    /// Se cierra con "Adiós", Esc o alejándote.
    /// </summary>
    public class DialogueUI : MonoBehaviour
    {
        private enum Panel { Main, Gift, Trade, Ayni }

        private static DialogueUI _instance;
        public static bool IsOpen => _instance != null && _instance._villager != null;

        private Village _village;
        private Villager _villager;
        private Panel _panel;
        private string _line = "";
        private Vector2 _scroll;
        private GUIStyle _title, _text, _small, _choice, _choiceText, _choiceKey, _name;
        private float _openTime;

        // Retratos ilustrados (Resources/Retratos/<modelo>.png). Si no hay, se usa el modelo 3D.
        private static readonly System.Collections.Generic.Dictionary<string, Texture2D> _art =
            new System.Collections.Generic.Dictionary<string, Texture2D>();
        private static Texture2D _glow;

        private static Texture2D Art(string model)
        {
            if (!_art.TryGetValue(model, out Texture2D t))
            {
                t = Resources.Load<Texture2D>("Retratos/" + model);
                if (t != null) { t.filterMode = FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Clamp; }
                _art[model] = t;
            }
            return t;
        }

        /// <summary>Halo suave detrás del retrato (degradado radial).</summary>
        private static Texture2D Glow()
        {
            if (_glow != null) return _glow;
            const int n = 128;
            _glow = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - n * 0.5f) / (n * 0.5f), dy = (y - n * 0.5f) / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    _glow.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            _glow.Apply();
            return _glow;
        }

        public static void Open(Village village, Villager villager)
        {
            if (_instance == null)
            {
                var go = new GameObject("DialogueUI");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<DialogueUI>();
            }
            _instance._village = village;
            _instance._villager = villager;
            _instance._panel = Panel.Main;
            _instance._line = _instance.Greeting();
            _instance._openTime = Time.unscaledTime;
            GameUI.MenuOpen = true;
        }

        public static void Close()
        {
            if (_instance == null) return;
            _instance._villager = null;
            PortraitStage.Hide();
            GameUI.MenuOpen = false;
        }

        private TribeRecord Rec => _village != null ? _village.LocalRecord : null;
        private Attitude Att => Rec != null ? Rec.Attitude : Attitude.Desconfiado;
        private int Lang => Rec != null ? Rec.LanguageLevel : 0;

        private void Update()
        {
            if (_villager == null) return;

            Transform me = Village.LocalPlayer();
            bool tooFar = me == null || _villager.IsDead || Vector3.Distance(me.position, _villager.transform.position) > 6f;
            bool esc = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            if (tooFar || esc) Close();
        }

        // ================================================================== Textos

        private string Greeting()
        {
            string g = _village.Data.Greeting(Att);

            // Lo que recuerdan de ti (prioriza lo grave)
            if (Rec != null && Rec.memory.Count > 0)
            {
                Deed grave = Rec.memory.FindLast(d => d.kind == DeedKind.Asesinato || d.kind == DeedKind.Robo || d.kind == DeedKind.Ataque);
                Deed last = Rec.memory[Rec.memory.Count - 1];
                if (grave != null) g += $" Nadie olvida que {grave.text}.";
                else if (last.kind != DeedKind.Conversacion) g += $" Recordamos que {last.text}.";
            }
            return g;
        }

        private string Chatter() => _village.Data.RandomChat(_villager.Role);

        private bool CanTrade => _villager.Role == VillagerRole.Curaca || _villager.Role == VillagerRole.Pescador || _villager.Role == VillagerRole.Artesano;

        // ================================================================== Dibujo

        // ---------- Texto que aparece letra por letra
        private string _shownFor = "";
        private float _typeStart;
        private const float CharsPerSecond = 45f;

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (_villager == null || _village == null) return;
            EnsureStyles();
            GUI.depth = -10;

            float W = Screen.width, H = Screen.height;
            INTI.UI.IntiUI.Vignette(0.85f);                                   // escena: el resto se oscurece

            string model = Villager.ModelName(_villager.Role);
            Texture2D art = Art(model);
            Rect box;
            float textX;          // dónde empieza el texto dentro de la caja
            Rect tag;             // etiqueta con el nombre
            Color old = GUI.color;

            if (art != null)
            {
                // ---- Ilustración grande a la izquierda (entra deslizándose, respira)
                float ph = Mathf.Min(H * 0.8f, 900f);
                float pw = ph * art.width / art.height;
                float t = Mathf.Clamp01((Time.unscaledTime - _openTime) / 0.3f);
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                float breathe = 1f + 0.006f * Mathf.Sin(Time.unscaledTime * 1.6f);
                float px = -pw * 0.06f - (1f - ease) * pw * 0.35f;
                Rect pr = new Rect(px, H - ph * breathe + ph * 0.04f, pw, ph * breathe);
                Color glowC = Attitudes.Color(Att);
                GUI.color = new Color(glowC.r, glowC.g, glowC.b, 0.35f * ease);
                GUI.DrawTexture(new Rect(pr.x - pw * 0.15f, pr.y - ph * 0.05f, pw * 1.3f, ph * 0.95f), Glow());
                GUI.color = new Color(1f, 1f, 1f, ease);
                GUI.DrawTexture(pr, art, ScaleMode.StretchToFill, true);
                GUI.color = old;

                float bx = Mathf.Max(24f, pw * 0.62f);
                box = new Rect(bx, H - 196f, W - bx - 24f, 172f);
                textX = box.x + 30f;
                tag = new Rect(box.x + 18f, box.y - 48f, Mathf.Min(360f, box.width - 40f), 64f);
            }
            else
            {
                // ---- Sin ilustración: retrato 3D con marco de tejido
                box = new Rect(24f, H - 196f, W - 48f, 172f);
                Rect portrait = new Rect(44f, box.y - 262f, 240f, 250f);
                Rect frame = new Rect(portrait.x - 14f, portrait.y - 14f, portrait.width + 28f, portrait.height + 28f);
                GUI.Box(frame, "");
                INTI.UI.IntiUI.TextileBand(new Rect(frame.x + 4f, frame.y + 4f, frame.width - 8f, 10f));
                INTI.UI.IntiUI.TextileBand(new Rect(frame.x + 4f, frame.yMax - 14f, frame.width - 8f, 10f));
                RenderTexture rt = PortraitStage.Show(model);
                if (rt != null) GUI.DrawTexture(portrait, rt, ScaleMode.ScaleAndCrop);
                textX = box.x + 300f;
                tag = new Rect(box.x + 14f, box.y + 26f, 270f, 64f);
            }

            // ---- Caja de texto: franja de tejido arriba
            GUI.Box(box, "");
            INTI.UI.IntiUI.TextileBand(new Rect(box.x + 6f, box.y + 6f, box.width - 12f, 12f));
            string full = "“" + Language.Garble(_line, Lang) + "”";
            if (full != _shownFor) { _shownFor = full; _typeStart = Time.unscaledTime; }
            int n = Mathf.Min(full.Length, Mathf.FloorToInt((Time.unscaledTime - _typeStart) * CharsPerSecond));
            float topPad = art != null ? 30f : 34f;
            Rect textRect = new Rect(textX, box.y + topPad, box.xMax - textX - 30f, box.height - topPad - 32f);
            INTI.UI.IntiUI.Shadowed(textRect, full.Substring(0, n), _text);
            if (n < full.Length)
            {
                bool skip = Event.current.type == EventType.MouseDown && box.Contains(Event.current.mousePosition);
                Keyboard kb0 = Keyboard.current;
                if (kb0 != null && (kb0.spaceKey.wasPressedThisFrame || kb0.eKey.wasPressedThisFrame)) skip = true;
                if (skip) _typeStart = -999f;
            }
            else if (Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f)
            {
                INTI.UI.IntiUI.Shadowed(new Rect(box.xMax - 40f, box.yMax - 36f, 30f, 24f), "»", _title);
            }
            string hint = _panel == Panel.Main && Lang < 2 ? "Conversa y comercia con ellos para entenderlos mejor." : PanelHint();
            GUI.Label(new Rect(textX, box.yMax - 30f, box.xMax - textX - 80f, 22f), hint, _small);

            // ---- Etiqueta con el nombre
            if (art != null)
            {
                // Estandarte que sobresale de la caja (como un letrero tejido)
                GUI.Box(tag, "");
                INTI.UI.IntiUI.TextileBand(new Rect(tag.x + 4f, tag.yMax - 12f, tag.width - 8f, 8f));
            }
            else
            {
                GUI.color = new Color(0f, 0f, 0f, 0.35f); GUI.DrawTexture(tag, Texture2D.whiteTexture); GUI.color = old;
            }
            GUI.DrawTexture(new Rect(tag.x + 8f, tag.y + 8f, 34f, 34f), INTI.UI.IntiUI.AttitudeIcon(Attitudes.Color(Att)));
            INTI.UI.IntiUI.Shadowed(new Rect(tag.x + 50f, tag.y + 4f, tag.width - 56f, 26f), _villager.DisplayName, _name);
            GUI.Label(new Rect(tag.x + 50f, tag.y + 28f, tag.width - 56f, 18f), Villager.RoleName(_villager.Role) + " · " + _village.DisplayName, _small);
            if (art != null)
            {
                // actitud e idioma: arriba a la derecha de la caja
                _small.normal.textColor = Attitudes.Color(Att);
                GUI.Label(new Rect(box.xMax - 330f, box.y + 20f, 310f, 18f), $"{Attitudes.Name(Att)} · Idioma: {Language.LevelName(Lang)}",
                          new GUIStyle(_small) { alignment = TextAnchor.UpperRight });
                _small.normal.textColor = new Color(0.85f, 0.8f, 0.7f);
            }
            else
            {
                _small.normal.textColor = Attitudes.Color(Att);
                GUI.Label(new Rect(tag.x + 8f, tag.y + 46f, tag.width - 16f, 18f), $"{Attitudes.Name(Att)} · Idioma: {Language.LevelName(Lang)}", _small);
                _small.normal.textColor = new Color(0.85f, 0.8f, 0.7f);
                // separador vertical entre nombre y texto
                GUI.color = new Color(0.86f, 0.66f, 0.28f, 0.6f);
                GUI.DrawTexture(new Rect(box.x + 290f, box.y + 30f, 2f, box.height - 50f), Texture2D.whiteTexture);
                GUI.color = old;
            }

            // ---- Opciones a la derecha
            float ow = Mathf.Min(440f, W * 0.36f);
            Rect options = new Rect(W - 24f - ow, 120f, ow, box.y - 130f);
            _choiceIndex = 0;
            switch (_panel)
            {
                case Panel.Main: DrawMain(options); break;
                case Panel.Gift: DrawGift(OptionsPanel(options)); break;
                case Panel.Trade: DrawTrade(OptionsPanel(options)); break;
                case Panel.Ayni: DrawAyni(OptionsPanel(options)); break;
            }
        }

        private string PanelHint()
        {
            switch (_panel)
            {
                case Panel.Gift: return "Lo valioso gana más confianza.";
                case Panel.Trade: return "Trueque: dar algo para recibir algo.";
                case Panel.Ayni: return "Reciprocidad: hoy te ayudo, mañana me ayudas.";
                default: return "Esc o alejarte: terminar la conversación.";
            }
        }

        /// <summary>Para las listas largas (regalo, trueque, ayni): un panel a la derecha.</summary>
        private static Rect OptionsPanel(Rect area)
        {
            float h = Mathf.Min(area.height, 420f);
            Rect panel = new Rect(area.x, area.yMax - h, area.width, h);
            GUI.Box(panel, "");
            return new Rect(panel.x + 14f, panel.y + 14f, panel.width - 28f, panel.height - 28f);
        }

        private int _choiceIndex;

        /// <summary>Una respuesta: recuadro con ícono, número (tecla) y se desliza al pasar el mouse.</summary>
        private bool Choice(ref float y, Rect area, string text, INTI.UI.IntiUI.OptionIconKind icon)
        {
            const float h = 46f;
            _choiceIndex++;
            Rect r = new Rect(area.x, y - h, area.width, h);
            y -= h + 10f;
            bool hover = r.Contains(Event.current.mousePosition);
            if (hover) r.x -= 10f;                                           // se adelanta un poco
            bool pressed = GUI.Button(r, "", _choice);
            GUI.DrawTexture(new Rect(r.x + 12f, r.y + 8f, 30f, 30f), INTI.UI.IntiUI.OptionIcon(icon));
            INTI.UI.IntiUI.Shadowed(new Rect(r.x + 54f, r.y, r.width - 100f, h), text, _choiceText);
            INTI.UI.IntiUI.Shadowed(new Rect(r.xMax - 40f, r.y, 30f, h), _choiceIndex.ToString(), _choiceKey);
            if (hover) INTI.UI.IntiUI.Shadowed(new Rect(r.x - 26f, r.y, 24f, h), "»", _choiceKey);
            // teclas 1-5 para elegir sin mouse (cuando el texto ya terminó)
            Keyboard kb = Keyboard.current;
            if (kb != null && Event.current.type == EventType.Repaint)
            {
                Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5 };
                if (_choiceIndex <= keys.Length && kb[keys[_choiceIndex - 1]].wasPressedThisFrame) pressed = true;
            }
            return pressed;
        }

        private void DrawMain(Rect area)
        {
            // Se apilan de abajo hacia arriba (la última queda pegada a la caja de texto)
            // Se arman de arriba hacia abajo: Conversar es la 1
            var opts = new List<(string text, INTI.UI.IntiUI.OptionIconKind icon, System.Action act)>();
            if (Att == Attitude.Hostil)
            {
                opts.Add(("Ofrecer un regalo de paz", INTI.UI.IntiUI.OptionIconKind.Regalo, () => _panel = Panel.Gift));
            }
            else
            {
                opts.Add(("Conversar", INTI.UI.IntiUI.OptionIconKind.Hablar, () => { _line = Chatter(); _village.RequestTalk(); }));
                opts.Add(("Regalar algo", INTI.UI.IntiUI.OptionIconKind.Regalo, () => _panel = Panel.Gift));
                if (CanTrade) opts.Add(("Comerciar (trueque)", INTI.UI.IntiUI.OptionIconKind.Trueque, () => _panel = Panel.Trade));
                if (_villager.Role == VillagerRole.Curaca) opts.Add(("Ayni (favores)", INTI.UI.IntiUI.OptionIconKind.Ayni, () => _panel = Panel.Ayni));
            }
            opts.Add(("Adiós", INTI.UI.IntiUI.OptionIconKind.Adios, Close));

            float y = area.yMax - (opts.Count - 1) * 56f;   // la primera arriba
            System.Action chosen = null;
            for (int i = 0; i < opts.Count; i++)
            {
                float yy = y + i * 56f + 46f;
                if (Choice(ref yy, area, opts[i].text, opts[i].icon)) chosen = opts[i].act;
            }
            chosen?.Invoke();
        }

        private void DrawGift(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 20), "¿Qué les regalas? Lo valioso gana más confianza.", _small);
            PlayerInventory inv = LocalInventory();
            if (inv == null) return;

            var items = new List<int>();
            for (int i = 0; i < inv.Count; i++) if (!inv.GetSlot(i).IsEmpty) items.Add(i);

            Rect view = new Rect(r.x, r.y + 24, r.width, r.height - 64);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, r.width - 20, Mathf.Max(view.height, items.Count * 32)));
            for (int k = 0; k < items.Count; k++)
            {
                ItemSlot s = inv.GetSlot(items[k]);
                ItemDef d = ItemDatabase.Get(s.Id);
                string label = $"{(d != null ? d.Name : "?")} (tienes {s.Amount}) · valor {(d != null ? d.Value : 0)}";
                if (GUI.Button(new Rect(0, k * 32, r.width - 24, 28), label))
                {
                    _village.RequestGift(items[k]);
                    _line = Att == Attitude.Hostil ? "(acepta el regalo en silencio)" : "Gracias. No lo olvidaremos.";
                    _panel = Panel.Main;
                }
            }
            if (items.Count == 0) GUI.Label(new Rect(0, 0, 300, 20), "No tienes nada que regalar.", _small);
            GUI.EndScrollView();

            if (GUI.Button(new Rect(r.x, r.yMax - 32, r.width, 28), "Volver")) _panel = Panel.Main;
        }

        private void DrawTrade(Rect r)
        {
            Attitude a = Att;
            string mood = a == Attitude.Temeroso ? "Por miedo, te dan buen precio."
                        : a == Attitude.Desconfiado ? "Desconfían: te cobran más."
                        : a >= Attitude.Amistoso ? "Te hacen precio de amigo." : "Precio justo.";
            GUI.Label(new Rect(r.x, r.y, r.width, 20), mood, _small);

            PlayerInventory inv = LocalInventory();
            Rect view = new Rect(r.x, r.y + 24, r.width, r.height - 64);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, r.width - 20, _village.Offers.Length * 32));
            for (int i = 0; i < _village.Offers.Length; i++)
            {
                TradeOffer o = _village.Offers[i];
                int price = Village.PriceFor(o, a);
                bool allowed = price > 0 && a >= o.MinAttitude;
                bool affordable = allowed && inv != null && inv.Has(o.PayItem, price);

                string label = allowed
                    ? $"Dar {price} {ItemDatabase.NameOf(o.PayItem)}  →  recibir {o.GetAmount} {ItemDatabase.NameOf(o.GetItem)}"
                    : $"{o.GetAmount} {ItemDatabase.NameOf(o.GetItem)}  (necesitan más confianza)";

                GUI.enabled = affordable;
                if (GUI.Button(new Rect(0, i * 32, r.width - 24, 28), label))
                {
                    _village.RequestTrade(i);
                }
                GUI.enabled = true;
            }
            GUI.EndScrollView();

            if (GUI.Button(new Rect(r.x, r.yMax - 32, r.width, 28), "Volver")) _panel = Panel.Main;
        }

        private void DrawAyni(Rect r)
        {
            TribeRecord rec = Rec;
            int balance = rec != null ? rec.ayniBalance : 0;
            string intro = "El ayni es reciprocidad: hoy te ayudo, mañana me ayudas.\n" +
                           $"Favores que la aldea te debe: {balance}";
            GUI.Label(new Rect(r.x, r.y, r.width, 40), Language.Garble(intro, Lang), _small);

            float y = r.y + 50, bh = 30f;
            string fav = _village.LocalFavorText;
            if (string.IsNullOrEmpty(fav))
            {
                if (GUI.Button(new Rect(r.x, y, r.width, bh), "¿Necesitan ayuda? (aceptar un favor)"))
                {
                    _village.RequestAyniAccept();
                    _line = "Gracias, forastero. Así se empieza.";
                }
            }
            else
            {
                GUI.Label(new Rect(r.x, y, r.width, 40), "Favor pendiente: " + fav, _text);
                y += 44;
                GUI.enabled = _village.LocalFavorReady;
                if (GUI.Button(new Rect(r.x, y, r.width, bh), "Entregar / cumplir el favor"))
                {
                    _village.RequestAyniDeliver();
                    _line = "¡El ayni se cumple! Ahora te debemos uno.";
                }
                GUI.enabled = true;
            }
            y += bh + 8;

            int maxW = Village.MaxWorkersFor(Att);
            GUI.enabled = maxW > 0 && balance > 0;
            if (GUI.Button(new Rect(r.x, y, r.width, bh),
                maxW > 0 ? "Pedir un trabajador para tu chacra (cuesta 1 favor)" : "Trabajadores: solo para amigos de la aldea"))
            {
                _village.RequestWorker();
                _line = "Te ayudaremos con tu chacra. Así es el ayni.";
            }
            GUI.enabled = true;
            y += bh + 8;

            if (GUI.Button(new Rect(r.x, y, r.width, bh), balance > 0 ? "Pedir que te devuelvan un favor" : "Pedir un favor (no te deben ninguno)"))
            {
                _village.RequestAyniAsk();
                _line = balance > 0 ? "Lo que se da, vuelve. Toma esto." : "El ayni es dar y recibir...";
                _panel = Panel.Main;
            }

            if (GUI.Button(new Rect(r.x, r.yMax - 32, r.width, 28), "Volver")) _panel = Panel.Main;
        }

        private static PlayerInventory LocalInventory()
        {
            Transform me = Village.LocalPlayer();
            return me != null ? me.GetComponent<PlayerInventory>() : null;
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(1f, 0.92f, 0.75f);
            _text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            _text.normal.textColor = Color.white;
            _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            _small.normal.textColor = new Color(0.85f, 0.8f, 0.7f);
            _text.fontSize = 18;
            _text.normal.textColor = INTI.UI.IntiUI.Cream;
            _choice = new GUIStyle(GUI.skin.button);
            _choiceText = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _choiceText.normal.textColor = INTI.UI.IntiUI.Cream;
            _choiceKey = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _choiceKey.normal.textColor = INTI.UI.IntiUI.Gold;
            _name = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            _name.normal.textColor = INTI.UI.IntiUI.Gold;
        }
    }

    /// <summary>
    /// Retrato en vivo: una copia del modelo del aldeano (respirando con su animación Idle)
    /// en un rincón lejano del mundo, filmada por una cámara que dibuja en una textura.
    /// </summary>
    public static class PortraitStage
    {
        private static GameObject _stage, _model;
        private static Camera _cam;
        private static RenderTexture _rt;
        private static string _current;
        private static readonly Vector3 StagePos = new Vector3(0f, -2000f, 0f);

        public static RenderTexture Show(string modelName)
        {
            if (string.IsNullOrEmpty(modelName) || Resources.Load<GameObject>("Models/Personajes/" + modelName) == null) return null;
            if (_stage == null)
            {
                _stage = new GameObject("RetratoDialogo");
                Object.DontDestroyOnLoad(_stage);
                _stage.transform.position = StagePos;
                _rt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = "Retrato" };
                var camGo = new GameObject("CamaraRetrato");
                camGo.transform.SetParent(_stage.transform, false);
                _cam = camGo.AddComponent<Camera>();
                _cam.targetTexture = _rt;
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = new Color(0.36f, 0.19f, 0.11f, 1f);
                _cam.fieldOfView = 30f;
                _cam.nearClipPlane = 0.05f;
                _cam.farClipPlane = 8f;
                camGo.transform.localPosition = new Vector3(0.12f, 1.62f, 1.35f);
                camGo.transform.LookAt(StagePos + new Vector3(0f, 1.55f, 0f));
                var lightGo = new GameObject("LuzRetrato");
                lightGo.transform.SetParent(_stage.transform, false);
                lightGo.transform.localPosition = new Vector3(-0.8f, 2.2f, 1.6f);
                var l = lightGo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 6f; l.intensity = 2.2f; l.color = new Color(1f, 0.9f, 0.75f);
            }
            if (_current != modelName)
            {
                if (_model != null) Object.Destroy(_model);
                _model = new GameObject("Actor");
                _model.transform.SetParent(_stage.transform, false);
                _model.AddComponent<CharacterAnimation>().Configure("Models/Personajes/" + modelName, Vector3.zero, 0f);
                _current = modelName;
            }
            _stage.SetActive(true);
            return _rt;
        }

        public static void Hide()
        {
            if (_stage != null) _stage.SetActive(false);
        }
    }
}
