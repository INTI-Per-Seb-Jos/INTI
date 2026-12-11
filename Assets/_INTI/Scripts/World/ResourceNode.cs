using System.Collections;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Items;
using INTI.Player;
using UnityEngine;

namespace INTI.World
{
    public enum ResourceKind : byte { Arbol = 0, Roca = 1, Planta = 2 }

    /// <summary>
    /// Sprint 7: recurso recolectable (árbol, roca o planta) con la tecla E.
    /// Un solo prefab sirve para los tres tipos: el GameWorld elige el tipo al hacerlo aparecer
    /// y el aspecto se arma solo (placeholder hasta que Sebastiam haga los modelos).
    /// Se agota tras varios usos y vuelve a crecer después de un rato.
    /// </summary>
    public class ResourceNode : NetworkBehaviour, IInteractable
    {
        [SerializeField] private float regrowSeconds = 90f;

        private readonly SyncVar<byte> _kind = new SyncVar<byte>(0);
        private readonly SyncVar<byte> _remaining = new SyncVar<byte>(4);
        private readonly SyncVar<bool> _depleted = new SyncVar<bool>(false);

        private GameObject _visual;
        private bool _built;
        private bool _shownDepleted;

        public ResourceKind Kind => (ResourceKind)_kind.Value;

        /// <summary>Servidor: elegir tipo ANTES de hacer Spawn.</summary>
        public void ServerSetup(ResourceKind kind)
        {
            _kind.Value = (byte)kind;
            _remaining.Value = MaxUses(kind);
            _depleted.Value = false;
        }

        // Los SyncVar ya tienen su valor en OnStartServer / OnStartClient
        public override void OnStartServer()
        {
            base.OnStartServer();
            BuildVisual();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            BuildVisual();
        }

        private void Update()
        {
            if (!_built) return;
            if (_shownDepleted != _depleted.Value)
            {
                _shownDepleted = _depleted.Value;
                if (_visual != null) _visual.SetActive(!_shownDepleted);
            }
        }

        // ------------------------------------------------------------------ Interacción

        public string GetPrompt(PlayerInteractor who)
        {
            if (_depleted.Value) return "";
            switch (Kind)
            {
                case ResourceKind.Arbol: return "Talar árbol";
                case ResourceKind.Roca: return "Picar piedra";
                default: return "Recoger planta";
            }
        }

        public void ServerInteract(PlayerInteractor who)
        {
            if (_depleted.Value || who.Inventory == null) return;

            switch (Kind)
            {
                case ResourceKind.Arbol:
                    // Con hacha de cobre (Sprint 14) se saca el doble
                    who.Inventory.ServerAdd(ItemDatabase.Madera, who.Inventory.Has(ItemDatabase.HachaCobre, 1) ? 4 : 2);
                    break;
                case ResourceKind.Roca:
                    who.Inventory.ServerAdd(ItemDatabase.Piedra, 2);
                    break;
                default:
                    who.Inventory.ServerAdd(ItemDatabase.Fibra, 1);
                    // Las plantas a veces dan papa o camote
                    float r = Random.value;
                    if (r < 0.35f) who.Inventory.ServerAdd(ItemDatabase.Papa, 1);
                    else if (r < 0.6f) who.Inventory.ServerAdd(ItemDatabase.Camote, 1);
                    break;
            }

            ObserversShake();

            _remaining.Value = (byte)Mathf.Max(0, _remaining.Value - 1);
            if (_remaining.Value == 0)
            {
                _depleted.Value = true;
                StartCoroutine(Regrow());
            }
        }

        private IEnumerator Regrow()
        {
            yield return new WaitForSeconds(regrowSeconds);
            _remaining.Value = MaxUses(Kind);
            _depleted.Value = false;
        }

        private static byte MaxUses(ResourceKind k) => k == ResourceKind.Planta ? (byte)1 : (byte)4;

        [ObserversRpc]
        private void ObserversShake()
        {
            if (_visual != null && isActiveAndEnabled) StartCoroutine(Shake());
        }

        private IEnumerator Shake()
        {
            Vector3 basePos = _visual.transform.localPosition;
            float t = 0f;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                _visual.transform.localPosition = basePos + Random.insideUnitSphere * 0.06f;
                yield return null;
            }
            _visual.transform.localPosition = basePos;
        }

        // ------------------------------------------------------------------ Aspecto placeholder

