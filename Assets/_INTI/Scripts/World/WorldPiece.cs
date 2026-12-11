using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Combat;
using INTI.Items;
using INTI.Player;
using UnityEngine;

namespace INTI.World
{
    /// <summary>
    /// Sprints 9-10: pieza del mundo colocada por los jugadores (o creada al morir).
    /// Un solo prefab sirve para todas: piso, pared, techo, fogón, cama y tumba.
    /// El aspecto es placeholder y se arma solo según el tipo.
    ///
    ///  Fogón (E): cocina la primera comida cruda que tengas (tarda unos segundos).
    ///  Cama  (E): rezas y descansas → reaparecerás aquí al morir y puedes cambiar tu set de magias.
    ///        (GDD 0.3: ya NO guarda la partida; eso se hace desde la pausa con Esc.)
    ///  Tumba (E): recuperas las cosas que tenía el jugador al morir.
    ///  Chacra (E, Sprint 15): siembras papa o camote; crece con el tiempo y se cosecha.
    ///        Si la aldea te presta un trabajador, él siembra y cosecha solo, y tú recoges.
    /// Las construcciones tienen resistencia y los caníbales pueden destruirlas (Sprint 16).
    /// </summary>
    public class WorldPiece : NetworkBehaviour, IInteractable, IDestructible
    {
        /// <summary>Piezas presentes (Sprint 21).</summary>
        public static readonly List<WorldPiece> All = new List<WorldPiece>();
        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        [SerializeField] private float cookSeconds = 4f;
        [SerializeField] private float maxDurability = 100f;
        [Tooltip("Segundos para que crezca la cosecha sin ayuda.")]
        [SerializeField] private float growSeconds = 240f;
        [SerializeField] private int harvestAmount = 3;
        [SerializeField] private int maxStoredHarvest = 30;

        // Chacra
        private readonly SyncVar<ushort> _crop = new SyncVar<ushort>(0);      // 0 = vacía
        private readonly SyncVar<float> _growth = new SyncVar<float>(0f);     // 0..1
        private readonly SyncVar<int> _stored = new SyncVar<int>(0);          // cosecha guardada (con trabajador)
        private readonly SyncVar<string> _worker = new SyncVar<string>("");   // nombre del aldeano que la trabaja
        private readonly SyncVar<float> _durability = new SyncVar<float>(100f);
        private GameObject _cropVisual;
        private float _gServer;   // crecimiento exacto en el servidor
        private Renderer _mainRenderer;
        private Color _mainColor;
        private bool _cropIsModel;
        // Modelo de Blender: se oscurecen todos sus materiales al dañarse
        private readonly List<Material> _tintMats = new List<Material>();
        private readonly List<Color> _tintBase = new List<Color>();

        private readonly SyncVar<byte> _type = new SyncVar<byte>(0);
        private readonly SyncVar<bool> _cooking = new SyncVar<bool>(false);
        private readonly SyncVar<string> _label = new SyncVar<string>("");

        // Solo en el servidor (tumba)
        private List<ItemSlot> _storedItems = new List<ItemSlot>();

        private bool _built;
        private GameObject _cookingFood;

        public PieceType Type => (PieceType)_type.Value;
        public string Label => _label.Value;
        public IReadOnlyList<ItemSlot> StoredItems => _storedItems;

        public ushort Crop => _crop.Value;
        public float Growth => _growth.Value;
        public int StoredHarvest => _stored.Value;
        public string WorkerName => _worker.Value;
        public bool HasWorker => !string.IsNullOrEmpty(_worker.Value);
        public bool IsDestroyed => _durability.Value <= 0f;
        public float Durability => _durability.Value;

        /// <summary>Servidor: restaurar el estado de la chacra al cargar la partida.</summary>
        public void ServerSetFarmState(ushort crop, float growth, int stored, string worker)
        {
            _crop.Value = crop;
            _growth.Value = Mathf.Clamp01(growth);
            _gServer = _growth.Value;
            _stored.Value = Mathf.Max(0, stored);
            _worker.Value = worker ?? "";
        }

        /// <summary>Servidor: la aldea asigna (o quita, con "") un trabajador.</summary>
        public void ServerSetWorker(string villagerName) => _worker.Value = villagerName ?? "";

        /// <summary>Servidor: configurar ANTES de Spawn.</summary>
        public void ServerSetup(PieceType type, List<ItemSlot> items = null, string label = "")
        {
            _type.Value = (byte)type;
            _label.Value = label ?? "";
            _storedItems = items != null ? new List<ItemSlot>(items) : new List<ItemSlot>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _durability.Value = maxDurability;
            Build();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Build();
        }

