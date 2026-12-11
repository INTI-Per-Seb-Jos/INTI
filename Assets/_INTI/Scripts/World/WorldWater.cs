using UnityEngine;

namespace INTI.World
{
    /// <summary>
    /// Agua de laguna estilo PS2: disco de caras planas, semitransparente, con olitas que se
    /// mueven (los vértices suben y bajan) y un brillo que cambia. Solo visual, igual en todas las PCs.
    /// </summary>
    public class WorldWater : MonoBehaviour
    {
        private Mesh _mesh;
        private Vector3[] _base, _verts;
        private Material _mat;
        private Color _color = new Color(0.16f, 0.38f, 0.48f, 0.78f);

        public static WorldWater Create(Transform parent, Vector3 center, float radius, Material template)
        {
            var go = new GameObject("Laguna");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var w = go.AddComponent<WorldWater>();
            w.Build(radius, template);
            return w;
        }

        private void Build(float radius, Material template)
        {
            const int rings = 5, segs = 28;
            // Triángulos sin vértices compartidos: cada cara plana (look PS2)
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            System.Func<int, int, Vector3> P = (ring, seg) =>
            {
                float r = radius * ring / rings;
                float a = seg * Mathf.PI * 2f / segs + (ring % 2) * Mathf.PI / segs;
                return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            };
            for (int ring = 0; ring < rings; ring++)
                for (int seg = 0; seg < segs; seg++)
                {
                    Vector3 a = P(ring, seg), b = P(ring, seg + 1), c = P(ring + 1, seg), d = P(ring + 1, seg + 1);
                    if (ring == 0)
                    {
                        Add(verts, tris, Vector3.zero, d, c);
                    }
                    else
                    {
                        Add(verts, tris, a, b, c);
                        Add(verts, tris, b, d, c);
                    }
                }
            _mesh = new Mesh { name = "Agua" };
            _mesh.SetVertices(verts);
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            _mesh.MarkDynamic();
            _base = verts.ToArray();
            _verts = verts.ToArray();

            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _mat = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _mat.name = "INTI_Agua";
            if (_mat.HasProperty("_BaseMap")) _mat.SetTexture("_BaseMap", null);
            // Transparente (URP Lit)
            if (_mat.HasProperty("_Surface")) _mat.SetFloat("_Surface", 1f);
            if (_mat.HasProperty("_Blend")) _mat.SetFloat("_Blend", 0f);
            if (_mat.HasProperty("_SrcBlend")) _mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_mat.HasProperty("_DstBlend")) _mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (_mat.HasProperty("_ZWrite")) _mat.SetFloat("_ZWrite", 0f);
            if (_mat.HasProperty("_Smoothness")) _mat.SetFloat("_Smoothness", 0.85f);
            _mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _mat.renderQueue = 3000;
            _mat.color = _color;
            mr.sharedMaterial = _mat;
        }

        private static void Add(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(k); t.Add(k + 1); t.Add(k + 2);
        }

        private float _next;

        private void Update()
        {
            if (_mesh == null || Time.time < _next) return;
            _next = Time.time + 1f / 20f;   // 20 veces por segundo basta (y se ve más "retro")
            float t = Time.time;
            for (int i = 0; i < _base.Length; i++)
            {
                Vector3 p = _base[i];
                float edge = Mathf.Clamp01(1f - p.magnitude / 8f);   // menos ola en la orilla
                p.y = (Mathf.Sin(p.x * 0.9f + t * 1.3f) + Mathf.Sin(p.z * 1.1f - t * 1.7f)) * 0.04f * (0.3f + edge);
                _verts[i] = p;
            }
            _mesh.vertices = _verts;
            _mesh.RecalculateNormals();
            // brillo que va y viene
            float k = 0.5f + 0.5f * Mathf.Sin(t * 0.6f);
            _mat.color = Color.Lerp(_color, new Color(0.24f, 0.48f, 0.56f, 0.72f), k * 0.5f);
        }
    }
}
