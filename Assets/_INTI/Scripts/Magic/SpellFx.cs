using System.Collections;
using UnityEngine;

namespace INTI.Magic
{
    /// <summary>
    /// Efectos visuales de los 20 poderes, estilo PS2 (partículas cuadradas suaves, brillo aditivo,
    /// anillos y rayos con LineRenderer). Todo se arma por código: no hace falta crear prefabs.
    ///
    ///  Fe católica  — luz dorada: anillo de oración, burbuja, gotas de agua bendita, cruz de Santiago.
    ///  Illapa       — rayos azules en zigzag que parpadean, chispas, rayos desde el cielo.
    ///  Mama Quilla  — media luna plateada, humo violeta, motas de luna que orbitan, domo de eclipse.
    ///  Inti         — ondas de fuego, brasas, disco solar con rayos, sol que cae.
    /// </summary>
    public static class SpellFx
    {
        // ---------------------------------------------------------------- Colores por escuela
        private static readonly Color Gold = new Color(1f, 0.85f, 0.35f);
        private static readonly Color HolyWhite = new Color(1f, 0.97f, 0.85f);
        private static readonly Color Water = new Color(0.6f, 0.85f, 1f);
        private static readonly Color Bolt = new Color(0.55f, 0.8f, 1f);
        private static readonly Color BoltCore = new Color(0.9f, 0.97f, 1f);
        private static readonly Color Silver = new Color(0.85f, 0.88f, 1f);
        private static readonly Color Violet = new Color(0.45f, 0.3f, 0.75f);
        private static readonly Color Fire = new Color(1f, 0.5f, 0.1f);
        private static readonly Color Sun = new Color(1f, 0.8f, 0.25f);

        private static Material _additive;
        private static Texture2D _dot;
        private static FxRunner _runner;

        private class FxRunner : MonoBehaviour { }

        private static FxRunner Runner
        {
            get
            {
                if (_runner == null)
                {
                    var go = new GameObject("SpellFx");
                    Object.DontDestroyOnLoad(go);
                    _runner = go.AddComponent<FxRunner>();
                }
                return _runner;
            }
        }

        // ================================================================ Entrada

