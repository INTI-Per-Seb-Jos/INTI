using System.Collections.Generic;
using INTI.Items;
using INTI.Player;
using UnityEngine;

namespace INTI.World
{
    /// <summary>
    /// Fauna para cazar: conejos y venados que pasean, huyen de los jugadores y dan carne.
    /// - El servidor (anfitrión) decide dónde está cada animal y su vida.
    /// - Manda la posición de todos unas 8 veces por segundo (por GameWorld); cada PC dibuja
    ///   su propia copia con el modelo y las animaciones de Blender (Resources/Models/Animales).
    /// - Sin prefabs ni configuración: GameWorld lo crea solo.
    /// </summary>
    public class WildlifeSystem : MonoBehaviour
    {
        public static WildlifeSystem Instance { get; private set; }

        private class Species
        {
            public string Name, Model;
            public float MaxHp, Walk, Run, FleeRadius, HitRadius, Scale, WalkClip, RunClip, RunThreshold;
            public int Meat, Count;
        }

        private static readonly Species[] Kinds =
        {
            new Species { Name = "conejo", Model = "Models/Animales/Conejo", MaxHp = 10f, Walk = 1.1f, Run = 6.5f,
                          FleeRadius = 6f, HitRadius = 0.35f, Scale = 1.3f, Meat = 1, Count = 18,
                          WalkClip = 1.1f, RunClip = 6f, RunThreshold = 3f },
            new Species { Name = "venado", Model = "Models/Animales/Venado", MaxHp = 45f, Walk = 1.4f, Run = 8.5f,
                          FleeRadius = 13f, HitRadius = 0.8f, Scale = 1f, Meat = 3, Count = 7,
                          WalkClip = 1.5f, RunClip = 8.5f, RunThreshold = 4f },
        };

        private const byte Wander = 0, Rest = 1, Flee = 2;
        private const float SendInterval = 0.125f;
        private const float RespawnSeconds = 90f;

        private class Animal
        {
            public byte Kind, State;
            public Vector3 Pos, Home, Target;
            public float Yaw, Hp, StateUntil, RespawnAt, LastHit;
            public bool Alive;
            public int LastHitBy;
            public Vector3 FleeFrom;
        }

        private readonly List<Animal> _animals = new List<Animal>();
        private System.Random _rng;
        private bool _server;
        private float _nextSend;

        // ------------------------------------------------------------------ Vista (cada PC)

        private class View
        {
            public GameObject Go;
            public CharacterAnimation Anim;
            public byte Kind;
            public Vector3 Target;
            public float Yaw;
            public bool Alive;
            public float HideAt;
            public float FlashUntil;
        }

        private readonly Dictionary<int, View> _views = new Dictionary<int, View>();