        private void Update()
        {
            if (_cookingFood != null && _cookingFood.activeSelf != _cooking.Value)
                _cookingFood.SetActive(_cooking.Value);

            if (Type == PieceType.Chacra)
            {
                if (base.IsServerInitialized) ServerGrow();
                UpdateCropVisual();
            }

            // Se oscurece al dañarse
            float k = Mathf.Lerp(0.35f, 1f, _durability.Value / Mathf.Max(1f, maxDurability));
            if (_mainRenderer != null)
                _mainRenderer.material.color = _mainColor * k;
            for (int i = 0; i < _tintMats.Count; i++)
            {
                Color want = _tintBase[i] * k; want.a = _tintBase[i].a;
                if (_tintMats[i].color != want) _tintMats[i].color = want;
            }
        }

        // ------------------------------------------------------------------ Chacra (servidor)

        private void ServerGrow()
        {
            if (_crop.Value == 0) return;

            if (_gServer < 1f)
            {
                float speed = HasWorker ? 1.5f : 1f; // el trabajador la cuida mejor
                _gServer = Mathf.Min(1f, _gServer + speed * Time.deltaTime / Mathf.Max(1f, growSeconds));
                if (_gServer >= 1f || _gServer - _growth.Value >= 0.02f) _growth.Value = _gServer;
                return;
            }

            // Lista: el trabajador cosecha y vuelve a sembrar solo
            if (HasWorker && _stored.Value < maxStoredHarvest)
            {
                _stored.Value = Mathf.Min(maxStoredHarvest, _stored.Value + harvestAmount);
                _growth.Value = 0f; _gServer = 0f;
            }
        }

        private static ushort FindSeed(PlayerInventory inv)
        {
            if (inv == null) return 0;
            if (inv.Has(ItemDatabase.Papa, 1)) return ItemDatabase.Papa;
            if (inv.Has(ItemDatabase.Camote, 1)) return ItemDatabase.Camote;
            return 0;
        }

        private string FarmPrompt(PlayerInteractor who)
        {
            if (_stored.Value > 0) return $"Recoger cosecha ({_stored.Value} {ItemDatabase.NameOf(_crop.Value)})";
            if (_crop.Value == 0)
            {
                ushort seed = FindSeed(who.Inventory);
                return seed != 0 ? $"Sembrar {ItemDatabase.NameOf(seed)}" : "";
            }
            if (_growth.Value >= 1f) return $"Cosechar {ItemDatabase.NameOf(_crop.Value)}";
            return "";
        }

        private void ServerFarm(PlayerInteractor who)
        {
            if (who.Inventory == null) return;

            if (_stored.Value > 0)
            {
                int rest = who.Inventory.ServerAdd(_crop.Value, _stored.Value);
                _stored.Value = rest;
                return;
            }
            if (_crop.Value == 0)
            {
                ushort seed = FindSeed(who.Inventory);
                if (seed == 0 || !who.Inventory.ServerRemove(seed, 1)) return;
                _crop.Value = seed;
                _growth.Value = 0f; _gServer = 0f;
                who.Inventory.ServerNotify($"Sembraste {ItemDatabase.NameOf(seed)}");
                return;
            }
            if (_growth.Value >= 1f)
            {
                who.Inventory.ServerAdd(_crop.Value, harvestAmount);
                _growth.Value = 0f; _gServer = 0f; // queda sembrada otra vez
            }
        }

        private void UpdateCropVisual()
        {
            if (_cropVisual == null) return;
            bool show = _crop.Value != 0;
            if (_cropVisual.activeSelf != show) _cropVisual.SetActive(show);
            if (!show) return;
            float g = Mathf.Max(0.1f, _growth.Value);
            if (_cropIsModel)
            {
                _cropVisual.transform.localScale = new Vector3(0.6f + 0.4f * g, g, 0.6f + 0.4f * g);
                _cropVisual.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                return;
            }
            _cropVisual.transform.localScale = new Vector3(2.6f, 0.6f * g, 2.6f);
            _cropVisual.transform.localPosition = new Vector3(0f, 0.25f + 0.3f * g, 0f);
        }

        // ------------------------------------------------------------------ Daño (Sprint 16)

        public void ServerDamage(float amount, Transform attacker)
        {
            if (!base.IsServerInitialized || IsDestroyed || Type == PieceType.Tumba) return;
            _durability.Value = Mathf.Max(0f, _durability.Value - amount);
            if (_durability.Value <= 0f)
            {
                if (Type == PieceType.Chacra && HasWorker) INTI.Tribe.Village.ServerFreeWorker(_worker.Value);
                base.Despawn();
            }
        }

        /// <summary>Servidor: repara del todo (al dormir cerca, por ejemplo).</summary>
        public void ServerRepair() => _durability.Value = maxDurability;