        /// <param name="caster">el jugador que lanzó (para efectos que lo siguen)</param>
        /// <param name="at">dónde ocurre</param>
        /// <param name="from">origen (rayos, dash); si no aplica, igual a 'at'</param>
        public static void Play(byte spellId, Transform caster, Vector3 at, Vector3 from, float radius)
        {
            Vector3 fwd = caster != null ? caster.forward : Vector3.forward;
            Vector3 cpos = caster != null ? caster.position : at;
            bool ult = spellId % 10 == 9;
            Color school = spellId < 10 ? Gold : spellId < 20 ? Bolt : spellId < 30 ? Silver : Sun;

            // Al lanzar: chakana luminosa girando a los pies (más grande en los definitivos)
            Chakana(cpos + Vector3.up * 0.06f, ult ? 3.2f : 1.4f, school, ult ? 1.4f : 0.7f);
            if (ult) { ScreenFlash(school, 0.35f); Shake(cpos, 0.35f, 0.6f); }

            switch (spellId)
            {
                // ---------------- Fe católica
                case 0: // Oración
                    Ring(at, 0.5f, radius, Gold, 0.8f, 0.5f);
                    Ring(at, 0.3f, radius * 0.7f, HolyWhite, 0.6f, 0.3f);
                    Burst(at, Gold, 90, radius * 0.6f, 0.6f, 2.0f, upward: 4f, size: 0.25f);
                    Pillar(caster, HolyWhite, 1.8f, 1.2f);
                    LightRays(cpos + Vector3.up * 4f, 8, 5f, Gold, 1.2f);
                    Flash(at + Vector3.up, Gold, radius + 4f, 5f, 0.7f);
                    break;
                case 1: // Escudo de fe (6 s)
                    Bubble(caster, Gold, 1.3f, 6f);
                    Ring(at, 0.3f, 2.2f, Gold, 0.4f, 0.35f);
                    Burst(at + Vector3.up, Gold, 40, 1.2f, 1.5f, 0.8f, size: 0.18f);
                    Flash(at + Vector3.up, Gold, 6f, 3f, 0.4f);
                    break;
                case 2: // Agua bendita
                    Burst(at + Vector3.up * 0.3f, Water, 90, 1.4f, 4f, 1.2f, upward: 6f, size: 0.2f, gravity: 1.5f);
                    Ring(at, 0.2f, 2.6f, Water, 0.5f, 0.35f);
                    Aura(caster, Water, 8f, 14, 0.7f);
                    Flash(at + Vector3.up, Water, 6f, 3f, 0.5f);
                    break;
                case 9: // ¡Santiago!
                    Ring(at, 0.5f, radius, Gold, 1.0f, 0.9f);
                    Ring(at, 0.5f, radius * 0.75f, HolyWhite, 0.8f, 0.6f);
                    Ring(at, 0.5f, radius * 0.5f, Gold, 0.6f, 0.4f);
                    Pillar(caster, HolyWhite, 3.5f, 2.0f);
                    LightRays(cpos + Vector3.up * 6f, 12, 9f, Gold, 2f);
                    HolyCross(at + Vector3.up * 4.5f, 2.2f);
                    Burst(at, Gold, 200, radius * 0.5f, 3f, 2.5f, upward: 7f, size: 0.32f);
                    Flash(at + Vector3.up * 3f, Gold, radius + 10f, 9f, 1.0f);
                    break;

                // ---------------- Illapa (rayo)
                case 10: // Salto del rayo
                    Lightning(from + Vector3.up, at + Vector3.up, Bolt, 0.7f, 0.45f, 10, branches: 4, strikes: 2);
                    Afterimages(from, at, Bolt, 5);
                    Burst(at + Vector3.up, BoltCore, 70, 0.8f, 7f, 0.5f, size: 0.16f);
                    Ring(at, 0.3f, 2.5f, Bolt, 0.35f, 0.4f);
                    Flash(at + Vector3.up, Bolt, 10f, 6f, 0.35f);
                    Shake(at, 0.15f, 0.25f);
                    break;
                case 11: // Honda de trueno: rayo de la mano al enemigo + rayo del cielo sobre él
                    Lightning(from, at + Vector3.up, Bolt, 0.55f, 0.6f, 12, branches: 5, strikes: 3);
                    Lightning(at + Vector3.up * 14f, at, Bolt, 0.8f, 0.5f, 14, branches: 6, strikes: 2);
                    Ring(at, 0.3f, 3f, Bolt, 0.4f, 0.5f);
                    Burst(at + Vector3.up, BoltCore, 80, 0.5f, 8f, 0.5f, upward: 2f, size: 0.16f);
                    Flash(at + Vector3.up, Bolt, 12f, 8f, 0.35f);
                    Shake(at, 0.2f, 0.3f);
                    break;
                case 12: // Carga estática (8 s alrededor del jugador)
                    Crackle(caster, Bolt, 8f);
                    Aura(caster, Bolt, 8f, 18, 0.6f);
                    Flash(at + Vector3.up, Bolt, 6f, 4f, 0.4f);
                    break;
                case 19: // Furia del Trueno y la Honda: tormenta, varios rayos del cielo por enemigo
                    StormCloud(at + Vector3.up * 14f, 7f, 1.6f);
                    for (int k = 0; k < 3; k++)
                        Runner.StartCoroutine(Delayed(k * 0.25f, () =>
                        {
                            Lightning(at + Vector3.up * 16f + Random.insideUnitSphere * 2f, at, Bolt, 1.0f, 0.55f, 16, branches: 7, strikes: 2);
                            Burst(at + Vector3.up * 0.3f, BoltCore, 60, 0.6f, 9f, 0.6f, upward: 3f, size: 0.18f);
                            Flash(at + Vector3.up * 2f, Bolt, 16f, 10f, 0.3f);
                        }));
                    Ring(at, 0.3f, radius + 2f, Bolt, 0.6f, 0.6f);
                    Shake(at, 0.4f, 0.8f);
                    break;

                // ---------------- Mama Quilla (luna)
                case 20: // Corte de plata: tres medias lunas que se abren
                    Crescent(at, fwd, 2.6f, Silver, 0.4f);
                    Runner.StartCoroutine(Delayed(0.06f, () => Crescent(at, fwd, 3.2f, new Color(0.7f, 0.65f, 1f), 0.4f)));
                    Runner.StartCoroutine(Delayed(0.12f, () => Crescent(at, fwd, 3.8f, Violet, 0.45f)));
                    Burst(at + Vector3.up, Silver, 50, 1.2f, 3f, 0.6f, size: 0.12f);
                    Shake(at, 0.08f, 0.15f);
                    break;
                case 21: // Velo nocturno: humo violeta y destello lunar
                    Smoke(at, Violet, 2.2f, 2.2f);
                    Burst(at + Vector3.up, Silver, 40, 1f, 2f, 1f, size: 0.12f);
                    MoonSigil(at + Vector3.up * 3f, 1.2f, 1.2f);
                    break;
                case 22: // Beso de la luna: motas que orbitan 8 s
                    Orbit(caster, Silver, 8f, 10);
                    MoonSigil(cpos + Vector3.up * 2.8f, 0.8f, 1f);
                    Flash(at + Vector3.up, Silver, 5f, 3f, 0.5f);
                    break;
                case 29: // Manto del Eclipse Plateado
                    Dome(at, radius, Violet, 1.4f);
                    Ring(at, 0.5f, radius, Silver, 1.1f, 0.7f);
                    Ring(at, 0.5f, radius * 0.6f, Violet, 0.9f, 0.5f);
                    Smoke(at, Violet, radius * 0.5f, 3f);
                    MoonSigil(at + Vector3.up * 7f, 3.5f, 2.2f);
                    Orbit(caster, Silver, 8f, 12);
                    Burst(at + Vector3.up, Silver, 150, radius * 0.5f, 2f, 2f, upward: 2f, size: 0.18f);
                    break;

                // ---------------- Inti (sol)
                case 30: // Golpe solar: onda de fuego doble y columna de llamas
                    Ring(at, 0.3f, radius, Fire, 0.5f, 0.8f);
                    Runner.StartCoroutine(Delayed(0.1f, () => Ring(at, 0.3f, radius * 1.3f, Sun, 0.5f, 0.5f)));
                    Burst(at + Vector3.up * 0.2f, Fire, 140, radius * 0.4f, 6f, 0.9f, upward: 4f, size: 0.32f);
                    FirePillar(at, 1.2f, 0.8f);
                    Flash(at + Vector3.up, Fire, radius + 6f, 7f, 0.5f);
                    Shake(at, 0.15f, 0.3f);
                    break;
                case 31: // Estandarte del sol
                    SunDisc(caster, 10f);
                    Ring(at, 0.5f, radius, Sun, 0.9f, 0.5f);
                    LightRays(cpos + Vector3.up * 5f, 10, 6f, Sun, 1.2f);
                    break;
                case 32: // Calor del mediodía: llamas alrededor
                    Flames(at, radius, 6f);
                    Ring(at, radius, radius, Fire, 6f, 0.25f, keep: true);
                    Burst(at + Vector3.up * 0.2f, Fire, 60, radius * 0.6f, 2f, 1f, upward: 3f, size: 0.28f);
                    break;
                case 39: // Cenit del Imperio: un sol cae y estalla
                    Runner.StartCoroutine(FallingSun(at, radius));
                    break;
            }
        }

