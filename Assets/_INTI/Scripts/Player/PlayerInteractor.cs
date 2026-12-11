using FishNet.Object;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Sprint 7: interactuar con la tecla E (recolectar, cocinar, dormir, recuperar la tumba...).
    /// El dueño busca lo más cercano frente a él; el servidor valida la distancia y ejecuta.
    /// </summary>
    public class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField] private float range = 2.6f;
        [SerializeField] private float serverMaxRange = 4f;
        [SerializeField] private float cooldown = 0.35f;

        private readonly Collider[] _overlap = new Collider[32];
        private NetworkBehaviour _current;
        private float _nextUse;
        private float _serverNextUse;

        public PlayerInventory Inventory { get; private set; }
        public PlayerRespawn Respawn { get; private set; }

        /// <summary>Texto para el HUD, ej. "E: Talar árbol". Vacío si no hay nada cerca.</summary>
        public string CurrentPrompt { get; private set; } = "";

        private void Awake()
        {
            Inventory = GetComponent<PlayerInventory>();
            Respawn = GetComponent<PlayerRespawn>();
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            _current = FindBest(out string prompt);
            CurrentPrompt = _current != null && !string.IsNullOrEmpty(prompt) ? "E: " + prompt : "";

            Keyboard kb = Keyboard.current;
            if (kb == null || GameUI.MenuOpen) return;

            if (kb.eKey.wasPressedThisFrame && _current != null && !string.IsNullOrEmpty(prompt) && Time.time >= _nextUse)
            {
                _nextUse = Time.time + cooldown;
                ServerInteract(_current.NetworkObject);
            }
        }

        private NetworkBehaviour FindBest(out string prompt)
        {
            prompt = "";
            NetworkBehaviour best = null;
            float bestScore = float.MaxValue;

            Vector3 origin = transform.position;
            Vector3 forward = transform.forward; forward.y = 0f;

            int count = Physics.OverlapSphereNonAlloc(origin, range, _overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                IInteractable it = _overlap[i].GetComponentInParent<IInteractable>();
                if (it == null || !(it is NetworkBehaviour nb) || nb.transform.root == transform.root) continue;

                string p = it.GetPrompt(this);
                if (string.IsNullOrEmpty(p)) continue;

                Vector3 to = _overlap[i].ClosestPoint(origin) - origin; to.y = 0f;
                // Prioriza lo que está enfrente y cerca
                float angle = to.sqrMagnitude > 0.001f ? Vector3.Angle(forward, to) : 0f;
                float score = to.magnitude + angle * 0.02f;
                if (score < bestScore) { bestScore = score; best = nb; prompt = p; }
            }
            return best;
        }

        [ServerRpc]
        private void ServerInteract(NetworkObject target)
        {
            if (target == null || Time.time < _serverNextUse) return;
            _serverNextUse = Time.time + cooldown * 0.8f;

            IInteractable it = target.GetComponentInChildren<IInteractable>();
            if (it == null) return;

            // Distancia al collider más cercano del objeto
            float dist = float.MaxValue;
            foreach (Collider c in target.GetComponentsInChildren<Collider>())
                dist = Mathf.Min(dist, Vector3.Distance(c.ClosestPoint(transform.position), transform.position));
            if (dist > serverMaxRange) return;

            it.ServerInteract(this);
        }
    }
}