        // ------------------------------------------------------------------ Interacción

        public string GetPrompt(PlayerInteractor who)
        {
            switch (Type)
            {
                case PieceType.Fogon:
                    if (_cooking.Value) return "";
                    ushort raw = FindRawFood(who.Inventory);
                    return raw != 0 ? $"Cocinar {ItemDatabase.NameOf(raw)}" : "";
                case PieceType.Cama:
                    return "Rezar y descansar (reaparición · set de magias)";
                case PieceType.Tumba:
                    return string.IsNullOrEmpty(_label.Value) ? "Recuperar cosas" : $"Recuperar cosas de {_label.Value}";
                case PieceType.Chacra:
                    return FarmPrompt(who);
                default:
                    return "";
            }
        }

        public void ServerInteract(PlayerInteractor who)
        {
            switch (Type)
            {
                case PieceType.Fogon: ServerCook(who); break;
                case PieceType.Cama: ServerSleep(who); break;
                case PieceType.Tumba: ServerLoot(who); break;
                case PieceType.Chacra: ServerFarm(who); break;
            }
        }

        private static ushort FindRawFood(PlayerInventory inv)
        {
            if (inv == null) return 0;
            for (int i = 0; i < inv.Count; i++)
            {
                ItemDef def = ItemDatabase.Get(inv.GetSlot(i).Id);
                if (def != null && def.IsCookable) return def.Id;
            }
            return 0;
        }

        private void ServerCook(PlayerInteractor who)
        {
            if (_cooking.Value) return;
            ushort raw = FindRawFood(who.Inventory);
            if (raw == 0 || !who.Inventory.ServerRemove(raw, 1)) return;

            ushort cooked = ItemDatabase.Get(raw).CooksInto;
            who.Inventory.ServerNotify($"Cocinando {ItemDatabase.NameOf(raw)}...");
            StartCoroutine(CookRoutine(who, cooked));
        }

        private IEnumerator CookRoutine(PlayerInteractor who, ushort cooked)
        {
            _cooking.Value = true;
            yield return new WaitForSeconds(cookSeconds);
            _cooking.Value = false;
            if (who != null && who.Inventory != null) who.Inventory.ServerAdd(cooked, 1);
        }

        private void ServerSleep(PlayerInteractor who)
        {
            if (who.Respawn != null) who.Respawn.ServerSetSpawn(transform.position + transform.right * 1.2f + Vector3.up);
            // Dormir repara las construcciones cercanas (después de un asalto)
            foreach (WorldPiece p in All)
                if (p != null && Vector3.Distance(p.transform.position, transform.position) < 15f) p.ServerRepair();

            who.Inventory?.ServerNotify("Reaparecerás en esta cama");
            // Lugar sagrado: aquí se cambia el set de magias
            who.GetComponent<INTI.Magic.PlayerMagic>()?.ServerOpenSanctuary();
        }

        private void ServerLoot(PlayerInteractor who)
        {
            if (who.Inventory == null) return;
            var leftover = new List<ItemSlot>();
            foreach (ItemSlot s in _storedItems)
            {
                int rest = who.Inventory.ServerAdd(s.Id, s.Amount, notify: false);
                if (rest > 0) leftover.Add(new ItemSlot(s.Id, rest));
            }
            _storedItems = leftover;

            if (_storedItems.Count == 0)
            {
                who.Inventory.ServerNotify("Recuperaste tus cosas");
                // GDD 0.3: periodo de gracia para poder huir con tus cosas
                who.GetComponent<PlayerDefense>()?.ServerGrantGrace(6f);
                base.Despawn();
            }
            else
            {
                who.Inventory.ServerNotify("No te entra todo: vacía espacio y vuelve");
            }
        }

        // ------------------------------------------------------------------ Aspecto placeholder

        private void Build()
        {
            if (_built) return;
            _built = true;
            PieceDef def = PieceDatabase.Get(Type);

            if (BuildModel(def)) return;

            switch (Type)
            {
                case PieceType.Fogon:
                    Box(new Vector3(0, 0.15f, 0), new Vector3(1.2f, 0.3f, 1.2f), def.Color, PrimitiveType.Cylinder, true);
                    var fire = Box(new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.5f, 0.5f), new Color(1f, 0.55f, 0.15f), PrimitiveType.Sphere, false);
                    var light = fire.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.6f, 0.3f);
                    light.range = 8f;
                    light.intensity = 2f;
                    fire.AddComponent<FireFlicker>();
                    _cookingFood = Box(new Vector3(0, 0.85f, 0), new Vector3(0.3f, 0.2f, 0.3f), new Color(0.6f, 0.4f, 0.2f), PrimitiveType.Sphere, false);
                    _cookingFood.SetActive(false);
                    break;