        private static IEnumerator Delayed(float seconds, System.Action act)
        {
            yield return new WaitForSeconds(seconds);
            act();
        }

        // ================================================================ Material y textura

        private static Material Additive
        {
            get
            {
                if (_additive != null) return _additive;
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default");
                _additive = new Material(sh) { name = "INTI_FxAditivo" };
                Texture2D tex = Dot;
                if (_additive.HasProperty("_BaseMap")) _additive.SetTexture("_BaseMap", tex);
                if (_additive.HasProperty("_MainTex")) _additive.SetTexture("_MainTex", tex);
                // Transparente aditivo (brilla, estilo PS2)
                if (_additive.HasProperty("_Surface")) _additive.SetFloat("_Surface", 1f);
                if (_additive.HasProperty("_Blend")) _additive.SetFloat("_Blend", 2f);
                if (_additive.HasProperty("_SrcBlend")) _additive.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_additive.HasProperty("_DstBlend")) _additive.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                if (_additive.HasProperty("_ZWrite")) _additive.SetFloat("_ZWrite", 0f);
                if (_additive.HasProperty("_Cull")) _additive.SetFloat("_Cull", 0f);
                _additive.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _additive.EnableKeyword("_BLENDMODE_ADD");
                _additive.renderQueue = 3100;
                return _additive;
            }
        }

        /// <summary>Punto suave de 16×16 con filtro Point: partículas "pixeladas" como en PS2.</summary>
        private static Texture2D Dot
        {
            get
            {
                if (_dot != null) return _dot;
                const int n = 16;
                _dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        a = Mathf.Round(a * a * 4f) / 4f; // pocos niveles de alfa: look retro
                        _dot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                _dot.Apply();
                return _dot;
            }
        }

        private static LineRenderer NewLine(string name, int points, float width, Color c, bool loop)
        {
            var go = new GameObject(name);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = Additive;
            lr.positionCount = points;
            lr.loop = loop;
            lr.widthMultiplier = width;
            lr.startColor = lr.endColor = c;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 0;
            return lr;
        }

