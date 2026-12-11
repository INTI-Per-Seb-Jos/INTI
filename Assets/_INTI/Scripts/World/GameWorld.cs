using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using FishNet.Object;
using INTI.Combat;
using INTI.Items;
using INTI.Enemies;
using INTI.Player;
using INTI.Tools;
using INTI.Tribe;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace INTI.World
{
    /// <summary>
    /// Sprints 7-10: el "mundo" de la partida. Va en un objeto de escena con NetworkObject.
    ///  - Hace aparecer árboles, rocas y plantas al iniciar.
    ///  - Crea las piezas construidas y las tumbas.
    ///  - Guarda y carga la partida. Solo el anfitrión guarda: el mundo y el progreso
    ///    de cada jugador (inventario, cama, posición), identificado por su SteamID.
    ///
    /// La partida se guarda al dormir en una cama, cada 5 minutos, al desconectar el host y al cerrar el juego.
    /// Archivo: [persistentDataPath]/saves/inti_mundo.json
    /// </summary>
    public class GameWorld : NetworkBehaviour
    {
        public static GameWorld Instance { get; private set; }

        [Header("Prefabs (con NetworkObject)")]
        [SerializeField] private NetworkObject worldPiecePrefab;
        [SerializeField] private NetworkObject resourceNodePrefab;

        [Header("Recursos al iniciar")]
        [SerializeField] private Vector2 areaSize = new Vector2(45f, 45f);
        [Tooltip("Zona libre alrededor del centro (donde aparecen los jugadores).")]
        [SerializeField] private float clearRadius = 6f;
        [SerializeField] private int trees = 25;
        [SerializeField] private int rocks = 15;
        [SerializeField] private int plants = 30;

        [Header("Mundo grande (terreno generado)")]
        [Tooltip("Crea un terreno de colinas en vez del Plane de la escena.")]
        [SerializeField] private bool bigWorld = true;
        [SerializeField] private float worldSize = 240f;
        [SerializeField] private int worldSeed = 1532;
        [Tooltip("Radio plano alrededor del inicio (muñeco, spawner, etc.).")]
        [SerializeField] private float flatCenterRadius = 40f;
        [SerializeField] private int bigTrees = 260;
        [SerializeField] private int bigRocks = 110;
        [SerializeField] private int bigPlants = 170;

        [Header("Día y noche (Sprint 11)")]
        [Tooltip("Minutos reales que dura un día completo.")]
        [SerializeField] private float dayLengthMinutes = 20f;
        [SerializeField] private float startHour = 8f;

        [Header("Asaltos nocturnos (Sprint 16)")]
        [Tooltip("Prefab del caníbal. Si está vacío no hay asaltos.")]
        [SerializeField] private NetworkObject canibalPrefab;
        [SerializeField] private bool raidsEnabled = true;
        [SerializeField] private float raidStartHour = 21f;
        [SerializeField] private int raidersFirstNight = 2;
        [SerializeField] private int extraRaidersPerDay = 1;
        [SerializeField] private int maxRaidersPerWave = 8;
        [SerializeField] private int wavesPerNight = 3;
        [SerializeField] private float secondsBetweenWaves = 60f;
        [SerializeField] private float spawnDistance = 24f;

        [Header("Guardado")]
        [SerializeField] private string saveFileName = "inti_mundo.json";
        [SerializeField] private float autosaveMinutes = 5f;

        // Progreso de jugadores por clave (SteamID), incluso de los que no están conectados
        private readonly Dictionary<string, PlayerSave> _players = new Dictionary<string, PlayerSave>();

        // Relaciones con las tribus cargadas del archivo (se entregan a cada aldea al iniciar)
        private List<TribeSave> _loadedTribes = new List<TribeSave>();

        // ---------- Reloj del mundo
        private readonly SyncVar<float> _hour = new SyncVar<float>(8f);
        private Light _sun;

        /// <summary>Hora del día (0-24), igual para todos.</summary>
        // La hora corre en cada PC; el servidor solo la corrige una vez por segundo (Sprint 21)
        private float _localHour = 8f;
        private float _nextHourSync;
        public float Hour => _localHour;

        private void OnHourChanged(float prev, float next, bool asServer)
        {
            if (!asServer) _localHour = next;
        }

        private void ServerSetHourValue(float h)
        {
            _localHour = Mathf.Repeat(h, 24f);
            _hour.Value = _localHour;
        }
        public bool IsNight => Hour < 6f || Hour >= 20f;
        public int Day { get; private set; } = 1;

        // Asaltos (servidor)
        private int _lastRaidDay;
        private bool _raidActive;
        private readonly List<EnemyAI> _raiders = new List<EnemyAI>();
        private Coroutine _raidRoutine;
        public bool RaidActive => _raidActive;

        public string SavePath => Path.Combine(Application.persistentDataPath, "saves", saveFileName);

        // ---------- Nueva partida / continuar (menú de inicio)
        private static string DefaultSavePath => Path.Combine(Application.persistentDataPath, "saves", "inti_mundo.json");

        /// <summary>¿Hay una partida guardada para continuar?</summary>
        public static bool SaveExists() => File.Exists(DefaultSavePath);

        /// <summary>
        /// Lo marca el botón "Nueva partida" antes de ser anfitrión. La partida anterior NO se borra:
        /// se mueve a saves/respaldo_[fecha].json por si quieres recuperarla.
        /// </summary>
        public static bool StartFresh { get; set; }

        private void Awake()
        {
            Instance = this;
            _hour.OnChange += OnHourChanged;

            if (bigWorld)
            {
                // El Plane viejo se apaga; su material sirve de base para el terreno
                Material template = null;
                GameObject plane = GameObject.Find("Plane");
                if (plane != null)
                {
                    Renderer r = plane.GetComponent<Renderer>();
                    if (r != null) template = r.sharedMaterial;
                    plane.SetActive(false);
                }
                WorldTerrain.Build(transform.parent, worldSize, worldSeed, flatCenterRadius, template);
                WorldDecor.Build(transform.parent, worldSeed, template);   // pasto, flores, piedritas, arbustos
                WildlifeSystem.Create(transform.parent);                     // conejos y venados para cazar
                areaSize = new Vector2(worldSize - 70f, worldSize - 70f);
                trees = bigTrees; rocks = bigRocks; plants = bigPlants;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Instance = this;
            ServerSetHourValue(startHour);
            SpawnResources();
            WildlifeSystem.Instance?.ServerStart(worldSeed);
            if (StartFresh)
            {
                StartFresh = false;
                BackupAndClearSave();
            }
            else
            {
                ServerLoad();
            }
            StartCoroutine(Autosave());
        }

        // No se guarda en OnStopServer: en ese momento FishNet ya está borrando los objetos
        // y se podría sobrescribir la partida con un mundo vacío. Se guarda antes de desconectar
        // (botones "Desconectar" / "Salir del lobby") y al cerrar el juego.

        private void OnApplicationQuit()
        {
            // Si FishNet ya apagó el servidor, los objetos están reiniciados (inventarios vacíos,
            // piezas en 0,0,0): guardar ahora borraría la partida buena.
            var sm = FishNet.InstanceFinder.ServerManager;
            if (base.IsServerInitialized && sm != null && sm.Started) ServerSave();
        }

        // ------------------------------------------------------------------ Fauna (WildlifeSystem)

        /// <summary>Solo servidor: posiciones de todos los animales a todos los jugadores.</summary>
        public void ServerSendAnimals(byte[] data)
        {
            if (base.IsServerInitialized) ObserversAnimals(data);
        }

        [ObserversRpc]
        private void ObserversAnimals(byte[] data) => WildlifeSystem.Instance?.ClientSnapshot(data);

        public void ServerSendAnimalHit(byte index)
        {
            if (base.IsServerInitialized) ObserversAnimalHit(index);
        }

        [ObserversRpc]
        private void ObserversAnimalHit(byte index) => WildlifeSystem.Instance?.ClientHit(index);

        // ------------------------------------------------------------------ Día y noche

        private void Update()
        {
            float hoursPerSecond = 24f / Mathf.Max(0.1f, dayLengthMinutes * 60f);
            float h = _localHour + hoursPerSecond * Time.deltaTime;
            if (h >= 24f) { h -= 24f; if (base.IsServerInitialized) Day++; }
            _localHour = h;

            if (base.IsServerInitialized)
            {
                if (Time.time >= _nextHourSync)
                {
                    _nextHourSync = Time.time + 1f;
                    _hour.Value = _localHour;
                }
                ServerRaidTick();
            }
            UpdateSun();
        }

        private void UpdateSun()
        {
            if (_sun == null)
            {
                _sun = RenderSettings.sun;
                if (_sun == null)
                    foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (l.type == LightType.Directional) { _sun = l; break; }
                if (_sun == null) return;
            }

            float h = Hour;
            // 6:00 amanece (0°), 12:00 mediodía (90°), 18:00 atardece (180°)
            float angle = (h - 6f) / 12f * 180f;
            _sun.transform.rotation = Quaternion.Euler(angle, -30f, 0f);

            float daylight = Mathf.Clamp01(Mathf.Sin((h - 6f) / 12f * Mathf.PI));   // 0 de noche, 1 a mediodía
            _sun.intensity = Mathf.Lerp(0.05f, 1.2f, daylight);
            Color warm = new Color(1f, 0.65f, 0.4f), noon = new Color(1f, 0.96f, 0.88f);
            _sun.color = Color.Lerp(warm, noon, daylight);
            RenderSettings.ambientIntensity = Mathf.Lerp(0.25f, 1f, daylight);
        }

        // ------------------------------------------------------------------ Asaltos nocturnos (Sprint 16)

        private void ServerRaidTick()
        {
            if (!raidsEnabled || canibalPrefab == null) return;

            bool raidTime = Hour >= raidStartHour || Hour < 5.5f;
            if (!_raidActive && raidTime && Hour >= raidStartHour && _lastRaidDay != Day) ServerStartRaid();
            if (_raidActive && !raidTime) ServerEndRaid();
        }

        /// <summary>Servidor: empieza un asalto ahora (también lo usa el panel de pruebas).</summary>
        public void ServerStartRaid()
        {
            if (!base.IsServerInitialized || canibalPrefab == null || _raidActive) return;
            _raidActive = true;
            _lastRaidDay = Day;

            // Objetivo: la aldea o la base de un jugador (su cama), al azar
            var targets = new List<(Vector3 pos, string name)>();
            foreach (Village v in Village.All) targets.Add((v.Center, v.DisplayName));
            foreach (WorldPiece p in FindObjectsByType<WorldPiece>(FindObjectsSortMode.None))
                if (p.Type == PieceType.Cama && !p.IsDestroyed) targets.Add((p.transform.position, "una base"));
            if (targets.Count == 0) targets.Add((transform.position, "el campamento"));

            var target = targets[UnityEngine.Random.Range(0, targets.Count)];
            ServerNotifyAll($"¡Los caníbales atacan {target.name}!");
            PlaytestLog.Event($"ASALTO noche {Day}: atacan {target.name}");
            _raidRoutine = StartCoroutine(RaidWaves(target.pos));
        }

        private IEnumerator RaidWaves(Vector3 target)
        {
            for (int wave = 0; wave < wavesPerNight && _raidActive; wave++)
            {
                int count = Mathf.Clamp(raidersFirstNight + (Day - 1) * extraRaidersPerDay, 1, maxRaidersPerWave);
                float baseAngle = UnityEngine.Random.Range(0f, 360f);
                for (int i = 0; i < count; i++)
                {
                    Vector3 pos = RaidSpawnPoint(target, baseAngle + UnityEngine.Random.Range(-35f, 35f));
                    NetworkObject nob = Instantiate(canibalPrefab, pos, Quaternion.LookRotation(target - pos));
                    base.ServerManager.Spawn(nob);
                    EnemyAI ai = nob.GetComponent<EnemyAI>();
                    if (ai != null) { ai.ServerStartRaid(target); _raiders.Add(ai); }
                }
                yield return new WaitForSeconds(secondsBetweenWaves);
            }
        }

        private Vector3 RaidSpawnPoint(Vector3 target, float angle)
        {
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Vector3 p = target + dir * spawnDistance;
            // Dentro del mapa
            p.x = Mathf.Clamp(p.x, transform.position.x - areaSize.x * 0.5f, transform.position.x + areaSize.x * 0.5f);
            p.z = Mathf.Clamp(p.z, transform.position.z - areaSize.y * 0.5f, transform.position.z + areaSize.y * 0.5f);
            if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
                p.y = hit.point.y + 1f;
            else
                p.y = target.y + 1f;
            return p;
        }

        public void ServerEndRaid()
        {
            if (!_raidActive) return;
            _raidActive = false;
            if (_raidRoutine != null) { StopCoroutine(_raidRoutine); _raidRoutine = null; }
            int left = 0;
            foreach (EnemyAI e in _raiders)
                if (e != null && !e.IsDead) { e.ServerRetreat(); left++; }
            _raiders.Clear();
            ServerNotifyAll("Amanece. Los caníbales se retiran.");
            PlaytestLog.Event($"Fin del asalto (se retiraron {left})");
        }

        public void ServerNotifyAll(string text)
        {
            foreach (PlayerIdentity id in PlayerIdentity.All)
                id.GetComponent<PlayerInventory>()?.ServerNotify(text);
        }

        /// <summary>Servidor: cambiar la hora (panel de pruebas).</summary>
        public void ServerSetHour(float hour)
        {
            if (!base.IsServerInitialized) return;
            ServerSetHourValue(hour);
            if (_raidActive && hour >= 5.5f && hour < raidStartHour) ServerEndRaid();
        }

        // ------------------------------------------------------------------ Opiniones del playtest (Sprint 18)

        public void SubmitFeedback(string text) => ServerFeedback(text);

        [ServerRpc(RequireOwnership = false)]
        private void ServerFeedback(string text, FishNet.Connection.NetworkConnection conn = null)
        {
            string who = conn != null && conn.FirstObject != null
                ? conn.FirstObject.GetComponent<PlayerIdentity>()?.DisplayName ?? "?" : "?";
            PlaytestLog.Feedback(who, text);
        }

        // ------------------------------------------------------------------ Aparecer cosas

        private void SpawnResources()
        {
            if (resourceNodePrefab == null)
            {
                Debug.LogError("[GameWorld] Falta asignar el prefab ResourceNode.", this);
                return;
            }
            SpawnMany(ResourceKind.Arbol, trees);
            SpawnMany(ResourceKind.Roca, rocks);
            SpawnMany(ResourceKind.Planta, plants);
        }

        private void SpawnMany(ResourceKind kind, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = RandomPointInArea();
                // Mundo grande: los árboles se juntan en bosques
                if (bigWorld && kind == ResourceKind.Arbol)
                    for (int t = 0; t < 8 && WorldTerrain.ForestDensity(pos.x, pos.z) < 0.5f && UnityEngine.Random.value > 0.25f; t++)
                        pos = RandomPointInArea();
                // Apoyarlo sobre el suelo
                if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
                    pos.y = hit.point.y;

                NetworkObject nob = Instantiate(resourceNodePrefab, pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                nob.GetComponent<ResourceNode>().ServerSetup(kind);
                base.ServerManager.Spawn(nob);
            }
        }

        private Vector3 RandomPointInArea()
        {
            for (int tries = 0; tries < 20; tries++)
            {
                Vector3 p = transform.position + new Vector3(
                    UnityEngine.Random.Range(-areaSize.x * 0.5f, areaSize.x * 0.5f), 0f,
                    UnityEngine.Random.Range(-areaSize.y * 0.5f, areaSize.y * 0.5f));
                if (new Vector2(p.x - transform.position.x, p.z - transform.position.z).magnitude < clearRadius) continue;
                if (bigWorld && WorldTerrain.Built && !WorldTerrain.IsPlayable(p.x, p.z)) continue;
                bool nearVillage = false;
                foreach (Village v in Village.All)
                    if (Vector3.Distance(new Vector3(p.x, v.transform.position.y, p.z), v.transform.position) < v.Radius + 3f) nearVillage = true;
                if (!nearVillage) return p;
            }
            return transform.position + Vector3.forward * clearRadius;
        }

        public WorldPiece ServerSpawnPiece(PieceType type, Vector3 position, Quaternion rotation,
                                           List<ItemSlot> items = null, string label = "")
        {
            if (!base.IsServerInitialized || worldPiecePrefab == null)
            {
                if (worldPiecePrefab == null) Debug.LogError("[GameWorld] Falta asignar el prefab WorldPiece.", this);
                return null;
            }
            NetworkObject nob = Instantiate(worldPiecePrefab, position, rotation);
            WorldPiece piece = nob.GetComponent<WorldPiece>();
            piece.ServerSetup(type, items, label);
            base.ServerManager.Spawn(nob);
            return piece;
        }

        /// <summary>Al morir: deja una tumba con todo lo que llevaba el jugador.</summary>
        public void ServerSpawnGrave(Vector3 position, List<ItemSlot> items, string playerName)
        {
            if (items == null || items.Count == 0) return;
            position = GroundBelow(position);
            ServerSpawnPiece(PieceType.Tumba, position, Quaternion.identity, items, playerName);
        }

        /// <summary>
        /// El suelo debajo de un punto, ignorando personajes (el propio jugador muerto, aldeanos,
        /// caníbales) y cosas pequeñas. Antes la tumba chocaba con la cápsula del jugador y quedaba en el aire.
        /// </summary>
        public static Vector3 GroundBelow(Vector3 position)
        {
            RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 3f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 result = position;
            bool found = false;
            foreach (RaycastHit h in hits)
            {
                Collider c = h.collider;
                if (c is CharacterController || c.GetComponentInParent<Health>() != null) continue;
                if (c.GetComponentInParent<ResourceNode>() != null) continue;
                WorldPiece wp = c.GetComponentInParent<WorldPiece>();
                if (wp != null && wp.Type != PieceType.Piso) continue;   // techos, paredes, camas...
                if (h.distance < best) { best = h.distance; result = h.point; found = true; }
            }
            if (!found && WorldTerrain.Built) result.y = WorldTerrain.HeightAt(position.x, position.z);
            return result;
        }

        // ------------------------------------------------------------------ Jugadores

        /// <summary>Un jugador se identificó: si tiene progreso guardado, se le devuelve.</summary>
        /// <summary>Para aldeas que inician después de cargar la partida.</summary>
        public List<TribeSave> LoadedTribes => _loadedTribes;

        public void ServerOnPlayerJoined(PlayerIdentity id)
        {
            // Sin partida guardada: repartir alrededor del inicio (hasta 8 jugadores sin chocar)
            if (!_players.ContainsKey(id.Key))
            {
                PlayerRespawn rs = id.GetComponent<PlayerRespawn>();
                int n = PlayerIdentity.All.IndexOf(id);
                if (rs != null && n > 0)
                    rs.ServerTeleport(rs.SpawnPoint + Quaternion.Euler(0f, n * 45f, 0f) * Vector3.forward * 2.5f);
            }
            PlaytestLog.Event($"Se unió {id.DisplayName}");
            foreach (Village v in Village.All) v.ServerOnPlayerJoined(id);

            if (!_players.TryGetValue(id.Key, out PlayerSave save))
            {
                GiveStarterAmulet(id);
                return;
            }

            id.GetComponent<PlayerInventory>()?.ServerLoad(save.inventory);
            PlayerRespawn respawn = id.GetComponent<PlayerRespawn>();
            if (respawn != null)
            {
                if (save.hasSpawn) respawn.ServerSetSpawn(save.spawn);
                // Si se guardó cayendo al vacío, aparece en su cama / inicio
                respawn.ServerTeleport(save.position.y > -5f ? save.position : respawn.SpawnPoint);
            }
            id.ServerLoadCruelty(save.cruelty);
            INTI.Magic.PlayerMagic magic = id.GetComponent<INTI.Magic.PlayerMagic>();
            if (magic != null && save.hasMagic) magic.ServerLoad(save.ultimate, save.slot1, save.slot2, save.affinity);
            // También repara partidas que se guardaron vacías por el error de cierre
            bool brokenSave = save.ultimate == INTI.Magic.SpellDatabase.None
                              && (save.inventory == null || save.inventory.TrueForAll(sl => sl.IsEmpty));
            if (!save.starterGiven || brokenSave) GiveStarterAmulet(id);
            // Partidas de antes de que la espada fuera un objeto: se la damos una vez
            PlayerInventory invS = id.GetComponent<PlayerInventory>();
            if (!save.swordGiven && invS != null && !invS.Has(ItemDatabase.Espada, 1)) invS.ServerAdd(ItemDatabase.Espada, 1, notify: false);
            id.GetComponent<PlayerInventory>()?.ServerNotify("Progreso cargado");
        }

        /// <summary>
        /// DECISIÓN PROVISIONAL: todo jugador empieza con un crucifijo (fe católica) y un set básico,
        /// para poder probar la magia desde el inicio. Los amuletos andinos se consiguen con las tribus.
        /// </summary>
        private static void GiveStarterAmulet(PlayerIdentity id)
        {
            PlayerInventory inv = id.GetComponent<PlayerInventory>();
            if (inv != null && !inv.Has(ItemDatabase.Espada, 1)) inv.ServerAdd(ItemDatabase.Espada, 1, notify: false);   // casilla 1 de la barra
            if (inv != null && !inv.Has(ItemDatabase.Crucifijo, 1)) inv.ServerAdd(ItemDatabase.Crucifijo, 1, notify: false);
            INTI.Magic.PlayerMagic magic = id.GetComponent<INTI.Magic.PlayerMagic>();
            if (magic != null && magic.Ultimate == INTI.Magic.SpellDatabase.None)
                magic.ServerLoad(9, 0, 3, null); // ¡Santiago! · Oración · Fe inquebrantable
        }

        /// <summary>Un cliente pide guardar desde su menú de pausa.</summary>
        [ServerRpc(RequireOwnership = false)]
        public void RequestSave()
        {
            ServerSave();
            ServerNotifyAll("El anfitrión guardó la partida");
        }

        /// <summary>Guarda en memoria el estado de un jugador (al salir o al guardar).</summary>
        public void ServerCapturePlayer(PlayerIdentity id)
        {
            if (id == null || string.IsNullOrEmpty(id.Key)) return;

            // Al apagarse la red, FishNet reinicia los objetos (inventario vacío, set de magias en blanco).
            // Si eso pasa, se conserva la última copia buena en vez de guardarla vacía.
            INTI.Magic.PlayerMagic m0 = id.GetComponent<INTI.Magic.PlayerMagic>();
            if (m0 != null && m0.Ultimate == INTI.Magic.SpellDatabase.None
                && _players.TryGetValue(id.Key, out PlayerSave previous) && previous.hasMagic && previous.ultimate != INTI.Magic.SpellDatabase.None)
                return;

            PlayerInventory inv = id.GetComponent<PlayerInventory>();
            PlayerRespawn respawn = id.GetComponent<PlayerRespawn>();

            _players[id.Key] = new PlayerSave
            {
                key = id.Key,
                name = id.DisplayName,
                position = id.transform.position.y > -5f ? id.transform.position
                         : (respawn != null ? respawn.SpawnPoint : new Vector3(0f, 1f, 0f)),
                hasSpawn = respawn != null && respawn.HasCustomSpawn,
                spawn = respawn != null ? respawn.SpawnPoint : Vector3.zero,
                inventory = inv != null ? inv.Snapshot() : new List<ItemSlot>(),
                cruelty = id.Cruelty,
                starterGiven = true,
                swordGiven = true,
            };
            INTI.Magic.PlayerMagic magic = id.GetComponent<INTI.Magic.PlayerMagic>();
            if (magic != null)
            {
                PlayerSave ps = _players[id.Key];
                ps.hasMagic = true;
                ps.ultimate = magic.Ultimate; ps.slot1 = magic.Slot1; ps.slot2 = magic.Slot2;
                ps.affinity = magic.AffinitySnapshot();
            }
        }

        // ------------------------------------------------------------------ Guardar / cargar

        private IEnumerator Autosave()
        {
            var wait = new WaitForSeconds(Mathf.Max(1f, autosaveMinutes) * 60f);
            while (true)
            {
                yield return wait;
                ServerSave();
            }
        }

        public void ServerSave()
        {
            if (!base.IsServerInitialized) return;

            // La clave solo existe en el servidor, así que esto filtra a los jugadores reales
            foreach (PlayerIdentity id in FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(id.Key)) ServerCapturePlayer(id);

            var data = new SaveData { savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            foreach (WorldPiece p in FindObjectsByType<WorldPiece>(FindObjectsSortMode.None))
            {
                // La pieza suelta en la escena (molde) no es una construcción del jugador
                if (p.NetworkObject == null || p.NetworkObject.IsSceneObject) continue;
                data.pieces.Add(new PieceSave
                {
                    type = (byte)p.Type,
                    position = p.transform.position,
                    rotationY = p.transform.eulerAngles.y,
                    label = p.Label,
                    items = new List<ItemSlot>(p.StoredItems),
                    crop = p.Crop,
                    growth = p.Growth,
                    stored = p.StoredHarvest,
                    worker = p.WorkerName,
                });
            }
            data.players.AddRange(_players.Values);
            data.hour = Hour;
            foreach (Village v in Village.All) data.tribes.AddRange(v.ServerExport());

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
                File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
                Debug.Log($"[GameWorld] Partida guardada: {data.pieces.Count} piezas, {data.players.Count} jugadores → {SavePath}");
            }
            catch (Exception e)
            {
                Debug.LogError("[GameWorld] No se pudo guardar: " + e.Message);
            }
        }

        private void BackupAndClearSave()
        {
            _players.Clear();
            if (!File.Exists(SavePath)) return;
            try
            {
                string backup = Path.Combine(Path.GetDirectoryName(SavePath), $"respaldo_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json");
                File.Move(SavePath, backup);
                Debug.Log("[GameWorld] Nueva partida. La anterior quedó en " + backup);
                PlaytestLog.Event("Nueva partida (respaldo: " + Path.GetFileName(backup) + ")");
            }
            catch (Exception e) { Debug.LogError("[GameWorld] No se pudo respaldar la partida: " + e.Message); }
        }

        private void ServerLoad()
        {
            if (!File.Exists(SavePath)) return;
            SaveData data;
            try { data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath)); }
            catch (Exception e) { Debug.LogError("[GameWorld] Partida dañada, se ignora: " + e.Message); return; }
            if (data == null) return;

            foreach (PieceSave p in data.pieces)
            {
                if (p.type == (byte)PieceType.Piso && p.position == Vector3.zero) continue; // basura de versiones anteriores
                WorldPiece piece = ServerSpawnPiece((PieceType)p.type, p.position, Quaternion.Euler(0f, p.rotationY, 0f), p.items, p.label);
                if (piece != null && piece.Type == PieceType.Chacra) piece.ServerSetFarmState(p.crop, p.growth, p.stored, p.worker);
            }

            _players.Clear();
            foreach (PlayerSave ps in data.players)
                if (!string.IsNullOrEmpty(ps.key)) _players[ps.key] = ps;

            if (data.hour > 0f) ServerSetHourValue(data.hour);
            _loadedTribes = data.tribes ?? new List<TribeSave>();
            foreach (Village v in Village.All) v.ServerImport(_loadedTribes);

            Debug.Log($"[GameWorld] Partida cargada ({data.savedAt}): {data.pieces.Count} piezas, {data.players.Count} jugadores.");
        }

        // ------------------------------------------------------------------ Formato del archivo

        [Serializable]
        private class SaveData
        {
            public int version = 1;
            public string savedAt;
            public List<PieceSave> pieces = new List<PieceSave>();
            public List<PlayerSave> players = new List<PlayerSave>();
            public float hour;
            public List<TribeSave> tribes = new List<TribeSave>();
        }

        [Serializable]
        private class PieceSave
        {
            public byte type;
            public Vector3 position;
            public float rotationY;
            public string label;
            public List<ItemSlot> items = new List<ItemSlot>();
            public ushort crop;
            public float growth;
            public int stored;
            public string worker;
        }

        [Serializable]
        public class PlayerSave
        {
            public string key;
            public string name;
            public Vector3 position;
            public bool hasSpawn;
            public Vector3 spawn;
            public List<ItemSlot> inventory = new List<ItemSlot>();
            // GDD 0.3
            public int cruelty;
            public bool starterGiven;
            public bool swordGiven;
            public bool hasMagic;
            public byte ultimate = 255, slot1 = 255, slot2 = 255;
            public int[] affinity = new int[4];
        }
    }
}
