using FishNet.Object;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 9: modo construcción.
    ///   B        entrar / salir del modo construcción
    ///   1-6      elegir pieza (piso, pared, techo, fogón, cama, chacra)
    ///   R        girar 90°
    ///   Clic izq colocar (gasta los materiales)
    /// Se ve una vista previa verde (alcanza) o roja (faltan materiales).
    /// El servidor revisa la distancia y los materiales antes de crear la pieza.
    /// </summary>
    public class PlayerBuilder : NetworkBehaviour
    {
        [SerializeField] private float maxDistance = 7f;
        [SerializeField] private float gridSize = 1f;
        [SerializeField] private float serverMaxDistance = 10f;

        private PlayerInventory _inventory;
        private GameObject _ghost;
        private Renderer _ghostRenderer;
        private int _selected;
        private int _rotationSteps;
        private bool _validSpot;
        private Vector3 _spot;

        public bool IsBuilding { get; private set; }
        public PieceType Selected => PieceDatabase.BuildMenu[_selected];

        private void Awake()
        {
            _inventory = GetComponent<PlayerInventory>();
        }

        private void Update()
        {
            if (!base.IsOwner) return;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (kb.bKey.wasPressedThisFrame && !GameUI.MenuOpen) SetBuilding(!IsBuilding);
            if (!IsBuilding) return;
            if (GameUI.MenuOpen) { if (_ghost) _ghost.SetActive(false); return; }

            // Elegir pieza
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
            for (int i = 0; i < keys.Length && i < PieceDatabase.BuildMenu.Length; i++)
                if (kb[keys[i]].wasPressedThisFrame && _selected != i) { _selected = i; RebuildGhost(); }

            if (kb.rKey.wasPressedThisFrame) _rotationSteps = (_rotationSteps + 1) % 4;

            UpdateGhost();

            if (Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame && _validSpot)
            {
                PieceDef def = PieceDatabase.Get(Selected);
                if (CanAfford(def))
                    ServerPlace((byte)Selected, _spot, _rotationSteps * 90f);
                else
                    _inventory?.LocalNotify($"Te falta: {PieceDatabase.CostText(def)}");
            }
        }

        private void SetBuilding(bool on)
        {
            IsBuilding = on;
            if (on) RebuildGhost();
            else if (_ghost != null) Destroy(_ghost);
        }

        private bool CanAfford(PieceDef def)
        {
            if (_inventory == null) return false;
            foreach (Cost c in def.Costs)
                if (!_inventory.Has(c.Item, c.Amount)) return false;
            return true;
        }

        // ------------------------------------------------------------------ Vista previa (local)

        private void RebuildGhost()
        {
            if (_ghost != null) Destroy(_ghost);
            PieceDef def = PieceDatabase.Get(Selected);

            _ghost = new GameObject("BuildGhost");
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(_ghost.transform, false);
            box.transform.localPosition = new Vector3(0f, def.Size.y * 0.5f, 0f);
            box.transform.localScale = def.Size;
            _ghostRenderer = box.GetComponent<Renderer>();
            _ghostRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void UpdateGhost()
        {
            if (_ghost == null) RebuildGhost();
            Camera cam = Camera.main;
            _validSpot = false;
            if (cam == null) { _ghost.SetActive(false); return; }

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance + 8f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.root == transform.root) continue; // ignorarse a uno mismo
                if (Vector3.Distance(transform.position, hit.point) > maxDistance) break;

                Vector3 p = hit.point;
                p.x = Mathf.Round(p.x / gridSize) * gridSize;
                p.z = Mathf.Round(p.z / gridSize) * gridSize;
                _spot = p;
                _validSpot = true;
                break;
            }

            _ghost.SetActive(_validSpot);
            if (!_validSpot) return;

            _ghost.transform.SetPositionAndRotation(_spot, Quaternion.Euler(0f, _rotationSteps * 90f, 0f));
            bool afford = CanAfford(PieceDatabase.Get(Selected));
            _ghostRenderer.material.color = afford ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.3f, 0.3f);
        }

        // ------------------------------------------------------------------ Servidor

        [ServerRpc]
        private void ServerPlace(byte type, Vector3 position, float rotY)
        {
            PieceType pt = (PieceType)type;
            if (!System.Enum.IsDefined(typeof(PieceType), pt)) return;
            PieceDef def = PieceDatabase.Get(pt);
            if (!def.Buildable || _inventory == null || GameWorld.Instance == null) return;
            if (Vector3.Distance(transform.position, position) > serverMaxDistance) return;

            // Todo o nada: primero revisa, luego cobra
            foreach (Cost c in def.Costs)
                if (!_inventory.Has(c.Item, c.Amount))
                {
                    _inventory.ServerNotify($"Te falta material: {PieceDatabase.CostText(def)}");
                    return;
                }
            foreach (Cost c in def.Costs) _inventory.ServerRemove(c.Item, c.Amount);

            GameWorld.Instance.ServerSpawnPiece(pt, position, Quaternion.Euler(0f, rotY, 0f));
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (_ghost != null) Destroy(_ghost);
        }

        private void OnDestroy()
        {
            if (_ghost != null) Destroy(_ghost);
        }
    }
}