        public static void Create(Transform parent)
        {
            if (Instance != null) return;
            var go = new GameObject("Fauna");
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<WildlifeSystem>();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ================================================================== Servidor

        public void ServerStart(int seed)
        {
            _server = true;
            _rng = new System.Random(seed * 31 + 7);
            _animals.Clear();
            for (byte k = 0; k < Kinds.Length; k++)
                for (int i = 0; i < Kinds[k].Count; i++)
                {
                    var a = new Animal { Kind = k };
                    Respawn(a);
                    _animals.Add(a);
                }
        }

        public void ServerStop()
        {
            _server = false;
        }

        private float Rand(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

        private static bool GoodSpot(float x, float z)
        {
            if (!WorldTerrain.Built) return Mathf.Abs(x) < 60f && Mathf.Abs(z) < 60f;
            if (!WorldTerrain.IsPlayable(x, z)) return false;
            if (WorldTerrain.LakeAmount(x, z) > 0.02f) return false;
            return WorldTerrain.HeightAt(x, z) < 7f;
        }

        private static float Ground(float x, float z) => WorldTerrain.Built ? WorldTerrain.HeightAt(x, z) : 0f;

        private void Respawn(Animal a)
        {
            float half = (WorldTerrain.Built ? WorldTerrain.Size : 120f) * 0.5f;
            for (int tries = 0; tries < 60; tries++)
            {
                float x = Rand(-half, half), z = Rand(-half, half);
                if (!GoodSpot(x, z)) continue;
                if (new Vector2(x, z).magnitude < 25f) continue;                  // lejos del centro (zona de inicio)
                if (NearestPlayer(new Vector3(x, 0f, z), out float d) != null && d < 35f) continue;
                a.Pos = new Vector3(x, Ground(x, z), z);
                break;
            }
            a.Home = a.Pos;
            a.Hp = Kinds[a.Kind].MaxHp;
            a.Alive = true;
            a.State = Rest;
            a.StateUntil = Time.time + Rand(1f, 4f);
            a.Yaw = Rand(0f, 360f);
        }

        private static Transform NearestPlayer(Vector3 pos, out float dist)
        {
            dist = float.MaxValue;
            Transform best = null;
            foreach (PlayerIdentity p in PlayerIdentity.All)
            {
                if (p == null) continue;
                Vector3 d = p.transform.position - pos; d.y = 0f;
                float m = d.magnitude;
                if (m < dist) { dist = m; best = p.transform; }
            }
            return best;
        }

        private void Update()
        {
            if (_server && GameWorld.Instance != null && GameWorld.Instance.IsServerInitialized)
            {
                float dt = Time.deltaTime;
                foreach (Animal a in _animals) Tick(a, dt);
                if (Time.time >= _nextSend)
                {
                    _nextSend = Time.time + SendInterval;
                    GameWorld.Instance.ServerSendAnimals(Pack());
                }
            }
            UpdateViews(Time.deltaTime);
        }

        private void Tick(Animal a, float dt)
        {
            Species s = Kinds[a.Kind];
            if (!a.Alive)
            {
                if (Time.time >= a.RespawnAt) Respawn(a);
                return;
            }

            // ¿Hay alguien cerca? A correr.
            Transform threat = NearestPlayer(a.Pos, out float dist);
            if (threat != null && dist < s.FleeRadius)
            {
                a.State = Flee;
                a.FleeFrom = threat.position;
                a.StateUntil = Mathf.Max(a.StateUntil, Time.time + Rand(2f, 3.5f));
            }

            Vector3 dir = Vector3.zero;
            float speed = 0f;
            switch (a.State)
            {
                case Rest:
                    if (Time.time >= a.StateUntil) PickWanderTarget(a);
                    break;
                case Wander:
                    dir = a.Target - a.Pos; dir.y = 0f;
                    if (dir.magnitude < 0.4f || Time.time >= a.StateUntil)
                    {
                        a.State = Rest;
                        a.StateUntil = Time.time + Rand(2f, 7f);
                        dir = Vector3.zero;
                    }
                    else speed = s.Walk;
                    break;
                case Flee:
                    dir = a.Pos - a.FleeFrom; dir.y = 0f;
                    if (dir.sqrMagnitude < 0.01f) dir = Quaternion.Euler(0f, a.Yaw, 0f) * Vector3.forward;
                    // zigzag (conejo) o carrera recta (venado)
                    dir = Quaternion.Euler(0f, Mathf.Sin(Time.time * (a.Kind == 0 ? 5f : 1.5f) + a.Home.x) * (a.Kind == 0 ? 35f : 12f), 0f) * dir;
                    speed = s.Run;
                    if (Time.time >= a.StateUntil)
                    {
                        a.State = Rest;
                        a.Home = a.Pos;                // se queda por esta nueva zona
                        a.StateUntil = Time.time + Rand(1f, 3f);
                    }
                    break;
            }

            if (speed > 0f && dir.sqrMagnitude > 0.0001f)
            {
                dir.Normalize();
                Vector3 next = a.Pos + dir * speed * dt;
                if (!GoodSpot(next.x, next.z))
                {
                    // Agua, montaña o borde: gira hasta encontrar salida
                    for (int i = 1; i <= 6; i++)
                    {
                        Vector3 alt = Quaternion.Euler(0f, (i % 2 == 0 ? 1 : -1) * 30f * ((i + 1) / 2), 0f) * dir;
                        Vector3 n2 = a.Pos + alt * speed * dt;
                        if (GoodSpot(n2.x, n2.z)) { dir = alt; next = n2; break; }
                    }
                    if (!GoodSpot(next.x, next.z)) { PickWanderTarget(a); return; }
                }
                a.Pos = new Vector3(next.x, Ground(next.x, next.z), next.z);
                float wantYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                a.Yaw = Mathf.MoveTowardsAngle(a.Yaw, wantYaw, (a.State == Flee ? 540f : 200f) * dt);
            }
        }

        private void PickWanderTarget(Animal a)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 r = Random.insideUnitCircle * (a.Kind == 0 ? 7f : 12f);
                Vector3 t = a.Home + new Vector3(r.x, 0f, r.y);
                if (!GoodSpot(t.x, t.z)) continue;
                a.Target = t;
                a.State = Wander;
                a.StateUntil = Time.time + 12f;
                return;
            }
            a.State = Rest;
            a.StateUntil = Time.time + 2f;
        }

