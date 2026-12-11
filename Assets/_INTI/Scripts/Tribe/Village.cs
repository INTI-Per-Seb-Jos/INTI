using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using INTI.Items;
using INTI.Player;
using INTI.Tools;
using INTI.World;
using UnityEngine;

namespace INTI.Tribe
{
    /// <summary>Una oferta de trueque: el jugador paga A y recibe B.</summary>
    public class TradeOffer
    {
        public ushort PayItem; public int PayAmount;
        public ushort GetItem; public int GetAmount;
        public Attitude MinAttitude = Attitude.Temeroso;
    }

    /// <summary>
    /// Fase 4 (Sprints 11-14): una aldea (por ahora, inspirada en los tallanes).
    /// Va en un objeto de escena con NetworkObject, en el centro de la aldea.
    ///
    ///  S11  Arma las casas, el fogón comunal, el almacén, la chacra y el embarcadero, y hace
    ///       aparecer a los aldeanos (con un curaca que tiene nombre).
    ///  S12  Guarda, POR CADA JUGADOR: confianza, temor y los últimos 5 hechos que recuerda.
    ///  S13  Nivel de idioma de cada jugador con esta tribu.
    ///  S14  Trueque, regalos, ayni (favores recíprocos) y el almacén (que se puede robar).
    ///
    /// Todo se decide en el servidor. Cada jugador recibe SOLO su propia relación,
    /// así cada uno ve a la tribu tratarlo distinto.
    /// </summary>
    public class Village : NetworkBehaviour, IInteractable
    {
        public static readonly List<Village> All = new List<Village>();

        [Header("Identidad")]
        [SerializeField] private string villageId = "tallanes";
        [SerializeField] private string displayName = "Aldea tallán";
        [SerializeField] private string leaderName = "Curaca Ñaupari";

        [Header("Aldeanos")]
        [Tooltip("Prefab del aldeano (NetworkObject + Villager).")]
        [SerializeField] private NetworkObject villagerPrefab;
        [SerializeField] private float radius = 12f;
        [SerializeField] private float villagerRespawnSeconds = 120f;

        private static readonly VillagerRole[] StartingRoles =
            { VillagerRole.Curaca, VillagerRole.Pescador, VillagerRole.Pescador, VillagerRole.Agricultora, VillagerRole.Artesano, VillagerRole.Tejedora };

        [Header("Datos editables (Sprint 22)")]
        [Tooltip("Asset con nombre, trueques, favores y textos (Create → INTI → Aldea). Vacío = valores por defecto.")]
        [SerializeField] private VillageData data;

        private TradeOffer[] _offers;
        private FavorRequest[] _favorPool;
        private string[] Names => data.villagerNames != null && data.villagerNames.Length > 0 ? data.villagerNames : new[] { "Aldeano" };

        /// <summary>Datos de la aldea (textos, trueques, favores).</summary>
        public VillageData Data => data;
        /// <summary>Trueques que ofrece esta aldea.</summary>
        public TradeOffer[] Offers => _offers;

        // ---------- Servidor
        private readonly Dictionary<string, TribeRecord> _records = new Dictionary<string, TribeRecord>();
        private readonly Dictionary<string, float> _cooldowns = new Dictionary<string, float>();
        private readonly List<Villager> _villagers = new List<Villager>();
        private float _nextFearDecay;
        private float _nextWorkerCheck;

        // ---------- Cliente (solo la relación del jugador local)
        public TribeRecord LocalRecord { get; private set; }
        public string LocalFavorText { get; private set; } = "";
        public bool LocalFavorReady { get; private set; }

        private bool _built;

        public string Id => villageId;
        public string DisplayName => displayName;
        public string LeaderName => leaderName;
        public float Radius => radius;

        // ---------- Puntos de la aldea (iguales en todas las PCs)
        public Vector3 Center => transform.position;
        public Vector3 StoragePoint => Center + new Vector3(4f, 0f, -4f);
        public Vector3 FieldPoint => Center + new Vector3(-9f, 0f, 7f);
        public Vector3 FishingPoint => Center + new Vector3(10f, 0f, 9f);
        public Vector3 HutPoint(int i) => Center + Quaternion.Euler(0f, i * 60f + 30f, 0f) * Vector3.forward * (radius * 0.8f);
        public Vector3 HutDoor(int i) => HutPoint(i) + (Center - HutPoint(i)).normalized * 2.2f;
        public Vector3 FireRingPoint(int i) => Center + Quaternion.Euler(0f, i * 55f, 0f) * Vector3.forward * 3f;