        private static GameObject GlowMesh(PrimitiveType type, Color c)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Object.Destroy(g.GetComponent<Collider>());
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = Additive;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
            return g;
        }

        private static void Tint(GameObject g, Color c)
        {
            var r = g.GetComponent<Renderer>();
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
        }

        // ================================================================ Piezas de efecto

        /// <summary>Anillo en el suelo que se expande y se desvanece.</summary>
        private static void Ring(Vector3 at, float r0, float r1, Color c, float duration, float width, bool keep = false)
            => Runner.StartCoroutine(RingCo(at, r0, r1, c, duration, width, keep));

        private static IEnumerator RingCo(Vector3 at, float r0, float r1, Color c, float duration, float width, bool keep)
        {
            const int seg = 40;
            LineRenderer lr = NewLine("FxAnillo", seg, width, c, true);
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float r = Mathf.Lerp(r0, r1, keep ? 1f : 1f - (1f - k) * (1f - k));
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    lr.SetPosition(i, at + new Vector3(Mathf.Cos(a) * r, 0.08f, Mathf.Sin(a) * r));
                }
                Color cc = c; cc.a = keep ? 0.6f + 0.3f * Mathf.Sin(t * 8f) : 1f - k;
                lr.startColor = lr.endColor = cc;
                yield return null;
            }
            Object.Destroy(lr.gameObject);
        }

        /// <summary>Ráfaga de partículas.</summary>
        private static void Burst(Vector3 at, Color c, int count, float shapeRadius, float speed, float life,
                                  float upward = 0f, float size = 0.15f, float gravity = 0f)
        {
            var go = new GameObject("FxParticulas");
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.3f);
            main.startColor = c;
            main.gravityModifier = gravity - upward * 0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 10;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.05f, shapeRadius);
            if (upward > 0f)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(upward * 0.5f, upward);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            }
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(c, 0.4f), new GradientColorKey(c, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = Additive;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>Destello de luz que ilumina el entorno.</summary>
        private static void Flash(Vector3 at, Color c, float range, float intensity, float duration)
            => Runner.StartCoroutine(FlashCo(at, c, range, intensity, duration));

        private static IEnumerator FlashCo(Vector3 at, Color c, float range, float intensity, float duration)
        {
            var go = new GameObject("FxLuz");
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = LightShadows.None;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                l.intensity = Mathf.Lerp(intensity, 0f, t / duration);
                yield return null;
            }
            Object.Destroy(go);
        }

        /// <summary>Columna de luz sobre el jugador.</summary>
        private static void Pillar(Transform caster, Color c, float width, float duration)
        {
            if (caster == null) return;
            Runner.StartCoroutine(PillarCo(caster, c, width, duration));
        }

        private static IEnumerator PillarCo(Transform caster, Color c, float width, float duration)
        {
            GameObject p = GlowMesh(PrimitiveType.Cylinder, c);
            float t = 0f;
            while (t < duration && caster != null)
            {
                t += Time.deltaTime;
                float k = t / duration;
                float w = width * (k < 0.15f ? k / 0.15f : 1f - (k - 0.15f) / 0.85f);
                p.transform.position = caster.position + Vector3.up * 4f;
                p.transform.localScale = new Vector3(w, 5f, w);
                Color cc = c; cc.a = 0.5f * (1f - k);
                Tint(p, cc);
                yield return null;
            }
            Object.Destroy(p);
        }

        /// <summary>Burbuja que sigue al jugador (Escudo de fe).</summary>
        private static void Bubble(Transform caster, Color c, float radius, float duration)
        {
            if (caster == null) return;
            Runner.StartCoroutine(BubbleCo(caster, c, radius, duration));
        }

        private static IEnumerator BubbleCo(Transform caster, Color c, float radius, float duration)
        {
            GameObject b = GlowMesh(PrimitiveType.Sphere, c);
            float t = 0f;
            while (t < duration && caster != null)
            {
                t += Time.deltaTime;
                float pop = Mathf.Min(1f, t / 0.15f);
                float pulse = 1f + 0.05f * Mathf.Sin(t * 6f);
                b.transform.position = caster.position + Vector3.up * 0.1f;
                b.transform.localScale = Vector3.one * radius * 2f * pop * pulse;
                Color cc = c; cc.a = (duration - t < 0.5f ? (duration - t) * 2f : 1f) * (0.18f + 0.06f * Mathf.Sin(t * 10f));
                Tint(b, cc);
                yield return null;
            }
            Object.Destroy(b);
        }

        /// <summary>Partículas que suben alrededor del jugador durante un rato.</summary>
        private static void Aura(Transform caster, Color c, float duration, float rate, float radius)
        {
            if (caster == null) return;
            var go = new GameObject("FxAura");
            go.transform.SetParent(caster, false);
            go.transform.localPosition = Vector3.zero;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = duration; main.loop = false;
            main.startLifetime = 1f; main.startSpeed = 0.2f; main.startSize = 0.1f; main.startColor = c;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = rate;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = radius;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.y = new ParticleSystem.MinMaxCurve(1.2f, 2f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = Additive;
            ps.Play();
        }

        /// <summary>Rayo en zigzag: halo de brillo, núcleo blanco, ramas que salen y varios golpes seguidos.</summary>
        private static void Lightning(Vector3 a, Vector3 b, Color c, float width, float duration, int segments, int branches = 0, int strikes = 1)
            => Runner.StartCoroutine(LightningCo(a, b, c, width, duration, segments, branches, strikes));

        private static IEnumerator LightningCo(Vector3 a, Vector3 b, Color c, float width, float duration, int segments, int branches, int strikes)
        {
            LineRenderer glow = NewLine("FxRayoBrillo", segments + 1, width * 3f, c, false);
            LineRenderer outer = NewLine("FxRayo", segments + 1, width, c, false);
            LineRenderer core = NewLine("FxRayoNucleo", segments + 1, width * 0.35f, BoltCore, false);
            var branchLines = new LineRenderer[branches];
            for (int k = 0; k < branches; k++) branchLines[k] = NewLine("FxRama", 5, width * 0.4f, c, false);
            var pts = new Vector3[segments + 1];
            float jitter = Vector3.Distance(a, b) * 0.09f + 0.2f;
            float t = 0f, nextShape = 0f;
            float strikeLen = duration / Mathf.Max(1, strikes);
            while (t < duration)
            {
                t += Time.deltaTime;
                if (t >= nextShape)   // nueva forma cada 0.04 s: chisporrotea
                {
                    nextShape = t + 0.04f;
                    for (int i = 0; i <= segments; i++)
                    {
                        float k = i / (float)segments;
                        Vector3 p = Vector3.Lerp(a, b, k);
                        if (i > 0 && i < segments) p += Random.insideUnitSphere * jitter;
                        pts[i] = p;
                        glow.SetPosition(i, p); outer.SetPosition(i, p); core.SetPosition(i, p);
                    }
                    for (int k = 0; k < branches; k++)
                    {
                        Vector3 start = pts[Random.Range(1, segments)];
                        Vector3 dir = (Random.insideUnitSphere + (b - a).normalized * 0.6f).normalized;
                        float len = jitter * Random.Range(2f, 4f);
                        for (int q = 0; q < 5; q++)
                            branchLines[k].SetPosition(q, start + dir * len * q / 4f + (q > 0 ? Random.insideUnitSphere * jitter * 0.4f : Vector3.zero));
                    }
                }
                // cada golpe: entra fuerte y se apaga; parpadeo rápido
                float local = Mathf.Repeat(t, strikeLen) / strikeLen;
                float alpha = (1f - local) * (Mathf.Repeat(t * 30f, 1f) > 0.25f ? 1f : 0.45f);
                Color cg = c; cg.a = alpha * 0.35f; glow.startColor = glow.endColor = cg;
                Color co = c; co.a = alpha; outer.startColor = outer.endColor = co;
                Color cc = BoltCore; cc.a = alpha; core.startColor = core.endColor = cc;
                foreach (LineRenderer br in branchLines) { Color cb = c; cb.a = alpha * 0.8f; br.startColor = cb; cb.a = 0f; br.endColor = cb; }
                yield return null;
            }
            Object.Destroy(glow.gameObject); Object.Destroy(outer.gameObject); Object.Destroy(core.gameObject);
            foreach (LineRenderer br in branchLines) Object.Destroy(br.gameObject);
        }

        /// <summary>Copias fantasma del jugador a lo largo del salto (velocidad del rayo).</summary>
        private static void Afterimages(Vector3 from, Vector3 to, Color c, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)count) + Vector3.up;
                float delay = i * 0.03f;
                Runner.StartCoroutine(Delayed(delay, () =>
                {
                    GameObject g = GlowMesh(PrimitiveType.Capsule, c);
                    g.transform.position = p;
                    g.transform.localScale = new Vector3(0.7f, 1f, 0.7f);
                    Runner.StartCoroutine(FadeOut(g, c, 0.35f));
                }));
            }
        }

        private static IEnumerator FadeOut(GameObject g, Color c, float duration)
        {
            float t = 0f;
            while (t < duration && g != null)
            {
                t += Time.deltaTime;
                Color cc = c; cc.a = 0.5f * (1f - t / duration); Tint(g, cc);
                yield return null;
            }
            if (g != null) Object.Destroy(g);
        }

        /// <summary>Nube de tormenta oscura arriba (Furia del Trueno).</summary>
        private static void StormCloud(Vector3 at, float radius, float duration)
        {
            var go = new GameObject("FxTormenta");
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = duration; main.loop = false;
            main.startLifetime = duration; main.startSpeed = 0.3f;
            main.startSize = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startColor = new Color(0.25f, 0.3f, 0.45f, 0.6f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = radius;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(new Color(0.3f, 0.35f, 0.55f), 0f), new GradientColorKey(new Color(0.2f, 0.22f, 0.35f), 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.2f), new GradientAlphaKey(0.6f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive;
            ps.Play();
        }

        /// <summary>Pequeños arcos eléctricos alrededor del jugador (Carga estática).</summary>
        private static void Crackle(Transform caster, Color c, float duration)
        {
            if (caster == null) return;
            Runner.StartCoroutine(CrackleCo(caster, c, duration));
        }

        private static IEnumerator CrackleCo(Transform caster, Color c, float duration)
        {
            float t = 0f;
            var wait = new WaitForSeconds(0.12f);
            while (t < duration && caster != null)
            {
                Vector3 center = caster.position + Vector3.up * Random.Range(0.3f, 1.8f);
                Vector3 a = center + Random.insideUnitSphere * 0.6f;
                Vector3 b = center + Random.insideUnitSphere * 0.6f;
                Lightning(a, b, c, 0.06f, 0.1f, 4);
                yield return wait;
                t += 0.12f;
            }
        }

        /// <summary>Media luna plateada que barre al frente (Corte de plata).</summary>
        private static void Crescent(Vector3 at, Vector3 fwd, float radius, Color c, float duration)
            => Runner.StartCoroutine(CrescentCo(at, fwd, radius, c, duration));

        private static IEnumerator CrescentCo(Vector3 center, Vector3 fwd, float radius, Color c, float duration)
        {
            const int seg = 16;
            fwd.y = 0f; fwd.Normalize();
            LineRenderer lr = NewLine("FxMediaLuna", seg, 0.35f, c, false);
            var width = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.05f));
            lr.widthCurve = width;
            float t = 0f;
            Vector3 origin = center - fwd * 1.2f + Vector3.up * 1.1f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                float sweep = Mathf.Lerp(-70f, 70f, k);
                for (int i = 0; i < seg; i++)
                {
                    float a = sweep - 60f + 120f * i / (seg - 1);
                    Vector3 dir = Quaternion.Euler(0f, a, 0f) * fwd;
                    lr.SetPosition(i, origin + dir * radius + Vector3.up * Mathf.Sin(i / (float)(seg - 1) * Mathf.PI) * 0.15f);
                }
                Color cc = c; cc.a = 1f - k * k;
                lr.startColor = lr.endColor = cc;
                lr.widthMultiplier = 0.45f * (1f - k * 0.5f);
                yield return null;
            }
            Object.Destroy(lr.gameObject);
        }

        /// <summary>Humo oscuro que envuelve (Velo nocturno).</summary>
        private static void Smoke(Vector3 at, Color c, float radius, float life)
        {
            var go = new GameObject("FxHumo");
            go.transform.position = at + Vector3.up * 0.8f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.3f; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startColor = c;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = radius;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c * 0.5f, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive;
            ps.Play();
        }

        /// <summary>Motas de luna que orbitan al jugador (Beso de la luna).</summary>
        private static void Orbit(Transform caster, Color c, float duration, int count)
        {
            if (caster == null) return;
            Runner.StartCoroutine(OrbitCo(caster, c, duration, count));
        }

        private static IEnumerator OrbitCo(Transform caster, Color c, float duration, int count)
        {
            var motes = new GameObject[count];
            for (int i = 0; i < count; i++)
            {
                motes[i] = GlowMesh(PrimitiveType.Sphere, c);
                motes[i].transform.localScale = Vector3.one * 0.14f;
            }
            float t = 0f;
            while (t < duration && caster != null)
            {
                t += Time.deltaTime;
                for (int i = 0; i < count; i++)
                {
                    float a = t * 2.5f + i * Mathf.PI * 2f / count;
                    float h = 1f + 0.4f * Mathf.Sin(t * 3f + i);
                    motes[i].transform.position = caster.position + new Vector3(Mathf.Cos(a) * 0.8f, h, Mathf.Sin(a) * 0.8f);
                    Color cc = c; cc.a = duration - t < 0.5f ? (duration - t) * 2f : 1f;
                    Tint(motes[i], cc);
                }
                yield return null;
            }
            foreach (GameObject m in motes) Object.Destroy(m);
        }

        /// <summary>Domo oscuro que crece y se desvanece (Eclipse).</summary>
        private static void Dome(Vector3 at, float radius, Color c, float duration)
            => Runner.StartCoroutine(DomeCo(at, radius, c, duration));

        private static IEnumerator DomeCo(Vector3 at, float radius, Color c, float duration)
        {
            GameObject d = GlowMesh(PrimitiveType.Sphere, c);
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                d.transform.position = at;
                d.transform.localScale = Vector3.one * radius * 2f * Mathf.Sqrt(k);
                Color cc = c; cc.a = 0.35f * (1f - k);
                Tint(d, cc);
                yield return null;
            }
            Object.Destroy(d);
        }

        /// <summary>Cruz dorada que aparece y sube (¡Santiago!).</summary>
        private static void HolyCross(Vector3 at, float duration) => Runner.StartCoroutine(HolyCrossCo(at, duration));

        private static IEnumerator HolyCrossCo(Vector3 at, float duration)
        {
            GameObject v = GlowMesh(PrimitiveType.Cube, Gold);
            GameObject h = GlowMesh(PrimitiveType.Cube, Gold);
            float t = 0f;
            Camera cam = Camera.main;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                float s = Mathf.Min(1f, t / 0.2f);
                Vector3 p = at + Vector3.up * k * 1.2f;
                Quaternion face = cam != null ? Quaternion.LookRotation(p - cam.transform.position) : Quaternion.identity;
                v.transform.SetPositionAndRotation(p, face);
                h.transform.SetPositionAndRotation(p + face * Vector3.up * 0.35f, face);
                v.transform.localScale = new Vector3(0.25f, 1.8f, 0.05f) * s;
                h.transform.localScale = new Vector3(1.1f, 0.25f, 0.05f) * s;
                Color cc = Gold; cc.a = 1f - k * k;
                Tint(v, cc); Tint(h, cc);
                yield return null;
            }
            Object.Destroy(v); Object.Destroy(h);
        }

        /// <summary>Disco solar con rayos que gira sobre el jugador (Estandarte del sol).</summary>
        private static void SunDisc(Transform caster, float duration)
        {
            if (caster == null) return;
            Runner.StartCoroutine(SunDiscCo(caster, duration));
        }

        private static IEnumerator SunDiscCo(Transform caster, float duration)
        {
            GameObject disc = GlowMesh(PrimitiveType.Sphere, Sun);
            const int rays = 8;
            var lines = new LineRenderer[rays];
            for (int i = 0; i < rays; i++) lines[i] = NewLine("FxRayoSolar", 2, 0.12f, Sun, false);
            float t = 0f;
            while (t < duration && caster != null)
            {
                t += Time.deltaTime;
                float s = Mathf.Min(1f, t / 0.3f);
                Vector3 c = caster.position + Vector3.up * 2.7f;
                disc.transform.position = c;
                disc.transform.localScale = Vector3.one * 0.55f * s * (1f + 0.06f * Mathf.Sin(t * 5f));
                float fade = duration - t < 0.6f ? (duration - t) / 0.6f : 1f;
                Color dc = Sun; dc.a = 0.8f * fade; Tint(disc, dc);
                for (int i = 0; i < rays; i++)
                {
                    float a = t * 1.5f + i * Mathf.PI * 2f / rays;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    lines[i].SetPosition(0, c + dir * 0.35f * s);
                    lines[i].SetPosition(1, c + dir * (0.75f + 0.1f * Mathf.Sin(t * 8f + i)) * s);
                    Color lc = Sun; lc.a = fade; lines[i].startColor = lines[i].endColor = lc;
                }
                yield return null;
            }
            Object.Destroy(disc);
            foreach (LineRenderer l in lines) Object.Destroy(l.gameObject);
        }

        /// <summary>Llamas que salen del suelo alrededor durante un tiempo (Calor del mediodía).</summary>
        private static void Flames(Vector3 at, float radius, float duration)
        {
            var go = new GameObject("FxLlamas");
            go.transform.position = at + Vector3.up * 0.1f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = duration; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startColor = Fire;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 60f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = radius;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.y = new ParticleSystem.MinMaxCurve(1.5f, 3f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.4f), 0f), new GradientColorKey(Fire, 0.4f), new GradientColorKey(new Color(0.5f, 0.1f, 0.05f), 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive;
            ps.Play();

            var lgo = new GameObject("FxLuzLlamas");
            lgo.transform.SetParent(go.transform, false);
            lgo.transform.localPosition = Vector3.up;
            var l = lgo.AddComponent<Light>();
            l.color = Fire; l.range = radius + 3f; l.intensity = 2f; l.shadows = LightShadows.None;
            Object.Destroy(lgo, duration);
        }

        /// <summary>Chakana (cruz andina escalonada) de luz que gira en el suelo y se desvanece.</summary>
        private static void Chakana(Vector3 at, float size, Color c, float duration) => Runner.StartCoroutine(ChakanaCo(at, size, c, duration));

        private static IEnumerator ChakanaCo(Vector3 at, float size, Color c, float duration)
        {
            // contorno de la chakana en una cuadrícula de 6×6 (3 escalones por lado)
            Vector2[] shape =
            {
                new Vector2(-1, 3), new Vector2(1, 3), new Vector2(1, 2), new Vector2(2, 2), new Vector2(2, 1), new Vector2(3, 1),
                new Vector2(3, -1), new Vector2(2, -1), new Vector2(2, -2), new Vector2(1, -2), new Vector2(1, -3), new Vector2(-1, -3),
                new Vector2(-1, -2), new Vector2(-2, -2), new Vector2(-2, -1), new Vector2(-3, -1), new Vector2(-3, 1), new Vector2(-2, 1),
                new Vector2(-2, 2), new Vector2(-1, 2),
            };
            LineRenderer outer = NewLine("FxChakana", shape.Length, 0.12f * size, c, true);
            LineRenderer inner = NewLine("FxChakanaCentro", 24, 0.08f * size, c, true);
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                float grow = Mathf.Min(1f, t / 0.15f);
                Quaternion rot = Quaternion.Euler(0f, t * 60f, 0f);
                float s = size / 3f * grow;
                for (int i = 0; i < shape.Length; i++)
                    outer.SetPosition(i, at + rot * new Vector3(shape[i].x * s, 0f, shape[i].y * s));
                for (int i = 0; i < 24; i++)
                {
                    float a = i * Mathf.PI * 2f / 24f;
                    inner.SetPosition(i, at + rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * s * 0.9f);
                }
                Color cc = c; cc.a = 1f - k * k;
                outer.startColor = outer.endColor = cc; inner.startColor = inner.endColor = cc;
                yield return null;
            }
            Object.Destroy(outer.gameObject); Object.Destroy(inner.gameObject);
        }

        /// <summary>Haces de luz que bajan desde un punto (fe, sol).</summary>
        private static void LightRays(Vector3 from, int count, float length, Color c, float duration)
            => Runner.StartCoroutine(LightRaysCo(from, count, length, c, duration));

        private static IEnumerator LightRaysCo(Vector3 from, int count, float length, Color c, float duration)
        {
            var lines = new LineRenderer[count];
            var dirs = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                dirs[i] = (new Vector3(Mathf.Cos(a) * 0.5f, -1f, Mathf.Sin(a) * 0.5f)).normalized;
                lines[i] = NewLine("FxHazLuz", 2, 0.35f, c, false);
                lines[i].widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 1.4f));
            }
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                for (int i = 0; i < count; i++)
                {
                    lines[i].SetPosition(0, from);
                    lines[i].SetPosition(1, from + dirs[i] * length * Mathf.Min(1f, t / 0.2f));
                    Color cc = c; cc.a = 0.5f * (1f - k); lines[i].startColor = cc; cc.a = 0f; lines[i].endColor = cc;
                }
                yield return null;
            }
            foreach (LineRenderer l in lines) Object.Destroy(l.gameObject);
        }

        /// <summary>Columna de fuego que sube rápido (Golpe solar).</summary>
        private static void FirePillar(Vector3 at, float radius, float duration)
        {
            Burst(at + Vector3.up * 0.2f, Sun, 70, radius * 0.4f, 1f, duration, upward: 12f, size: 0.4f);
            Burst(at + Vector3.up * 0.2f, Fire, 90, radius * 0.6f, 1.5f, duration * 1.2f, upward: 9f, size: 0.5f);
        }

        /// <summary>Media luna gigante en el cielo (Mama Quilla).</summary>
        private static void MoonSigil(Vector3 at, float size, float duration) => Runner.StartCoroutine(MoonSigilCo(at, size, duration));

        private static IEnumerator MoonSigilCo(Vector3 at, float size, float duration)
        {
            const int seg = 20;
            LineRenderer lr = NewLine("FxLuna", seg, 0.25f * size, Silver, false);
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.1f));
            float t = 0f;
            Camera cam = Camera.main;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = t / duration;
                Quaternion face = cam != null ? Quaternion.LookRotation(at - cam.transform.position) : Quaternion.identity;
                for (int i = 0; i < seg; i++)
                {
                    float a = Mathf.Lerp(-140f, 140f, i / (float)(seg - 1)) * Mathf.Deg2Rad;
                    lr.SetPosition(i, at + face * new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * size);
                }
                Color cc = Silver; cc.a = Mathf.Min(1f, t / 0.2f) * (1f - k); lr.startColor = lr.endColor = cc;
                yield return null;
            }
            Object.Destroy(lr.gameObject);
        }

        // ---------- Temblor de cámara y destello de pantalla (solo si el efecto está cerca)

        public static void Shake(Vector3 at, float intensity, float duration)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float d = Vector3.Distance(cam.transform.position, at);
            float k = Mathf.Clamp01(1f - d / 30f);
            if (k <= 0f) return;
            FxCameraShake shake = cam.GetComponent<FxCameraShake>();
            if (shake == null) shake = cam.gameObject.AddComponent<FxCameraShake>();
            shake.Add(intensity * k, duration);
        }

        public static void ScreenFlash(Color c, float duration)
        {
            FxScreenFlash.Play(c, duration);
        }

        /// <summary>Cenit del Imperio: un sol baja del cielo y estalla en una gran onda de fuego.</summary>
        private static IEnumerator FallingSun(Vector3 at, float radius)
        {
            GameObject sun = GlowMesh(PrimitiveType.Sphere, Sun);
            var lgo = new GameObject("FxLuzSol");
            var l = lgo.AddComponent<Light>();
            l.color = Sun; l.range = radius * 2f; l.shadows = LightShadows.None;
            float t = 0f, fall = 0.45f;
            while (t < fall)
            {
                t += Time.deltaTime;
                float k = t / fall;
                Vector3 p = at + Vector3.up * Mathf.Lerp(14f, 0.5f, k * k);
                sun.transform.position = p;
                sun.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.2f, k);
                lgo.transform.position = p;
                l.intensity = Mathf.Lerp(1f, 6f, k);
                yield return null;
            }
            Object.Destroy(sun);
            Object.Destroy(lgo);
            Shake(at, 0.6f, 0.9f);
            ScreenFlash(new Color(1f, 0.75f, 0.3f), 0.5f);
            FirePillar(at, radius * 0.5f, 1.2f);
            Ring(at, 0.5f, radius * 1.2f, Fire, 1.0f, 1.2f);
            Ring(at, 0.5f, radius * 0.7f, Sun, 0.8f, 0.8f);
            Ring(at, 0.5f, radius * 0.45f, Fire, 0.6f, 0.5f);
            Burst(at + Vector3.up * 0.3f, Fire, 120, radius * 0.3f, 8f, 1.2f, upward: 3f, size: 0.3f);
            Burst(at + Vector3.up, Sun, 60, 0.5f, 4f, 1.5f, upward: 4f, size: 0.18f);
            Dome(at, radius * 0.6f, Fire, 0.5f);
            Flash(at + Vector3.up * 2f, Sun, radius * 2f, 8f, 0.9f);
        }
    }

    /// <summary>Temblor de cámara: se aplica después de que la cámara se mueve.</summary>
    [DefaultExecutionOrder(10000)]
    public class FxCameraShake : MonoBehaviour
    {
        private float _intensity, _until;

        public void Add(float intensity, float duration)
        {
            _intensity = Mathf.Max(_intensity * (Time.time < _until ? 1f : 0f), intensity);
            _until = Mathf.Max(_until, Time.time + duration);
        }

        // La cámara en tercera persona fija su posición en cada cuadro; el temblor se suma después.
        private void LateUpdate()
        {
            if (Time.time >= _until) { _intensity = 0f; return; }
            float k = (_until - Time.time);
            transform.position += Random.insideUnitSphere * _intensity * Mathf.Clamp01(k * 3f);
        }
    }

    /// <summary>Destello de pantalla completa (definitivos).</summary>
    public class FxScreenFlash : MonoBehaviour
    {
        private static FxScreenFlash _instance;
        private Color _color;
        private float _start, _duration;

        public static void Play(Color c, float duration)
        {
            if (_instance == null)
            {
                var go = new GameObject("FxDestello");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<FxScreenFlash>();
            }
            _instance._color = c; _instance._start = Time.time; _instance._duration = duration;
        }

        private void OnGUI()
        {
            float k = (Time.time - _start) / Mathf.Max(0.01f, _duration);
            if (k >= 1f) return;
            GUI.depth = -100;
            Color old = GUI.color;
            GUI.color = new Color(_color.r, _color.g, _color.b, 0.55f * (1f - k));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
