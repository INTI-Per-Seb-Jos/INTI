using System.Collections.Generic;
using INTI.Tribe;
using UnityEngine;

namespace INTI.World
{
    /// <summary>
    /// Terreno grande generado por código (igual en todas las PCs: misma semilla, no usa la red).
    ///
    ///  - Colinas suaves con ruido Perlin, caras planas estilo PS2.
    ///  - El centro (donde están el inicio, el muñeco y el spawner) y las aldeas quedan planos.
    ///  - Montañas en los bordes: el límite del mundo se ve natural (más una pared invisible).
    ///  - Textura de 256×256 pintada por altura y ruido (pasto, tierra, roca), con filtro Point.
    ///
    /// Lo crea GameWorld al iniciar. Desactiva el "Plane" viejo de la escena.
    /// </summary>
    public static class WorldTerrain
    {
        public static float Size { get; private set; }
        private static GameObject _root;
        public static bool Built => _root != null;

        private static int _seed;
        private static float _flatCenterRadius;
        private static readonly List<(Vector2 pos, float radius)> _flatZones = new List<(Vector2, float)>();

        // ---------- Lagunas (zona de pesca de cada aldea)
        public const float WaterLevel = -0.35f;
        private const float LakeDepth = 1.6f;
        private static readonly List<(Vector2 pos, float radius)> _lakes = new List<(Vector2, float)>();
        public static IReadOnlyList<(Vector2 pos, float radius)> Lakes => _lakes;

        /// <summary>Centro de la laguna de una aldea (la orilla queda justo en su punto de pesca).</summary>
        public static Vector3 LakeCenterFor(Village v) => v.FishingPoint + new Vector3(5f, 0f, 5f);
        public const float LakeRadius = 7.5f;

        private const float HillScale = 0.012f;
        private const float HillHeight = 9f;
        private const float EdgeMountainHeight = 28f;
        private const float EdgeWidth = 30f;

        public static void Build(Transform parent, float size, int seed, float flatCenterRadius, Material groundTemplate)
        {
            if (Built) return;
            Size = size;
            _seed = seed;
            _flatCenterRadius = flatCenterRadius;

            _flatZones.Clear();
            _lakes.Clear();
            foreach (Village v in Object.FindObjectsByType<Village>(FindObjectsSortMode.None))
            {
                _flatZones.Add((new Vector2(v.transform.position.x, v.transform.position.z), v.Radius + 6f));
                Vector3 lc = LakeCenterFor(v);
                _lakes.Add((new Vector2(lc.x, lc.z), LakeRadius));
            }

            // Material: copia del material del Plane (así el shader viene incluido en el build)
            Material mat = groundTemplate != null ? new Material(groundTemplate)
                         : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.name = "INTI_Terreno";
            Texture2D tex = PaintTexture(256);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);

            var root = new GameObject("Terreno");
            _root = root;
            root.transform.SetParent(parent, false);
            root.transform.position = Vector3.zero;

            const int chunks = 4;
            float chunkSize = size / chunks;
            const int quads = 30; // 2 m por cuadro con 240 m de mundo
            for (int cx = 0; cx < chunks; cx++)
                for (int cz = 0; cz < chunks; cz++)
                {
                    float x0 = -size * 0.5f + cx * chunkSize;
                    float z0 = -size * 0.5f + cz * chunkSize;
                    Mesh mesh = BuildChunk(x0, z0, chunkSize, quads);
                    var go = new GameObject($"Terreno_{cx}_{cz}");
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                }

            // Paredes invisibles en el borde
            float h = 80f;
            foreach (var lake in _lakes)
                WorldWater.Create(root.transform, new Vector3(lake.pos.x, WaterLevel, lake.pos.y), lake.radius + 0.8f, mat);

            Wall(root.transform, new Vector3(0, h * 0.5f, size * 0.5f), new Vector3(size, h, 2f));
            Wall(root.transform, new Vector3(0, h * 0.5f, -size * 0.5f), new Vector3(size, h, 2f));
            Wall(root.transform, new Vector3(size * 0.5f, h * 0.5f, 0), new Vector3(2f, h, size));
            Wall(root.transform, new Vector3(-size * 0.5f, h * 0.5f, 0), new Vector3(2f, h, size));

        }

        private static void Wall(Transform parent, Vector3 pos, Vector3 size)
        {
            var w = new GameObject("BordeInvisible");
            w.transform.SetParent(parent, false);
            w.transform.position = pos;
            w.AddComponent<BoxCollider>().size = size;
        }

        // ------------------------------------------------------------------ Altura

        private static float Fbm(float x, float z)
        {
            float sx = _seed * 0.137f, sz = _seed * 0.291f;
            float v = Mathf.PerlinNoise(x * HillScale + sx, z * HillScale + sz) * 0.6f
                    + Mathf.PerlinNoise(x * HillScale * 2.3f + sz, z * HillScale * 2.3f + sx) * 0.3f
                    + Mathf.PerlinNoise(x * HillScale * 5.1f + 17f, z * HillScale * 5.1f + 31f) * 0.1f;
            return v;
        }