        private void Awake()
        {
            if (!All.Contains(this)) All.Add(this);

            if (data == null) data = VillageData.CreateDefault();
            if (!string.IsNullOrEmpty(data.displayName)) displayName = data.displayName;
            if (!string.IsNullOrEmpty(data.leaderName)) leaderName = data.leaderName;
            _offers = data.BuildOffers();
            _favorPool = data.BuildFavors();
        }
        private void OnDestroy() { All.Remove(this); }

        public static Village Nearest(Vector3 pos, float maxDistance = float.MaxValue)
        {
            Village best = null;
            float bestD = maxDistance;
            foreach (Village v in All)
            {
                float d = Vector3.Distance(pos, v.Center);
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            BuildLayout();
            if (GameWorld.Instance != null) ServerImport(GameWorld.Instance.LoadedTribes);
            SpawnVillagers();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            BuildLayout();
        }

        private void Update()
        {
            if (!base.IsServerInitialized) return;

            if (Time.time >= _nextWorkerCheck)
            {
                _nextWorkerCheck = Time.time + 5f;
                ServerCheckWorkers();
            }

            // El temor se olvida poco a poco
            if (Time.time >= _nextFearDecay)
            {
                _nextFearDecay = Time.time + 120f;
                foreach (TribeRecord r in _records.Values)
                    if (r.fear > 0f) r.Change(0f, -1f);
            }
        }

        // ================================================================== Aldeanos

        private void SpawnVillagers()
        {
            if (villagerPrefab == null)
            {
                Debug.LogError("[Village] Falta asignar el prefab del aldeano.", this);
                return;
            }
            for (int i = 0; i < StartingRoles.Length; i++)
                SpawnVillager(StartingRoles[i], i, i == 0 ? leaderName : Names[(i - 1) % Names.Length]);
        }

        private void SpawnVillager(VillagerRole role, int home, string name)
        {
            NetworkObject nob = Instantiate(villagerPrefab, HutDoor(home) + Vector3.up, Quaternion.identity);
            Villager v = nob.GetComponent<Villager>();
            v.ServerSetup(this, name, role, home);
            base.ServerManager.Spawn(nob);
            _villagers.Add(v);
        }

        private System.Collections.IEnumerator RespawnVillager(VillagerRole role, int home)
        {
            yield return new WaitForSeconds(villagerRespawnSeconds);
            string name = role == VillagerRole.Curaca ? leaderName : Names[Random.Range(0, Names.Length)];
            if (base.IsServerInitialized) SpawnVillager(role, home, name);
        }

        // ================================================================== Registro de relaciones (servidor)

        public TribeRecord ServerGetRecord(PlayerIdentity id)
        {
            if (id == null || string.IsNullOrEmpty(id.Key)) return null;
            if (!_records.TryGetValue(id.Key, out TribeRecord r))
            {
                r = new TribeRecord { playerKey = id.Key, playerName = id.DisplayName };
                _records[id.Key] = r;
                PlaytestLog.Event($"Primer contacto de {id.DisplayName} con {displayName}");
            }
            return r;
        }

        private static PlayerIdentity IdentityOf(Transform t) => t != null ? t.GetComponentInParent<PlayerIdentity>() : null;

        private bool CooldownReady(string key, float seconds)
        {
            if (_cooldowns.TryGetValue(key, out float until) && Time.time < until) return false;
            _cooldowns[key] = Time.time + seconds;
            return true;
        }

        public void ServerOnPlayerJoined(PlayerIdentity id) => Sync(id);

        /// <summary>Envía al dueño su propia relación con esta aldea.</summary>
        private readonly Dictionary<string, Attitude> _lastAttitude = new Dictionary<string, Attitude>();

        private void Sync(PlayerIdentity id)
        {
            TribeRecord r = ServerGetRecord(id);
            if (r == null) return;

            // Registro del playtest: cada vez que cambia cómo ve la tribu a este jugador
            if (!_lastAttitude.TryGetValue(r.playerKey, out Attitude before) || before != r.Attitude)
            {
                _lastAttitude[r.playerKey] = r.Attitude;
                PlaytestLog.Event($"[{r.playerName}] {displayName} ahora lo ve como {Attitudes.Name(r.Attitude)} (confianza {r.trust:0}, temor {r.fear:0})");
            }

            string favorText = "";
            bool ready = false;
            if (r.activeFavor != null)
            {
                FavorRequest f = r.activeFavor;
                if (f.IsKillTask)
                {
                    favorText = $"{f.description} ({f.killsDone}/{f.killsNeeded})";
                    ready = f.killsDone >= f.killsNeeded;
                }
                else
                {
                    PlayerInventory inv = id.GetComponent<PlayerInventory>();
                    int have = inv != null ? inv.CountOf(f.item) : 0;
                    favorText = $"{f.description} ({Mathf.Min(have, f.amount)}/{f.amount})";
                    ready = have >= f.amount;
                }
            }
            TargetSync(id.Owner, JsonUtility.ToJson(r), favorText, ready);
        }

        [TargetRpc]
        private void TargetSync(NetworkConnection conn, string json, string favorText, bool favorReady)
        {
            LocalRecord = JsonUtility.FromJson<TribeRecord>(json);
            LocalFavorText = favorText;
            LocalFavorReady = favorReady;
        }

        // ================================================================== Hechos (servidor)

        public void ServerOnVillagerDamaged(Villager v, Transform attacker)
        {
            PlayerIdentity id = IdentityOf(attacker);
            TribeRecord r = ServerGetRecord(id);
            if (r == null || !CooldownReady(id.Key + ":ataque", 3f)) return;
            r.Change(-10f, +12f);
            r.Remember(DeedKind.Ataque, $"atacaste a {v.DisplayName}", mergeWithLastOfSameKind: true);
            id.ServerAddCruelty(2, "atacó a un aldeano");
            Sync(id);
        }

        public void ServerOnVillagerKilled(Villager v, Transform killer)
        {
            PlayerIdentity id = IdentityOf(killer);
            TribeRecord r = ServerGetRecord(id);
            if (r != null)
            {
                r.Change(-35f, +25f);
                r.Remember(DeedKind.Asesinato, $"mataste a {v.DisplayName}");
                id.ServerAddCruelty(10, "mató a un aldeano");
                Sync(id);
            }
            _villagers.Remove(v);
            StartCoroutine(RespawnVillager(v.Role, v.Home));
        }

        /// <summary>Llamado por los enemigos al morir: defensa de la aldea y favores de ayni.</summary>
        public static void ServerNotifyEnemyKilled(Vector3 position, Transform killer)
        {
            foreach (Village v in All) v.OnEnemyKilled(position, killer);
        }

        private void OnEnemyKilled(Vector3 position, Transform killer)
        {
            if (!base.IsServerInitialized) return;
            PlayerIdentity id = IdentityOf(killer);
            TribeRecord r = ServerGetRecord(id);
            if (r == null) return;

            if (r.activeFavor != null && r.activeFavor.IsKillTask) r.activeFavor.killsDone++;

            if (Vector3.Distance(position, Center) <= radius + 15f)
            {
                r.Change(+6f, +1f);
                r.Remember(DeedKind.Defensa, "nos defendiste de los caníbales", mergeWithLastOfSameKind: true);
            }
            Sync(id);
        }

        /// <summary>Llamado al morir un jugador: si fue cerca, pierde algo de respeto (GDD).</summary>
        public static void ServerNotifyPlayerDied(PlayerIdentity id, Vector3 position)
        {
            foreach (Village v in All)
            {
                if (!v.IsServerInitialized || Vector3.Distance(position, v.Center) > v.radius + 30f) continue;
                TribeRecord r = v.ServerGetRecord(id);
                if (r == null) continue;
                r.Change(-3f, 0f);
                r.Remember(DeedKind.Caida, "caíste cerca de la aldea", mergeWithLastOfSameKind: true);
                v.Sync(id);
            }
        }

        // ================================================================== Diálogo (cliente → servidor)

        /// <summary>Servidor: un jugador habló con un aldeano (tecla E). Abre el diálogo en su pantalla.</summary>
        public void ServerOpenDialogue(PlayerInteractor who, Villager npc)
        {
            PlayerIdentity id = who.GetComponent<PlayerIdentity>();
            if (ServerGetRecord(id) == null) return;
            Sync(id);
            TargetOpenDialogue(id.Owner, npc.NetworkObject);
        }

        [TargetRpc]
        private void TargetOpenDialogue(NetworkConnection conn, NetworkObject npc)
        {
            Villager v = npc != null ? npc.GetComponent<Villager>() : null;
            if (v != null) DialogueUI.Open(this, v);
        }

        private bool TryGetCaller(NetworkConnection conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r, float maxDistance = 25f)
        {
            id = null; inv = null; r = null;
            if (conn == null || conn.FirstObject == null) return false;
            id = conn.FirstObject.GetComponent<PlayerIdentity>();
            inv = conn.FirstObject.GetComponent<PlayerInventory>();
            r = ServerGetRecord(id);
            return r != null && inv != null && Vector3.Distance(conn.FirstObject.transform.position, Center) <= radius + maxDistance;
        }

        public void RequestTalk() => ServerTalk();

        [ServerRpc(RequireOwnership = false)]
        private void ServerTalk(NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out _, out TribeRecord r)) return;
            if (r.Attitude == Attitude.Hostil) return;