        /// <summary>
        /// Golpe cuerpo a cuerpo de un jugador (lo llama PlayerAttack en el servidor).
        /// Mismo alcance y ángulo que contra los caníbales.
        /// </summary>
        public static void ServerHitArc(Vector3 origin, Vector3 forward, float range, float arc, float damage, Transform attacker)
        {
            if (Instance == null || !Instance._server) return;
            int who = attacker != null ? attacker.GetInstanceID() : 0;
            for (int i = 0; i < Instance._animals.Count; i++)
            {
                Animal a = Instance._animals[i];
                if (!a.Alive) continue;
                Species s = Kinds[a.Kind];
                Vector3 to = a.Pos - origin;
                if (to.y < -1.5f || to.y > 2f) continue;
                to.y = 0f;
                float d = to.magnitude;
                if (d > range + s.HitRadius) continue;
                if (d > s.HitRadius && Vector3.Angle(forward, to) > arc * 0.5f + 10f) continue;
                if (a.LastHitBy == who && Time.time - a.LastHit < 0.3f) continue;   // mismo golpe
                Instance.Damage(i, damage, attacker);
            }
        }

        /// <summary>Daño en un área (magia). Solo servidor.</summary>
        public static void ServerHitRadius(Vector3 center, float radius, float damage, Transform attacker)
        {
            if (Instance == null || !Instance._server) return;
            for (int i = 0; i < Instance._animals.Count; i++)
            {
                Animal a = Instance._animals[i];
                if (!a.Alive) continue;
                Vector3 to = a.Pos - center; to.y = 0f;
                if (to.magnitude <= radius + Kinds[a.Kind].HitRadius) Instance.Damage(i, damage, attacker);
            }
        }

        /// <summary>Primer animal en línea recta (Honda de trueno). Solo servidor.</summary>
        public static bool ServerHitRay(Vector3 origin, Vector3 dir, float range, float damage, Transform attacker, out Vector3 hitPos)
        {
            hitPos = Vector3.zero;
            if (Instance == null || !Instance._server) return false;
            dir.y = 0f; dir.Normalize();
            int best = -1; float bestD = range;
            for (int i = 0; i < Instance._animals.Count; i++)
            {
                Animal a = Instance._animals[i];
                if (!a.Alive) continue;
                Vector3 to = a.Pos - origin; to.y = 0f;
                float along = Vector3.Dot(to, dir);
                if (along < 0f || along > bestD) continue;
                if ((to - dir * along).magnitude > Kinds[a.Kind].HitRadius + 0.7f) continue;
                best = i; bestD = along;
            }
            if (best < 0) return false;
            hitPos = Instance._animals[best].Pos;
            Instance.Damage(best, damage, attacker);
            return true;
        }

        private void Damage(int index, float damage, Transform attacker)
        {
            Animal a = _animals[index];
            Species s = Kinds[a.Kind];
            a.LastHit = Time.time;
            a.LastHitBy = attacker != null ? attacker.GetInstanceID() : 0;
            a.Hp -= damage;
            if (attacker != null)
            {
                a.State = Flee;
                a.FleeFrom = attacker.position;
                a.StateUntil = Time.time + 5f;
            }
            if (a.Hp > 0f)
            {
                GameWorld.Instance.ServerSendAnimalHit((byte)index);
                return;
            }

            a.Alive = false;
            a.RespawnAt = Time.time + RespawnSeconds;
            GameWorld.Instance.ServerSendAnimals(Pack());       // que se vea caer al instante
            PlayerInventory inv = attacker != null ? attacker.GetComponent<PlayerInventory>() : null;
            if (inv != null)
            {
                inv.ServerNotify($"Cazaste un {s.Name}");
                inv.ServerAdd(ItemDatabase.CarneCruda, s.Meat);
            }
        }

        // ------------------------------------------------------------------ Red: 6 bytes por animal

