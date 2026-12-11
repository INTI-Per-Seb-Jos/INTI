using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace INTI.World
{
    /// <summary>
    /// Decoración del terreno (solo visual, sin colisión ni red): matas de pasto, flores,
    /// piedritas y arbustos. Se genera igual en todas las PCs (misma semilla).
    ///
    /// Rendimiento: todo se junta en una malla por zona de 30×30 m (pocas llamadas de dibujo)
    /// y las zonas lejanas se apagan (la niebla las tapa de todas formas).
    /// </summary>
    public static class WorldDecor
    {
        private const float ChunkSize = 30f;
        private const float GrassPerM2 = 1.1f;
        private const float FlowersPerM2 = 0.03f;
        private const float PebblesPerM2 = 0.02f;
        private const float BushesPerM2 = 0.008f;

        // Submallas (cada una con su material)
        private const int Grass1 = 0, Grass2 = 1, Grass3 = 2, DryGrass = 3,
                          FlowerY = 4, FlowerW = 5, FlowerL = 6, Pebble = 7, Bush1 = 8, Bush2 = 9, Sub = 10;

        private static readonly Color[] Colors =
        {
            new Color(0.30f, 0.44f, 0.18f), new Color(0.36f, 0.50f, 0.20f), new Color(0.25f, 0.38f, 0.15f),
            new Color(0.56f, 0.53f, 0.28f),
            new Color(0.95f, 0.80f, 0.20f), new Color(0.95f, 0.93f, 0.88f), new Color(0.70f, 0.55f, 0.90f),
            new Color(0.48f, 0.45f, 0.41f),
            new Color(0.22f, 0.36f, 0.16f), new Color(0.30f, 0.42f, 0.18f),
        };

        private class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int>[] T = new List<int>[Sub];
            public Builder() { for (int i = 0; i < Sub; i++) T[i] = new List<int>(); }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3? normal = null)
            {
                Vector3 n = normal ?? Vector3.Cross(b - a, c - a).normalized;
                int k = V.Count;
                V.Add(a); V.Add(b); V.Add(c);
                N.Add(n); N.Add(n); N.Add(n);
                T[sub].Add(k); T[sub].Add(k + 1); T[sub].Add(k + 2);
            }
        }

        public static void Build(Transform parent, int seed, Material template)
        {
            if (!WorldTerrain.Built) return;

            var mats = new Material[Sub];
            for (int i = 0; i < Sub; i++)
            {
                Material m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = "INTI_Decor_" + i;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Colors[i]);
                if (m.HasProperty("_Color")) m.SetColor("_Color", Colors[i]);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
                // Pasto y flores se ven de los dos lados
                if (i <= FlowerL && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                mats[i] = m;
            }

            var root = new GameObject("Decoracion");
            root.transform.SetParent(parent, false);
            var culler = root.AddComponent<DecorCuller>();

            float half = WorldTerrain.Size * 0.5f;
            int n = Mathf.CeilToInt(WorldTerrain.Size / ChunkSize);
            for (int cx = 0; cx < n; cx++)
                for (int cz = 0; cz < n; cz++)
                {
                    float x0 = -half + cx * ChunkSize, z0 = -half + cz * ChunkSize;
                    var rnd = new System.Random(seed * 7919 + cx * 131 + cz * 17);
                    Builder b = new Builder();
                    Fill(b, rnd, x0, z0);
                    if (b.V.Count == 0) continue;

                    var mesh = new Mesh { name = $"Decor_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(b.V);
                    mesh.SetNormals(b.N);
                    mesh.subMeshCount = Sub;
                    for (int s = 0; s < Sub; s++) mesh.SetTriangles(b.T[s], s);
                    mesh.RecalculateBounds();

                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    culler.Add(mr, new Vector3(x0 + ChunkSize * 0.5f, 0f, z0 + ChunkSize * 0.5f));
                }
        }

        private static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        private static void Fill(Builder b, System.Random rnd, float x0, float z0)
        {
            float area = ChunkSize * ChunkSize;
            // Pasto (en manchas, según ruido)
            int grass = Mathf.RoundToInt(area * GrassPerM2);
            for (int i = 0; i < grass; i++)
            {
                float x = x0 + R(rnd, 0, ChunkSize), z = z0 + R(rnd, 0, ChunkSize);
                if (!Allowed(x, z, out float y)) continue;
                float patch = Mathf.PerlinNoise(x * 0.06f + 300f, z * 0.06f + 400f);
                if (rnd.NextDouble() > patch * 1.4f) continue;
                float dry = Mathf.PerlinNoise(x * 0.03f + 7f, z * 0.03f + 3f);
                int sub = dry > 0.62f ? DryGrass : Grass1 + rnd.Next(3);
                Tuft(b, rnd, new Vector3(x, y, z), sub);
            }
            Scatter(b, rnd, x0, z0, Mathf.RoundToInt(area * FlowersPerM2), (p, r) => Flower(b, r, p, FlowerY + r.Next(3)));
            Scatter(b, rnd, x0, z0, Mathf.RoundToInt(area * PebblesPerM2), (p, r) => Rock(b, r, p, R(r, 0.08f, 0.22f), Pebble));
            Scatter(b, rnd, x0, z0, Mathf.RoundToInt(area * BushesPerM2), (p, r) => Bush(b, r, p));
        }

        private static void Scatter(Builder b, System.Random rnd, float x0, float z0, int count, System.Action<Vector3, System.Random> make)
        {
            for (int i = 0; i < count; i++)
            {
                float x = x0 + R(rnd, 0, ChunkSize), z = z0 + R(rnd, 0, ChunkSize);
                if (!Allowed(x, z, out float y)) continue;
                make(new Vector3(x, y, z), rnd);
            }
        }

        /// <summary>No en las montañas del borde ni en lo alto de las colinas rocosas.</summary>
        private static bool Allowed(float x, float z, out float y)
        {
            y = WorldTerrain.HeightAt(x, z);
            if (!WorldTerrain.IsPlayable(x, z)) return false;
            if (y > 8f) return false;
            if (WorldTerrain.LakeAmount(x, z) > 0.01f) return false;   // ni en el agua ni en la playa
            return true;
        }

        // ------------------------------------------------------------------ Piezas

        private static void Tuft(Builder b, System.Random rnd, Vector3 p, int sub)
        {
            int blades = 4 + rnd.Next(3);
            for (int i = 0; i < blades; i++)
            {
                float a = R(rnd, 0f, Mathf.PI * 2f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 side = new Vector3(-dir.z, 0f, dir.x) * R(rnd, 0.03f, 0.05f);
                Vector3 basePos = p + dir * R(rnd, 0f, 0.12f) - Vector3.up * 0.02f;
                float h = R(rnd, 0.22f, 0.45f);
                Vector3 tip = basePos + Vector3.up * h + dir * R(rnd, 0.05f, 0.18f);
                b.Tri(sub, basePos - side, basePos + side, tip, Vector3.up); // normal hacia arriba: se ilumina como el suelo
            }
        }

        private static void Flower(Builder b, System.Random rnd, Vector3 p, int sub)
        {
            float h = R(rnd, 0.25f, 0.4f);
            // tallito
            Vector3 s = new Vector3(0.012f, 0f, 0f);
            b.Tri(Grass1, p - s, p + s, p + Vector3.up * h, Vector3.up);
            // flor: pequeño rombo
            Vector3 c = p + Vector3.up * h;
            float r = R(rnd, 0.05f, 0.08f);
            Vector3 n = c + new Vector3(0, 0, r), e = c + new Vector3(r, 0, 0), so = c + new Vector3(0, 0, -r), w = c + new Vector3(-r, 0, 0);
            Vector3 top = c + Vector3.up * r * 0.6f;
            b.Tri(sub, n, e, top, Vector3.up); b.Tri(sub, e, so, top, Vector3.up);
            b.Tri(sub, so, w, top, Vector3.up); b.Tri(sub, w, n, top, Vector3.up);
        }

        private static void Rock(Builder b, System.Random rnd, Vector3 p, float size, int sub)
        {
            // Octaedro irregular, medio enterrado
            Vector3 c = p + Vector3.up * size * 0.25f;
            Vector3 up = c + Vector3.up * size * R(rnd, 0.5f, 0.9f);
            Vector3 down = c - Vector3.up * size * 0.6f;
            var ring = new Vector3[5];
            float rot = R(rnd, 0f, Mathf.PI * 2f);
            for (int i = 0; i < 5; i++)
            {
                float a = rot + i * Mathf.PI * 2f / 5f;
                ring[i] = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * size * R(rnd, 0.8f, 1.2f);
            }
            for (int i = 0; i < 5; i++)
            {
                Vector3 a = ring[i], bb = ring[(i + 1) % 5];
                b.Tri(sub, a, up, bb);
                b.Tri(sub, bb, down, a);
            }
        }

        private static void Bush(Builder b, System.Random rnd, Vector3 p)
        {
            int sub = rnd.Next(2) == 0 ? Bush1 : Bush2;
            int blobs = 2 + rnd.Next(3);
            for (int i = 0; i < blobs; i++)
            {
                Vector3 c = p + new Vector3(R(rnd, -0.4f, 0.4f), 0f, R(rnd, -0.4f, 0.4f));
                Rock(b, rnd, c, R(rnd, 0.3f, 0.55f), sub);
            }
        }

        // ------------------------------------------------------------------ Apagar zonas lejanas

        private class DecorCuller : MonoBehaviour
        {
            private readonly List<(Renderer r, Vector3 center)> _chunks = new List<(Renderer, Vector3)>();
            private float _next;
            private const float ShowDistance = 85f;

            public void Add(Renderer r, Vector3 center) => _chunks.Add((r, center));

            private void Update()
            {
                if (Time.time < _next) return;
                _next = Time.time + 0.25f;
                Camera cam = Camera.main;
                if (cam == null) return;
                Vector3 cp = cam.transform.position; cp.y = 0f;
                foreach (var chunk in _chunks)
                {
                    Renderer r = chunk.r;
                    if (r == null) continue;
                    bool show = (chunk.center - cp).sqrMagnitude < ShowDistance * ShowDistance;
                    if (r.enabled != show) r.enabled = show;
                }
            }
        }
    }
}