        private void BuildVisual()
        {
            if (_built) return;
            _built = true;

            _visual = new GameObject("Visual");
            _visual.transform.SetParent(transform, false);

            if (!BuildModel())
            {
                // Sin modelos: formas provisionales
                switch (Kind)
                {
                    case ResourceKind.Arbol:
                        Part(PrimitiveType.Cylinder, new Vector3(0, 1.5f, 0), new Vector3(0.45f, 1.5f, 0.45f), new Color(0.4f, 0.27f, 0.15f), true);
                        Part(PrimitiveType.Sphere, new Vector3(0, 3.4f, 0), new Vector3(2.4f, 2f, 2.4f), new Color(0.25f, 0.45f, 0.2f), false);
                        break;
                    case ResourceKind.Roca:
                        Part(PrimitiveType.Sphere, new Vector3(0, 0.45f, 0), new Vector3(1.4f, 0.9f, 1.2f), new Color(0.5f, 0.5f, 0.52f), true);
                        break;
                    default:
                        Part(PrimitiveType.Sphere, new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0.6f, 0.7f), new Color(0.4f, 0.65f, 0.25f), true);
                        break;
                }
            }

            _shownDepleted = _depleted.Value;
            _visual.SetActive(!_shownDepleted);
        }

        // ------------------------------------------------------------------ Modelos de Blender (Resources/Models/Entorno)

        private static GameObject[] _trees, _rocks, _plants;

        private static void LoadModels()
        {
            if (_trees != null) return;
            GameObject[] all = Resources.LoadAll<GameObject>("Models/Entorno");
            var t = new System.Collections.Generic.List<GameObject>();
            var r = new System.Collections.Generic.List<GameObject>();
            var p = new System.Collections.Generic.List<GameObject>();
            foreach (GameObject g in all)
            {
                if (g.name.StartsWith("Arbol_")) t.Add(g);
                else if (g.name.StartsWith("Roca_")) r.Add(g);
                else if (g.name.StartsWith("Planta_")) p.Add(g);
            }
            System.Comparison<GameObject> byName = (a, b) => string.CompareOrdinal(a.name, b.name);
            t.Sort(byName); r.Sort(byName); p.Sort(byName);
            _trees = t.ToArray(); _rocks = r.ToArray(); _plants = p.ToArray();
        }

        /// <summary>Elige una variante según la posición (igual en todas las PCs, sin usar la red).</summary>
        private bool BuildModel()
        {
            LoadModels();
            GameObject[] options = Kind == ResourceKind.Arbol ? _trees : Kind == ResourceKind.Roca ? _rocks : _plants;
            if (options == null || options.Length == 0) return false;

            Vector3 p = transform.position;
            int hash = ((Mathf.RoundToInt(p.x * 0.5f) * 73856093) ^ (Mathf.RoundToInt(p.z * 0.5f) * 19349663)) & 0x7fffffff;
            GameObject prefab = options[hash % options.Length];
            float scale = Kind == ResourceKind.Arbol ? 0.85f + (hash % 40) / 100f    // 0.85 – 1.25
                        : Kind == ResourceKind.Roca ? 0.8f + (hash % 50) / 100f      // 0.8 – 1.3
                        : 0.9f + (hash % 30) / 100f;

            GameObject model = Instantiate(prefab, _visual.transform, false);
            model.name = prefab.name;
            model.transform.localScale = Vector3.one * scale;
            foreach (Collider c in model.GetComponentsInChildren<Collider>()) Destroy(c);

            // Colisión simple (para chocar y para poder interactuar con E)
            switch (Kind)
            {
                case ResourceKind.Arbol:
                    var trunk = _visual.AddComponent<CapsuleCollider>();
                    trunk.center = new Vector3(0f, 1.5f * scale, 0f);
                    trunk.radius = 0.35f * scale;
                    trunk.height = 3f * scale;
                    break;
                case ResourceKind.Roca:
                    Bounds b = new Bounds(model.transform.position, Vector3.zero);
                    foreach (Renderer rr in model.GetComponentsInChildren<Renderer>()) b.Encapsulate(rr.bounds);
                    var box = _visual.AddComponent<BoxCollider>();
                    box.center = _visual.transform.InverseTransformPoint(b.center);
                    Vector3 ls = _visual.transform.lossyScale;
                    box.size = new Vector3(b.size.x / ls.x, b.size.y / ls.y, b.size.z / ls.z) * 0.85f;
                    break;
                default:
                    var sphere = _visual.AddComponent<SphereCollider>();
                    sphere.center = new Vector3(0f, 0.3f, 0f);
                    sphere.radius = 0.45f;
                    break;
            }
            return true;
        }

        private void Part(PrimitiveType type, Vector3 pos, Vector3 scale, Color color, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(_visual.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material.color = color;
            if (!keepCollider) Destroy(go.GetComponent<Collider>());
        }
    }
}