        /// <summary>0 = totalmente plano (centro y aldeas), 1 = colinas normales.</summary>
        private static float Flatness(float x, float z)
        {
            float f = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_flatCenterRadius, _flatCenterRadius + 25f, new Vector2(x, z).magnitude));
            foreach (var zone in _flatZones)
            {
                float d = Vector2.Distance(new Vector2(x, z), zone.pos);
                f = Mathf.Min(f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(zone.radius, zone.radius + 18f, d)));
            }
            return f;
        }

        public static float HeightAt(float x, float z)
        {
            float hills = Mathf.Max(-0.6f, (Fbm(x, z) - 0.42f) * HillHeight * 2f);
            float h = hills * Flatness(x, z);
            float half = Size * 0.5f;
            float edge = Mathf.InverseLerp(half - EdgeWidth, half - 2f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
            h += edge * edge * EdgeMountainHeight;
            h -= LakeAmount(x, z) * LakeDepth;
            return h;
        }

        /// <summary>0 fuera de las lagunas, 1 en el fondo.</summary>
        public static float LakeAmount(float x, float z)
        {
            float k = 0f;
            foreach (var lake in _lakes)
            {
                float d = Vector2.Distance(new Vector2(x, z), lake.pos);
                k = Mathf.Max(k, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lake.radius * 0.45f, lake.radius + 1.5f, d)));
            }
            return k;
        }

        /// <summary>¿Zona de bosque? (para poner más árboles juntos)</summary>
        public static float ForestDensity(float x, float z)
            => Mathf.PerlinNoise(x * 0.025f + _seed * 0.71f + 100f, z * 0.025f + _seed * 0.53f + 200f);

        /// <summary>¿Se puede poner un recurso aquí? (no en las montañas del borde)</summary>
        public static bool IsPlayable(float x, float z)
        {
            float half = Size * 0.5f - EdgeWidth - 2f;
            return Mathf.Abs(x) < half && Mathf.Abs(z) < half;
        }

        // ------------------------------------------------------------------ Malla (caras planas)

        private static Mesh BuildChunk(float x0, float z0, float size, int quads)
        {
            float step = size / quads;
            var verts = new List<Vector3>(quads * quads * 6);
            var uvs = new List<Vector2>(quads * quads * 6);
            var tris = new List<int>(quads * quads * 6);
            for (int i = 0; i < quads; i++)
                for (int j = 0; j < quads; j++)
                {
                    float xa = x0 + i * step, xb = xa + step, za = z0 + j * step, zb = za + step;
                    Vector3 a = new Vector3(xa, HeightAt(xa, za), za);
                    Vector3 b = new Vector3(xa, HeightAt(xa, zb), zb);
                    Vector3 c = new Vector3(xb, HeightAt(xb, zb), zb);
                    Vector3 d = new Vector3(xb, HeightAt(xb, za), za);
                    // Alterna la diagonal: rompe el patrón de cuadrícula
                    if ((i + j) % 2 == 0) { Tri(verts, uvs, tris, a, b, c); Tri(verts, uvs, tris, a, c, d); }
                    else { Tri(verts, uvs, tris, a, b, d); Tri(verts, uvs, tris, b, c, d); }
                }
            var mesh = new Mesh { name = "TerrenoChunk" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();   // vértices sin compartir: cada cara es plana (look PS2)
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Tri(List<Vector3> v, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            uv.Add(ToUv(a)); uv.Add(ToUv(b)); uv.Add(ToUv(c));
            t.Add(k); t.Add(k + 1); t.Add(k + 2);
        }

        private static Vector2 ToUv(Vector3 p) => new Vector2(p.x / Size + 0.5f, p.z / Size + 0.5f);

        // ------------------------------------------------------------------ Textura

        private static Texture2D PaintTexture(int res)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGB24, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TerrenoColor" };
            Color grass = new Color(0.36f, 0.47f, 0.22f);
            Color grassDark = new Color(0.27f, 0.38f, 0.17f);
            Color dry = new Color(0.55f, 0.52f, 0.30f);
            Color dirt = new Color(0.47f, 0.37f, 0.24f);
            Color rock = new Color(0.45f, 0.42f, 0.38f);
            Color snowRock = new Color(0.62f, 0.60f, 0.56f);
            var px = new Color[res * res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float wx = (x + 0.5f) / res * Size - Size * 0.5f;
                    float wz = (y + 0.5f) / res * Size - Size * 0.5f;
                    float h = HeightAt(wx, wz);
                    float n = Mathf.PerlinNoise(wx * 0.08f + 50f, wz * 0.08f + 80f);
                    float n2 = Mathf.PerlinNoise(wx * 0.03f + 7f, wz * 0.03f + 3f);
                    Color c = Color.Lerp(grass, grassDark, n);
                    if (n2 > 0.62f) c = Color.Lerp(c, dry, (n2 - 0.62f) * 3f);
                    if (n > 0.72f) c = Color.Lerp(c, dirt, 0.7f);                    // parches de tierra
                    if (h > 6f) c = Color.Lerp(c, rock, Mathf.InverseLerp(6f, 14f, h));
                    if (h > 18f) c = Color.Lerp(rock, snowRock, Mathf.InverseLerp(18f, 28f, h));
                    // Orilla de arena y fondo de barro en las lagunas
                    float lk = LakeAmount(wx, wz);
                    if (lk > 0.02f) c = Color.Lerp(c, new Color(0.66f, 0.58f, 0.40f), Mathf.Clamp01(lk * 4f));
                    if (lk > 0.5f) c = Color.Lerp(c, new Color(0.30f, 0.27f, 0.20f), (lk - 0.5f) * 2f);
                    // Caminos de tierra alrededor del centro y de las aldeas
                    if (Flatness(wx, wz) < 0.02f && n > 0.55f) c = Color.Lerp(c, dirt, 0.5f);
                    // Ruido pequeño por píxel (textura "pintada a mano")
                    float jitter = (Mathf.PerlinNoise(x * 0.9f, y * 0.9f) - 0.5f) * 0.06f;
                    px[y * res + x] = new Color(c.r + jitter, c.g + jitter, c.b + jitter);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