            if (CooldownReady(id.Key + ":idioma-charla", 8f)) r.languageXp += 4;
            if (CooldownReady(id.Key + ":confianza-charla", 60f)) r.Change(+1f, 0f);
            if (r.memory.Count == 0) r.Remember(DeedKind.Conversacion, "te acercaste a conversar en paz");
            Sync(id);
        }

        public void RequestGift(int slot) => ServerGift(slot);

        [ServerRpc(RequireOwnership = false)]
        private void ServerGift(int slot, NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;
            ItemSlot s = inv.GetSlot(slot);
            ItemDef def = ItemDatabase.Get(s.Id);
            if (def == null || !inv.ServerRemoveFromSlot(slot, 1)) return;

            float gain = Mathf.Clamp(def.Value * 0.6f, 1f, 10f);
            if (r.Attitude == Attitude.Hostil) gain *= 0.5f; // cuesta más recuperar a una tribu hostil
            r.Change(gain, -1f);
            r.languageXp += 3;
            r.Remember(DeedKind.Regalo, $"nos regalaste {def.Name}", mergeWithLastOfSameKind: true);
            inv.ServerNotify($"Regalaste {def.Name} (+{gain:0} confianza)");
            Sync(id);
        }

        public static int PriceFor(TradeOffer o, Attitude a)
        {
            float mult;
            switch (a)
            {
                case Attitude.Aliado: mult = 0.6f; break;
                case Attitude.Amistoso: mult = 0.75f; break;
                case Attitude.Neutral: mult = 1f; break;
                case Attitude.Desconfiado: mult = 1.5f; break;
                case Attitude.Temeroso: mult = 0.5f; break; // te dan lo que pidas... por miedo
                default: return -1; // hostil: no comercian
            }
            return Mathf.Max(1, Mathf.CeilToInt(o.PayAmount * mult));
        }