                case PieceType.Cama:
                    Box(new Vector3(0, def.Size.y * 0.5f, 0), def.Size, def.Color, PrimitiveType.Cube, true);
                    Box(new Vector3(0, def.Size.y + 0.08f, 0.7f), new Vector3(0.8f, 0.15f, 0.4f), new Color(0.9f, 0.88f, 0.8f), PrimitiveType.Cube, false);
                    break;

                case PieceType.Tumba:
                    Box(new Vector3(0, 0.1f, 0), new Vector3(1f, 0.2f, 1.6f), new Color(0.35f, 0.3f, 0.25f), PrimitiveType.Cube, true);
                    Box(new Vector3(0, 0.6f, -0.6f), new Vector3(0.15f, 1f, 0.15f), def.Color, PrimitiveType.Cube, false);
                    Box(new Vector3(0, 0.85f, -0.6f), new Vector3(0.6f, 0.15f, 0.15f), def.Color, PrimitiveType.Cube, false);
                    break;

                case PieceType.Chacra:
                    _mainRenderer = Box(new Vector3(0, def.Size.y * 0.5f, 0), def.Size, def.Color, PrimitiveType.Cube, true).GetComponent<Renderer>();
                    _cropVisual = Box(new Vector3(0, 0.3f, 0), new Vector3(2.6f, 0.1f, 2.6f), new Color(0.35f, 0.6f, 0.25f), PrimitiveType.Cube, false);
                    _cropVisual.SetActive(false);
                    break;

                default:
                    _mainRenderer = Box(new Vector3(0, def.Size.y * 0.5f, 0), def.Size, def.Color, PrimitiveType.Cube, true).GetComponent<Renderer>();
                    break;
            }
            if (_mainRenderer != null) _mainColor = _mainRenderer.material.color;
        }

        // ------------------------------------------------------------------ Modelos de Blender (Resources/Models/Edificios)

        private bool BuildModel(PieceDef def)
        {
            GameObject prefab = Resources.Load<GameObject>("Models/Edificios/Pieza_" + Type);
            if (prefab == null) return false;

            GameObject model = Instantiate(prefab, transform, false);
            model.name = prefab.name;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
                foreach (Material m in r.materials) { _tintMats.Add(m); _tintBase.Add(m.color); }

            // Colisión invisible con el mismo tamaño de antes (construir, chocar, interactuar, asaltos)
            var col = gameObject.AddComponent<BoxCollider>();
            switch (Type)
            {
                case PieceType.Fogon:
                    col.center = new Vector3(0f, 0.15f, 0f); col.size = new Vector3(1.2f, 0.3f, 1.2f);
                    var fire = Box(new Vector3(0, 0.4f, 0), new Vector3(0.45f, 0.45f, 0.45f), new Color(1f, 0.55f, 0.15f), PrimitiveType.Sphere, false);
                    var light = fire.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = new Color(1f, 0.6f, 0.3f);
                    light.range = 8f;
                    light.intensity = 2f;
                    fire.AddComponent<FireFlicker>();
                    _cookingFood = Box(new Vector3(0, 0.85f, 0), new Vector3(0.3f, 0.2f, 0.3f), new Color(0.6f, 0.4f, 0.2f), PrimitiveType.Sphere, false);
                    _cookingFood.SetActive(false);
                    break;
                case PieceType.Tumba:
                    col.center = new Vector3(0f, 0.1f, 0f); col.size = new Vector3(1f, 0.2f, 1.6f);
                    break;
                case PieceType.Chacra:
                    col.center = new Vector3(0f, def.Size.y * 0.5f, 0f); col.size = def.Size;
                    GameObject crop = Resources.Load<GameObject>("Models/Edificios/Pieza_Cultivo");
                    if (crop != null)
                    {
                        _cropVisual = Instantiate(crop, transform, false);
                        foreach (Collider c in _cropVisual.GetComponentsInChildren<Collider>()) Destroy(c);
                        _cropIsModel = true;
                    }
                    else
                    {
                        _cropVisual = Box(new Vector3(0, 0.3f, 0), new Vector3(2.6f, 0.1f, 2.6f), new Color(0.35f, 0.6f, 0.25f), PrimitiveType.Cube, false);
                    }
                    _cropVisual.SetActive(false);
                    break;
                default:
                    col.center = new Vector3(0f, def.Size.y * 0.5f, 0f); col.size = def.Size;
                    break;
            }
            return true;
        }

        private GameObject Box(Vector3 localPos, Vector3 scale, Color color, PrimitiveType type, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material.color = color;
            if (!keepCollider) Destroy(go.GetComponent<Collider>());
            return go;
        }
    }
}
