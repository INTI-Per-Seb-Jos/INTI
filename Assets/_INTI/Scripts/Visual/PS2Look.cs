using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace INTI.Visual
{
    /// <summary>
    /// Sprint 24: estilo PS2 — "fantasía algo tétrica, pero bella como Valheim,
    /// con niebla, luz cálida y cielos amplios" (GDD).
    ///
    ///  - Baja resolución interna con píxeles nítidos (como una PS2 en una pantalla grande).
    ///  - Sin antialiasing.
    ///  - Niebla que cambia de color con la hora (cálida de día, rojiza al atardecer, azul de noche).
    ///  - Postprocesado: color cálido y algo apagado, viñeta, grano y un poco de brillo.
    ///  F3: activar / desactivar para comparar.
    ///
    /// Se agrega solo al iniciar (no hace falta ponerlo en la escena). Al salir del juego o del
    /// Play devuelve la configuración de URP como estaba, para no modificar el proyecto.
    /// Lo que falta para el look completo (vértices que "tiemblan", texturas de baja resolución)
    /// va en los materiales y shaders que haga Sebastiam.
    /// </summary>
    public class PS2Look : MonoBehaviour
    {
        public static PS2Look Instance { get; private set; }

        [Header("Resolución")]
        [Range(0.2f, 1f)] public float renderScale = 0.45f;

        [Header("Niebla")]
        public float fogDensity = 0.016f;
        public Color fogDay = new Color(0.78f, 0.74f, 0.66f);
        public Color fogDusk = new Color(0.82f, 0.52f, 0.36f);
        public Color fogNight = new Color(0.11f, 0.12f, 0.19f);
        [Tooltip("El cielo toma el color de la niebla (como en PS2): no hay cielo negro al atardecer.")]
        public bool skyFromFog = true;

        [Header("Color")]
        public Color tint = new Color(1f, 0.94f, 0.85f);
        [Range(-100f, 100f)] public float saturation = -18f;
        [Range(-100f, 100f)] public float contrast = 12f;

        private bool _enabled = true;
        private UniversalRenderPipelineAsset _urp;
        private float _origScale;
        private UpscalingFilterSelection _origFilter;
        private int _origMsaa;
        private bool _origFog;
        private Volume _volume;
        private Camera _skyCam;
        private CameraClearFlags _skyOrigFlags;
        private Color _skyOrigColor;
        private VolumeProfile _profile;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("PS2Look");
            DontDestroyOnLoad(go);
            go.AddComponent<PS2Look>();
        }

        private void Awake()
        {
            Instance = this;
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp != null)
            {
                _origScale = _urp.renderScale;
                _origFilter = _urp.upscalingFilter;
                _origMsaa = _urp.msaaSampleCount;
            }
            _origFog = RenderSettings.fog;
            BuildVolume();
            Apply(true);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame) Apply(!_enabled);

            // Asegura postprocesado en la cámara (puede cambiar al cargar escenas)
            Camera cam = Camera.main;
            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null && data.renderPostProcessing != _enabled) data.renderPostProcessing = _enabled;
            }

            if (_enabled) UpdateFog();
        }

        private void Apply(bool on)
        {
            _enabled = on;
            if (_urp != null)
            {
                _urp.renderScale = on ? renderScale : _origScale;
                _urp.upscalingFilter = on ? UpscalingFilterSelection.Point : _origFilter;
                _urp.msaaSampleCount = on ? 1 : _origMsaa;
            }
            RenderSettings.fog = on || _origFog;
            if (on)
            {
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = fogDensity;
            }
            if (_volume != null) _volume.enabled = on;
            if (!on) RestoreSky();
        }

        private void UpdateFog()
        {
            float h = GameWorld.Instance != null ? GameWorld.Instance.Hour : 12f;
            Color c;
            if (h >= 7f && h < 17f) c = fogDay;
            else if (h >= 17f && h < 19.5f) c = Color.Lerp(fogDay, fogDusk, Mathf.InverseLerp(17f, 18.5f, h));
            else if (h >= 19.5f && h < 21f) c = Color.Lerp(fogDusk, fogNight, Mathf.InverseLerp(19.5f, 21f, h));
            else if (h >= 5f && h < 7f) c = Color.Lerp(fogNight, fogDusk, Mathf.InverseLerp(5f, 6f, h)) * 0.5f + fogDay * Mathf.InverseLerp(6f, 7f, h) * 0.5f;
            else c = fogNight;

            RenderSettings.fogColor = c;
            RenderSettings.fogDensity = fogDensity * (h >= 21f || h < 5f ? 1.6f : 1f); // más espesa de noche

            Camera cam = Camera.main;
            if (cam == null) return;
            if (skyFromFog)
            {
                if (cam != _skyCam)
                {
                    RestoreSky();
                    _skyCam = cam;
                    _skyOrigFlags = cam.clearFlags;
                    _skyOrigColor = cam.backgroundColor;
                }
                cam.clearFlags = CameraClearFlags.SolidColor;
            }
            if (cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = c;
        }

        private void RestoreSky()
        {
            if (_skyCam == null) return;
            _skyCam.clearFlags = _skyOrigFlags;
            _skyCam.backgroundColor = _skyOrigColor;
            _skyCam = null;
        }

        private void BuildVolume()
        {
            var go = new GameObject("PS2Look_Volume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 50f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _volume.sharedProfile = _profile;

            ColorAdjustments ca = _profile.Add<ColorAdjustments>(true);
            ca.colorFilter.Override(tint);
            ca.saturation.Override(saturation);
            ca.contrast.Override(contrast);

            Vignette v = _profile.Add<Vignette>(true);
            v.intensity.Override(0.32f);
            v.smoothness.Override(0.45f);

            FilmGrain g = _profile.Add<FilmGrain>(true);
            g.intensity.Override(0.22f);

            Bloom b = _profile.Add<Bloom>(true);
            b.threshold.Override(0.95f);
            b.intensity.Override(0.35f);
        }

        // Devolver URP como estaba (importante en el editor: si no, quedaría guardado en el asset)
        private void Restore()
        {
            if (_urp == null) return;
            _urp.renderScale = _origScale;
            _urp.upscalingFilter = _origFilter;
            _urp.msaaSampleCount = _origMsaa;
            RenderSettings.fog = _origFog;
            RestoreSky();
        }

        private void OnApplicationQuit() => Restore();
        private void OnDestroy() => Restore();
    }
}