        public void RequestTrade(int offerIndex) => ServerTrade(offerIndex);

        [ServerRpc(RequireOwnership = false)]
        private void ServerTrade(int offerIndex, NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;
            if (offerIndex < 0 || offerIndex >= Offers.Length) return;

            TradeOffer o = Offers[offerIndex];
            Attitude a = r.Attitude;
            int price = PriceFor(o, a);
            if (price < 0 || a < o.MinAttitude)
            {
                inv.ServerNotify("No quieren comerciar eso contigo");
                return;
            }
            if (!inv.ServerRemove(o.PayItem, price))
            {
                inv.ServerNotify($"Te falta: {price} {ItemDatabase.NameOf(o.PayItem)}");
                return;
            }
            inv.ServerAdd(o.GetItem, o.GetAmount);

            r.Change(+2f, a == Attitude.Temeroso ? +1f : 0f);
            r.languageXp += 6;
            r.Remember(DeedKind.Comercio,
                $"comerciaste con nosotros ({price} {ItemDatabase.NameOf(o.PayItem)} por {o.GetAmount} {ItemDatabase.NameOf(o.GetItem)})",
                mergeWithLastOfSameKind: true);
            Sync(id);
        }

        // ---------- Ayni

        public void RequestAyniAccept() => ServerAyniAccept();
        public void RequestAyniDeliver() => ServerAyniDeliver();
        public void RequestAyniAsk() => ServerAyniAsk();