        private byte[] Pack()
        {
            var data = new byte[1 + _animals.Count * 6];
            data[0] = (byte)_animals.Count;
            for (int i = 0; i < _animals.Count; i++)
            {
                Animal a = _animals[i];
                int o = 1 + i * 6;
                short x = (short)Mathf.Clamp(Mathf.RoundToInt(a.Pos.x * 100f), short.MinValue, short.MaxValue);
                short z = (short)Mathf.Clamp(Mathf.RoundToInt(a.Pos.z * 100f), short.MinValue, short.MaxValue);
                data[o] = (byte)(x & 0xff); data[o + 1] = (byte)((x >> 8) & 0xff);
                data[o + 2] = (byte)(z & 0xff); data[o + 3] = (byte)((z >> 8) & 0xff);
                data[o + 4] = (byte)Mathf.RoundToInt(Mathf.Repeat(a.Yaw, 360f) / 360f * 255f);
                data[o + 5] = (byte)(a.Kind | (a.Alive ? 0x80 : 0));
            }
            return data;
        }

        // ================================================================== Cada PC: dibujar

        public void ClientSnapshot(byte[] data)
        {
            if (data == null || data.Length < 1) return;
            int count = data[0];
            for (int i = 0; i < count && 1 + i * 6 + 5 < data.Length; i++)
            {
                int o = 1 + i * 6;
                short x = (short)(data[o] | (data[o + 1] << 8));
                short z = (short)(data[o + 2] | (data[o + 3] << 8));
                float yaw = data[o + 4] / 255f * 360f;
                byte kind = (byte)(data[o + 5] & 0x7f);
                bool alive = (data[o + 5] & 0x80) != 0;
                if (kind >= Kinds.Length) continue;
                Vector3 pos = new Vector3(x / 100f, 0f, z / 100f);
                pos.y = Ground(pos.x, pos.z);

                _views.TryGetValue(i, out View v);
                // Reapareció en otro lugar (o es nuevo): modelo nuevo
                if (v != null && alive && !v.Alive)
                {
                    Destroy(v.Go);
                    v = null;
                }
                if (v == null)
                {
                    if (!alive) continue;     // muerto y nunca visto: nada que mostrar
                    v = MakeView(kind, pos, yaw);
                    _views[i] = v;
                }
                v.Target = pos;
                v.Yaw = yaw;
                if (v.Alive && !alive)
                {
                    v.Anim.PlayAction("Death", kind == 0 ? 0.7f : 1f, hold: true);
                    v.HideAt = Time.time + 6f;
                }
                v.Alive = alive;
            }
        }

        public void ClientHit(byte index)
        {
            if (!_views.TryGetValue(index, out View v) || v.Go == null) return;
            v.Anim.PlayAction("Hit", 0.3f);
            v.FlashUntil = Time.time + 0.15f;
            v.Anim.Tint(new Color(1f, 0.25f, 0.2f), 0.6f);
        }

        private View MakeView(byte kind, Vector3 pos, float yaw)
        {
            Species s = Kinds[kind];
            var go = new GameObject("Animal_" + s.Name);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * s.Scale;
            var anim = go.AddComponent<CharacterAnimation>();
            anim.Configure(s.Model, Vector3.zero, 0f);
            anim.SetSpeeds(s.WalkClip * s.Scale, s.RunClip, s.RunThreshold);
            return new View { Go = go, Anim = anim, Kind = kind, Target = pos, Yaw = yaw, Alive = true };
        }

        private void UpdateViews(float dt)
        {
            float k = 1f - Mathf.Exp(-10f * dt);
            foreach (View v in _views.Values)
            {
                if (v.Go == null) continue;
                Transform t = v.Go.transform;
                if (!v.Alive && Time.time >= v.HideAt)
                {
                    if (v.Go.activeSelf) v.Go.SetActive(false);
                    continue;
                }
                if (v.FlashUntil > 0f && Time.time >= v.FlashUntil) { v.Anim.ClearTint(); v.FlashUntil = 0f; }
                Vector3 p = t.position;
                if ((v.Target - p).sqrMagnitude > 25f) p = v.Target;               // muy lejos: salto
                else p = Vector3.Lerp(p, v.Target, k);
                p.y = Ground(p.x, p.z);
                t.SetPositionAndRotation(p, Quaternion.Slerp(t.rotation, Quaternion.Euler(0f, v.Yaw, 0f), k));
            }
        }
    }
}