        [ServerRpc(RequireOwnership = false)]
        private void ServerAyniAccept(NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;
            if (r.Attitude == Attitude.Hostil || r.activeFavor != null) return;

            if (_favorPool.Length == 0) return;
            FavorRequest t = _favorPool[Random.Range(0, _favorPool.Length)];
            r.activeFavor = new FavorRequest
            {
                description = t.description, item = t.item, amount = t.amount, killsNeeded = t.killsNeeded
            };
            inv.ServerNotify("Favor aceptado: " + t.description);
            Sync(id);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerAyniDeliver(NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;
            FavorRequest f = r.activeFavor;
            if (f == null) return;

            if (f.IsKillTask)
            {
                if (f.killsDone < f.killsNeeded) return;
            }
            else if (!inv.ServerRemove(f.item, f.amount))
            {
                inv.ServerNotify("Todavía no tienes lo que piden");
                return;
            }

            r.activeFavor = null;
            r.ayniBalance++;
            r.Change(+8f, 0f);
            r.languageXp += 8;
            r.Remember(DeedKind.AyniCumplido, "cumpliste el ayni que te pedimos");
            inv.ServerAdd(ItemDatabase.PescadoAsado, 2);
            inv.ServerNotify("¡Ayni cumplido! La aldea te debe un favor");
            Sync(id);
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerAyniAsk(NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;
            if (r.Attitude == Attitude.Hostil) return;
            if (!CooldownReady(id.Key + ":pedir", 5f)) return;

            if (r.ayniBalance <= 0)
            {
                // Pedir sin haber dado rompe el ayni
                r.Change(-6f, 0f);
                r.Remember(DeedKind.AyniRoto, "pediste sin dar nada (rompiste el ayni)");
                inv.ServerNotify("\"El ayni es dar y recibir\" (−confianza)");
                Sync(id);
                return;
            }

            r.ayniBalance--;
            if (r.Attitude == Attitude.Aliado && !inv.Has(ItemDatabase.HachaCobre, 1))
                inv.ServerAdd(ItemDatabase.HachaCobre, 1);
            else if (Random.value < 0.5f)
                inv.ServerAdd(ItemDatabase.Mullu, 1);
            else
                inv.ServerAdd(ItemDatabase.PescadoAsado, 3);
            inv.ServerNotify("La aldea te devolvió el favor");
            Sync(id);
        }

        /// <summary>Servidor: cambiar confianza/temor a mano (panel de pruebas).</summary>
        public void ServerDevAdjust(PlayerIdentity id, float trust, float fear)
        {
            TribeRecord r = ServerGetRecord(id);
            if (r == null) return;
            r.Change(trust, fear);
            Sync(id);
        }

        // ================================================================== Trabajadores para chacras (Sprint 15)

        public static int MaxWorkersFor(Attitude a) => a == Attitude.Aliado ? 2 : a == Attitude.Amistoso ? 1 : 0;

        private int WorkersLentTo(string playerKey)
        {
            int n = 0;
            foreach (Villager v in _villagers)
                if (v != null && v.IsWorker && v.FarmOwnerKey == playerKey) n++;
            return n;
        }

        public void RequestWorker() => ServerRequestWorker();

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestWorker(NetworkConnection conn = null)
        {
            if (!TryGetCaller(conn, out PlayerIdentity id, out PlayerInventory inv, out TribeRecord r)) return;

            int max = MaxWorkersFor(r.Attitude);
            if (max == 0) { inv.ServerNotify("Solo prestan trabajadores a quien es su amigo"); return; }
            if (WorkersLentTo(id.Key) >= max) { inv.ServerNotify($"Ya te prestaron {max} trabajador(es)"); return; }
            if (r.ayniBalance <= 0) { inv.ServerNotify("Primero cumple un ayni: así se pide ayuda"); return; }

            // La chacra sin trabajador más cercana al jugador
            WorldPiece farm = null;
            float best = 80f;
            foreach (WorldPiece p in WorldPiece.All)
            {
                if (p == null || p.Type != PieceType.Chacra || p.HasWorker || p.IsDestroyed) continue;
                float d = Vector3.Distance(p.transform.position, id.transform.position);
                if (d < best) { best = d; farm = p; }
            }
            if (farm == null) { inv.ServerNotify("Construye una chacra cerca (B → 6) y vuelve"); return; }

            Villager worker = null;
            foreach (Villager v in _villagers)
                if (v != null && !v.IsDead && !v.IsWorker && v.Role != VillagerRole.Curaca) { worker = v; break; }
            if (worker == null) { inv.ServerNotify("No queda nadie libre en la aldea"); return; }

            worker.ServerAssignFarm(farm, id.Key);
            farm.ServerSetWorker(worker.DisplayName);
            r.ayniBalance--;
            r.Remember(DeedKind.Ayuda, $"te prestamos a {worker.DisplayName} para tu chacra");
            inv.ServerNotify($"{worker.DisplayName} trabajará tu chacra");
            PlaytestLog.Event($"{id.DisplayName} recibió a {worker.DisplayName} como trabajador");
            Sync(id);
        }

        /// <summary>Libera al trabajador con ese nombre (su chacra fue destruida).</summary>
        public static void ServerFreeWorker(string villagerName)
        {
            foreach (Village v in All)
                foreach (Villager w in v._villagers)
                    if (w != null && w.DisplayName == villagerName) w.ServerAssignFarm(null, "");
        }

        /// <summary>
        /// Cada 5 s: reasigna trabajadores al cargar una partida y retira a los de jugadores
        /// que perdieron la amistad de la tribu.
        /// </summary>
        private void ServerCheckWorkers()
        {
            foreach (Villager w in _villagers)
            {
                if (w == null || !w.IsWorker) continue;
                bool farmGone = w.AssignedFarm == null || w.AssignedFarm.IsDestroyed;
                bool lostFriendship = _records.TryGetValue(w.FarmOwnerKey, out TribeRecord rec) && MaxWorkersFor(rec.Attitude) == 0;
                if (farmGone || lostFriendship)
                {
                    if (!farmGone) w.AssignedFarm.ServerSetWorker("");
                    w.ServerAssignFarm(null, "");
                }
            }

            // Chacras cargadas con un trabajador: buscarle a alguien
            foreach (WorldPiece p in WorldPiece.All)
            {
                if (p == null || p.Type != PieceType.Chacra || !p.HasWorker) continue;
                bool assigned = false;
                foreach (Villager w in _villagers) if (w != null && w.AssignedFarm == p) { assigned = true; break; }
                if (assigned) continue;

                Villager pick = null;
                foreach (Villager w in _villagers)
                    if (w != null && !w.IsDead && !w.IsWorker && w.Role != VillagerRole.Curaca && (pick == null || w.DisplayName == p.WorkerName)) pick = w;
                if (pick != null) { pick.ServerAssignFarm(p, ""); p.ServerSetWorker(pick.DisplayName); }
                else p.ServerSetWorker("");
            }
        }

        // ================================================================== Almacén (E)

        public string GetPrompt(PlayerInteractor who)
        {
            if (INTI.World.WorldTerrain.Built && FlatDistance(who.transform.position, FishingSpot) < 2.2f) return "Pescar con red";
            if (FlatDistance(who.transform.position, StoragePoint) > 3f) return "";
            return LocalRecord != null && LocalRecord.Attitude == Attitude.Aliado
                ? "Tomar comida (te la ofrecen)"
                : "Robar comida del almacén";
        }

        public void ServerInteract(PlayerInteractor who)
        {
            if (INTI.World.WorldTerrain.Built && FlatDistance(who.transform.position, FishingSpot) < 3f)
            {
                ServerFish(who);
                return;
            }
            if (FlatDistance(who.transform.position, StoragePoint) > 4f) return;
            PlayerIdentity id = who.GetComponent<PlayerIdentity>();
            TribeRecord r = ServerGetRecord(id);
            if (r == null || who.Inventory == null) return;
            if (!CooldownReady(id.Key + ":almacen", 30f))
            {
                who.Inventory.ServerNotify("El almacén está vacío por ahora");
                return;
            }

            if (r.Attitude == Attitude.Aliado)
            {
                who.Inventory.ServerAdd(ItemDatabase.PescadoAsado, 2);
            }
            else
            {
                who.Inventory.ServerAdd(ItemDatabase.Papa, 2);
                who.Inventory.ServerAdd(ItemDatabase.Pescado, 1);
                r.Change(-15f, 0f);
                r.Remember(DeedKind.Robo, "robaste de nuestro almacén");
                id.ServerAddCruelty(3, "robó del almacén");
            }
            Sync(id);
        }

        /// <summary>Pescar desde el muelle: cada 4 s, a veces sale un pez (y muy rara vez mullu).</summary>
        private void ServerFish(PlayerInteractor who)
        {
            PlayerIdentity id = who.GetComponent<PlayerIdentity>();
            if (id == null || who.Inventory == null) return;
            if (!CooldownReady(id.Key + ":pesca", 4f)) { who.Inventory.ServerNotify("Esperas a que piquen..."); return; }
            float roll = Random.value;
            if (roll < 0.03f) who.Inventory.ServerAdd(ItemDatabase.Mullu, 1);
            else if (roll < 0.5f) who.Inventory.ServerAdd(ItemDatabase.Pescado, 1);
            else who.Inventory.ServerNotify("La red sale vacía");
        }

        private static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ================================================================== Guardado

        public List<TribeSave> ServerExport()
        {
            var list = new List<TribeSave>();
            foreach (TribeRecord r in _records.Values) list.Add(new TribeSave { villageId = villageId, record = r });
            return list;
        }

        public void ServerImport(List<TribeSave> saves)
        {
            if (saves == null) return;
            foreach (TribeSave s in saves)
                if (s != null && s.villageId == villageId && s.record != null && !string.IsNullOrEmpty(s.record.playerKey))
                    _records[s.record.playerKey] = s.record;
        }

        // ================================================================== Aspecto placeholder

        private void BuildLayout()
        {
            if (_built) return;
            _built = true;

            Color reed = new Color(0.72f, 0.6f, 0.38f), adobe = new Color(0.68f, 0.52f, 0.38f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = HutPoint(i);
                Quaternion face = Quaternion.LookRotation(Center - p);   // la puerta mira al centro
                if (Model("Casa_Tallan", p, face, 1f) != null)
                {
                    Collider(p + Vector3.up * 1.1f, face, new Vector3(3.2f, 2.2f, 3.2f));
                    continue;
                }
                Part(PrimitiveType.Cube, p + Vector3.up * 1.1f, face, new Vector3(3.2f, 2.2f, 3.2f), adobe, true);
                Part(PrimitiveType.Cube, p + Vector3.up * 2.5f, face * Quaternion.Euler(0f, 45f, 0f), new Vector3(3.4f, 0.6f, 3.4f), reed, false);
            }

            // Fogón comunal
            if (Model("Pieza_Fogon", Center, Quaternion.identity, 1.35f) != null)
                Collider(Center + Vector3.up * 0.15f, Quaternion.identity, new Vector3(1.6f, 0.3f, 1.6f));
            else
                Part(PrimitiveType.Cylinder, Center + Vector3.up * 0.15f, Quaternion.identity, new Vector3(1.6f, 0.15f, 1.6f), new Color(0.4f, 0.4f, 0.42f), true);
            GameObject fire = Part(PrimitiveType.Sphere, Center + Vector3.up * 0.5f, Quaternion.identity, Vector3.one * 0.6f, new Color(1f, 0.55f, 0.15f), false);
            Light l = fire.AddComponent<Light>();
            l.type = LightType.Point; l.range = 10f; l.color = new Color(1f, 0.6f, 0.3f);
            fire.AddComponent<FireFlicker>();

            // Almacén (collca)
            if (Model("Almacen_Collca", StoragePoint, Quaternion.LookRotation(Center - StoragePoint), 1f) != null)
                Collider(StoragePoint + Vector3.up * 0.8f, Quaternion.identity, new Vector3(1.7f, 1.6f, 1.7f));
            else
                Part(PrimitiveType.Cube, StoragePoint + Vector3.up * 0.6f, Quaternion.identity, new Vector3(1.6f, 1.2f, 1.2f), new Color(0.5f, 0.35f, 0.2f), true);

            // Chacra (papa y camote)
            if (Model("Pieza_Chacra", FieldPoint, Quaternion.identity, 1.7f) != null)
                Model("Pieza_Cultivo", FieldPoint + Vector3.up * 0.2f, Quaternion.identity, 1.7f);
            else
                for (int row = 0; row < 4; row++)
                    Part(PrimitiveType.Cube, FieldPoint + new Vector3(0f, 0.1f, row * 1.2f - 1.8f), Quaternion.identity,
                         new Vector3(5f, 0.2f, 0.5f), new Color(0.35f, 0.5f, 0.2f), false);

            // Zona de pesca: laguna (la hace el terreno), muelle, caballitos de totora, secadero y totorales
            if (!BuildFishingArea())
            {
                Part(PrimitiveType.Cube, FishingPoint + new Vector3(3f, 0.02f, 3f), Quaternion.identity, new Vector3(9f, 0.04f, 6f), new Color(0.2f, 0.45f, 0.6f), false);
                Part(PrimitiveType.Cube, FishingPoint + new Vector3(0.5f, 0.15f, 0.5f), Quaternion.Euler(0f, 45f, 0f), new Vector3(1f, 0.15f, 4f), new Color(0.45f, 0.32f, 0.2f), true);
            }
        }

        // ================================================================== Pesca

        /// <summary>Punta del muelle: aquí pesca el jugador con E.</summary>
        public Vector3 FishingSpot
        {
            get
            {
                Vector3 dir = INTI.World.WorldTerrain.LakeCenterFor(this) - FishingPoint; dir.y = 0f;
                return FishingPoint + dir.normalized * 5.3f;
            }
        }

        private bool BuildFishingArea()
        {
            if (!INTI.World.WorldTerrain.Built || Resources.Load<GameObject>("Models/Pesca/Muelle") == null) return false;
            Vector3 lake = INTI.World.WorldTerrain.LakeCenterFor(this);
            Vector3 dir = lake - FishingPoint; dir.y = 0f; dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Quaternion face = Quaternion.LookRotation(dir);

            // Muelle (se puede caminar encima)
            Vector3 pierBase = FishingPoint + Vector3.down * 0.1f;
            GameObject pier = Model("Pesca/Muelle", pierBase, face, 1f);
            if (pier == null) return false;
            Collider(pierBase + dir * 3f + Vector3.up * 0.2f, face, new Vector3(1.3f, 0.12f, 6f));

            // Caballitos de totora varados en la orilla
            Model("Pesca/Caballito_Totora", Ground(FishingPoint - side * 2.2f - dir * 0.8f) + Vector3.up * 0.05f, face * Quaternion.Euler(0f, 15f, 0f), 1f);
            Model("Pesca/Caballito_Totora", Ground(FishingPoint - side * 3.4f - dir * 1.2f) + Vector3.up * 0.05f, face * Quaternion.Euler(0f, -10f, 0f), 1f);
            // Secadero de pescado
            Model("Pesca/Secadero", Ground(FishingPoint + side * 3f - dir * 2.5f), face, 1f);
            Collider(Ground(FishingPoint + side * 3f - dir * 2.5f) + Vector3.up * 0.8f, face, new Vector3(2.4f, 1.6f, 0.3f));

            // Totorales alrededor de la laguna (no frente al muelle)
            float baseAngle = Mathf.Atan2(-dir.z, -dir.x);   // ángulo del muelle visto desde el centro de la laguna
            for (int i = 0; i < 9; i++)
            {
                float a = baseAngle + Mathf.Deg2Rad * (45f + i * 30f);
                float r = INTI.World.WorldTerrain.LakeRadius * (0.8f + 0.12f * ((i * 37) % 3));
                Vector3 p = lake + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                Model(i % 2 == 0 ? "Pesca/Totora_A" : "Pesca/Totora_B", Ground(p), Quaternion.Euler(0f, i * 47f, 0f), 0.9f + (i % 3) * 0.15f);
            }
            return true;
        }

        private static Vector3 Ground(Vector3 p)
        {
            if (INTI.World.WorldTerrain.Built) p.y = INTI.World.WorldTerrain.HeightAt(p.x, p.z);
            return p;
        }

        /// <summary>Modelo de Blender (Resources/Models/Edificios). Devuelve null si no existe.</summary>
        private GameObject Model(string name, Vector3 worldPos, Quaternion rot, float scale)
        {
            GameObject prefab = Resources.Load<GameObject>(name.StartsWith("Pesca/") ? "Models/" + name : "Models/Edificios/" + name);
            if (prefab == null) return null;
            GameObject go = Instantiate(prefab, worldPos, rot, transform);
            go.name = name;
            go.transform.localScale = Vector3.one * scale;
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            return go;
        }

        private void Collider(Vector3 worldPos, Quaternion rot, Vector3 size)
        {
            var go = new GameObject("Colision");
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(worldPos, rot);
            go.AddComponent<BoxCollider>().size = size;
        }

        private GameObject Part(PrimitiveType type, Vector3 worldPos, Quaternion rot, Vector3 scale, Color color, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(transform, true);
            go.transform.SetPositionAndRotation(worldPos, rot);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material.color = color;
            if (!keepCollider) Destroy(go.GetComponent<Collider>());
            return go;
        }

        // ================================================================== Panel de relación (jugador local)

        private GUIStyle _style;

        private void OnGUI()
        {
            GUI.skin = INTI.UI.IntiUI.Skin;
            if (INTI.Tribe.DialogueUI.IsOpen) return;
            if (!base.IsClientInitialized || LocalRecord == null) return;
            Transform me = LocalPlayer();
            if (me == null || Vector3.Distance(me.position, Center) > radius + 25f) return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = true };
                _style.normal.textColor = Color.white;
            }

            TribeRecord r = LocalRecord;
            Attitude a = r.Attitude;
            string col = ColorUtility.ToHtmlStringRGB(Attitudes.Color(a));
            string text =
                $"<b>{displayName}</b> · {leaderName}\n" +
                $"Actitud: <color=#{col}><b>{Attitudes.Name(a)}</b></color>   Confianza {r.trust:0}   Temor {r.fear:0}\n" +
                $"Idioma: {Language.LevelName(r.LanguageLevel)} ({r.languageXp} pts)   Ayni: {(r.ayniBalance >= 0 ? "+" : "")}{r.ayniBalance}\n";
            if (!string.IsNullOrEmpty(LocalFavorText))
                text += $"Favor: {LocalFavorText}{(LocalFavorReady ? "  (listo para entregar)" : "")}\n";
            if (r.memory.Count > 0)
            {
                text += "Recuerdan que:\n";
                for (int i = r.memory.Count - 1; i >= Mathf.Max(0, r.memory.Count - 3); i--) text += "  • " + r.memory[i].text + "\n";
            }

            // Que no tape la barra rápida (arriba al centro)
            float hotbarLeft = (Screen.width - (5 * 54f + 4 * 8f)) * 0.5f - 14f;
            Rect box = new Rect(240f, 10f, Mathf.Clamp(hotbarLeft - 250f, 260f, 420f), 160f);
            GUI.Box(box, "");
            GUI.Label(new Rect(box.x + 8, box.y + 6, box.width - 16, box.height - 10), text, _style);
        }

        public static Transform LocalPlayer()
        {
            var cm = InstanceFinder.ClientManager;
            if (cm == null || !cm.Started || cm.Connection == null || cm.Connection.FirstObject == null) return null;
            return cm.Connection.FirstObject.transform;
        }
    }
}
