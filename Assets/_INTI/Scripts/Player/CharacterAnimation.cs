using System.Collections.Generic;
using INTI.Combat;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace INTI.Player
{
    /// <summary>
    /// Avatar animado (sin Animator Controller: todo por código con Playables).
    ///
    ///  - Carga el modelo desde Resources (ej. "Models/Conquistador") y lo pone como hijo,
    ///    escondiendo la cápsula y las armas provisionales.
    ///  - Movimiento: Idle / Walk / Run / Fall según la velocidad real (funciona igual para
    ///    tu jugador y para los demás, sin enviar nada por la red).
    ///  - Acciones de una sola vez: ataques, esquiva, parry, magia, golpe recibido y muerte.
    ///    Las llaman PlayerAttack, PlayerDefense, PlayerMagic y Health.
    ///  - Bloqueo: pose mantenida mientras dure.
    ///
    /// Los nombres de las animaciones vienen del FBX (hechas en Blender):
    ///   Idle, Walk, Run, Fall, Light1, Light2, Light3, Heavy, Dodge, Parry, Block, Cast, CastUlt, Hit, Death
    /// </summary>
    public class CharacterAnimation : MonoBehaviour
    {
        [Header("Modelo")]
        [Tooltip("Ruta dentro de una carpeta Resources (sin .fbx).")]
        [SerializeField] private string modelResource = "Models/Conquistador";
        [SerializeField] private Vector3 modelOffset = new Vector3(0f, -1f, 0f);
        [Tooltip("Si el modelo aparece mirando hacia atrás, pon 180.")]
        [SerializeField] private float modelYaw = 0f;
        [Tooltip("Esconde la cápsula, la espada y la guardia provisionales.")]
        [SerializeField] private bool hidePlaceholders = true;

        [Header("Velocidades de las animaciones (m/s)")]
        [SerializeField] private float walkClipSpeed = 4f;
        [SerializeField] private float runClipSpeed = 7f;
        [SerializeField] private float runThreshold = 5.2f;
        [SerializeField] private float fade = 0.1f;

        private const int Idle = 0, Walk = 1, Run = 2, Fall = 3, Block = 4, Loops = 5;
        private static readonly string[] ActionNames =
            { "Light1", "Light2", "Light3", "Heavy", "Dodge", "Parry", "Cast", "CastUlt", "Hit", "Death",
              "Punch1", "Punch2", "Punch3", "PunchHeavy" };
        private int Count => Loops + ActionNames.Length;
        private static readonly string[] LoopNames = { "Idle", "Walk", "Run", "Fall", "Block" };

        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private readonly AnimationClipPlayable[] _loops = new AnimationClipPlayable[5];
        private readonly AnimationClip[] _loopClips = new AnimationClip[5];
        private readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();
        // Todas las acciones se crean y conectan al inicio (nunca se conecta nada "en caliente")
        private readonly AnimationClipPlayable[] _actions = new AnimationClipPlayable[ActionNames.Length];
        private int _current = -1;          // acción en curso (índice en ActionNames)
        private bool _hasAction => _current >= 0;
        private float _actionStart, _actionDuration;
        private bool _actionHolds;          // la muerte se queda en el último cuadro

        // Pose de descanso: después de que Unity anima, cada pieza vuelve a su articulación
        // (solo se usan las rotaciones; la cadera sí puede subir y bajar).
        private Transform[] _bones;
        private Vector3[] _restPos;
        private int _hips = -1;
        private Vector3 _hipsIdle;
        private bool _hipsIdleKnown;
        private Quaternion[] _restRot;
        private bool[] _isRigNode;          // raíz, nodo del esqueleto y malla: nunca se animan

        private float[] _weights;
        private Vector3 _lastPos;
        private float _speed, _vSpeed;
        private bool _blocking;
        private bool _dead;
        private Health _health;
        private Collider _collider;
        private bool _ready;

        public Transform Model { get; private set; }

        // Tinte (aviso de ataque del caníbal, aturdido, muerto)
        private readonly List<Material> _tintMats = new List<Material>();
        private readonly List<Color> _tintBase = new List<Color>();

        /// <summary>Elegir el modelo por código (aldeanos según su oficio, caníbales). Llamar antes de Start.</summary>
        public void Configure(string resource, Vector3 offset, float yaw = 0f)
        {
            modelResource = resource;
            modelOffset = offset;
            modelYaw = yaw;
        }

        /// <summary>Tiñe todo el modelo (amount 0..1). Devuelve false si no hay modelo.</summary>
        public bool Tint(Color c, float amount)
        {
            if (_tintMats.Count == 0) return false;
            for (int i = 0; i < _tintMats.Count; i++)
                if (_tintMats[i] != null) _tintMats[i].color = Color.Lerp(_tintBase[i], c, amount);
            return true;
        }

        public void ClearTint()
        {
            for (int i = 0; i < _tintMats.Count; i++)
                if (_tintMats[i] != null) _tintMats[i].color = _tintBase[i];
        }

        private void Start()
        {
            _health = GetComponent<Health>();
            _collider = GetComponent<Collider>();
            _lastPos = transform.position;
            if (_health != null) _health.HealthChanged += OnHealthChanged;
            Setup();
        }

        private void OnDestroy()
        {
            if (_health != null) _health.HealthChanged -= OnHealthChanged;
            if (_graph.IsValid()) _graph.Destroy();
        }

        // ------------------------------------------------------------------ Preparar modelo y animaciones

        private void Setup()
        {
            // ¿Ya hay un modelo puesto a mano como hijo? Se usa ese.
            Animator animator = null;
            foreach (Animator a in GetComponentsInChildren<Animator>(true))
                if (a.transform != transform) { animator = a; break; }

            if (animator == null)
            {
                GameObject prefab = Resources.Load<GameObject>(modelResource);
                if (prefab == null)
                {
                    Debug.LogWarning($"[CharacterAnimation] No encontré el modelo en Resources/{modelResource}");
                    return;
                }
                GameObject go = Instantiate(prefab, transform);
                go.name = prefab.name;
                go.transform.localPosition = modelOffset;
                go.transform.localRotation = Quaternion.Euler(0f, modelYaw, 0f);
                foreach (Collider c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
            }
            Model = animator.transform;
            animator.enabled = true;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Pose de descanso (antes de animar)
            _bones = Model.GetComponentsInChildren<Transform>(true);
            _restPos = new Vector3[_bones.Length];
            _restRot = new Quaternion[_bones.Length];
            _isRigNode = new bool[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _restPos[i] = _bones[i].localPosition;
                _restRot[i] = _bones[i].localRotation;
                if (_bones[i].name == "Hips") _hips = i;
            }
            // Nodos que no son huesos: la raíz del modelo, los padres de la cadera y las mallas
            if (_hips >= 0)
                for (Transform t = _bones[_hips].parent; t != null && t != transform; t = t.parent)
                    _isRigNode[System.Array.IndexOf(_bones, t)] = true;
            _isRigNode[0] = true;
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i].GetComponent<Renderer>() != null) _isRigNode[i] = true;

            foreach (AnimationClip clip in Resources.LoadAll<AnimationClip>(modelResource))
            {
                string n = clip.name;
                int bar = n.LastIndexOf('|');
                if (bar >= 0) n = n.Substring(bar + 1);
                if (!n.StartsWith("__preview__")) _clips[n] = clip;
            }
            if (_clips.Count == 0)
            {
                Debug.LogWarning("[CharacterAnimation] El modelo no trae animaciones (revisa Import Animation en el FBX).");
                return;
            }

            if (hidePlaceholders) HidePlaceholders();
            foreach (Renderer r in Model.GetComponentsInChildren<Renderer>())
                foreach (Material m in r.materials) { _tintMats.Add(m); _tintBase.Add(m.color); }

            _graph = PlayableGraph.Create("INTI_" + name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(_graph, "Anim", animator);
            _weights = new float[Count];
            _mixer = AnimationMixerPlayable.Create(_graph, Count);
            output.SetSourcePlayable(_mixer);

            for (int i = 0; i < LoopNames.Length; i++)
            {
                if (!_clips.TryGetValue(LoopNames[i], out AnimationClip c)) continue;
                _loopClips[i] = c;
                _loops[i] = AnimationClipPlayable.Create(_graph, c);
                _graph.Connect(_loops[i], 0, _mixer, i);
            }
            for (int a = 0; a < ActionNames.Length; a++)
            {
                if (!_clips.TryGetValue(ActionNames[a], out AnimationClip c)) continue;
                _actions[a] = AnimationClipPlayable.Create(_graph, c);
                _actions[a].Pause();
                _graph.Connect(_actions[a], 0, _mixer, Loops + a);
                _mixer.SetInputWeight(Loops + a, 0f);
            }
            _weights[Idle] = 1f;
            _mixer.SetInputWeight(Idle, 1f);
            _graph.Play();
            _ready = true;
        }

        private void HidePlaceholders()
        {
            MeshRenderer capsule = GetComponent<MeshRenderer>();
            if (capsule != null) capsule.enabled = false;
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "EspadaPlaceholder" || t.name == "ParryGuard" || (t.parent == transform && t.name == "ClubPivot"))
                {
                    foreach (Renderer r in t.GetComponentsInChildren<Renderer>()) r.forceRenderingOff = true;
                }
            }
        }

        // ------------------------------------------------------------------ API para el resto del juego

        /// <summary>Reproduce una animación una vez, ajustada para durar 'seconds' (0 = su duración real).</summary>
        public void PlayAction(string clipName, float seconds = 0f, bool hold = false)
        {
            if (!_ready || (_dead && clipName != "Death")) return;
            if (!_clips.TryGetValue(clipName, out AnimationClip clip)) return;

            int idx = System.Array.IndexOf(ActionNames, clipName);
            if (idx < 0 || !_actions[idx].IsValid()) return;
            AnimationClipPlayable p = _actions[idx];
            float duration = seconds > 0f ? seconds : clip.length;
            p.SetTime(0);
            p.SetSpeed(clip.length / Mathf.Max(0.05f, duration));
            p.Play();
            _current = idx;
            _actionStart = Time.time;
            _actionDuration = duration;
            _actionHolds = hold;

        }

        public void SetBlocking(bool on) => _blocking = on;

        /// <summary>Velocidades a las que caminan/corren las animaciones (animales).</summary>
        public void SetSpeeds(float walkClip, float runClip, float runAt)
        {
            walkClipSpeed = walkClip; runClipSpeed = runClip; runThreshold = runAt;
        }

        // Primera persona: la cabeza (y el casco) se encogen para que la cámara no los vea por dentro
        private bool _headHidden;
        private Transform _head;
        public void SetHeadHidden(bool hidden)
        {
            _headHidden = hidden;
            if (_head == null && Model != null)
                foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Head") { _head = t; break; }
            if (!hidden && _head != null) _head.localScale = Vector3.one;
        }

        /// <summary>Hueso de la cabeza (para poner la cámara en primera persona).</summary>
        public Transform Head
        {
            get
            {
                if (_head == null && Model != null)
                    foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Head") { _head = t; break; }
                return _head;
            }
        }

        // Objetos que se muestran/ocultan (la espada en la mano)
        private readonly Dictionary<string, GameObject> _props = new Dictionary<string, GameObject>();

        public void SetPropVisible(string propName, bool visible)
        {
            if (Model == null) return;
            if (!_props.TryGetValue(propName, out GameObject go))
            {
                go = null;
                foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
                    if (t.name == propName) { go = t.gameObject; break; }
                _props[propName] = go;
            }
            if (go != null && go.activeSelf != visible) go.SetActive(visible);
        }

        private void OnHealthChanged(float previous, float next)
        {
            if (next <= 0f && previous > 0f)
            {
                PlayAction("Death", 0.8f, hold: true);
                _dead = true;
            }
            else if (next > 0f && previous <= 0f)
            {
                _dead = false;               // reapareció
                _actionHolds = false;
                _actionDuration = 0f;
            }
            else if (next < previous && !_dead)
            {
                bool busy = _hasAction && Time.time - _actionStart < _actionDuration;
                if (!busy) PlayAction("Hit", 0.33f);
            }
        }

        // ------------------------------------------------------------------ Cada cuadro

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 delta = transform.position - _lastPos;
            _lastPos = transform.position;
            float planar = new Vector3(delta.x, 0f, delta.z).magnitude / dt;
            if (planar > 30f) planar = 0f; // teletransporte (reaparecer)
            _speed = Mathf.Lerp(_speed, planar, 1f - Mathf.Exp(-10f * dt));
            _vSpeed = Mathf.Lerp(_vSpeed, delta.y / dt, 1f - Mathf.Exp(-10f * dt));

            if (!_ready) return;

            // 1) Arreglar la pose que Unity acaba de calcular: piezas pegadas a su articulación
            FixPositions();

            // 2) Pesos para el próximo cuadro
            bool grounded = IsGrounded();
            float[] target = new float[Count];
            bool actionOn = _hasAction && (_actionHolds || Time.time - _actionStart < _actionDuration - fade * 0.5f);
            if (actionOn) target[Loops + _current] = 1f;
            else if (_blocking && _loops[Block].IsValid()) target[Block] = 1f;
            else if (!grounded && Mathf.Abs(_vSpeed) > 2f && _loops[Fall].IsValid()) target[Fall] = 1f;
            else if (_speed < 0.3f) target[Idle] = 1f;
            else if (_speed < runThreshold)
            {
                float k = Mathf.InverseLerp(0.3f, 1.5f, _speed);
                target[Idle] = 1f - k; target[Walk] = k;
            }
            else
            {
                float k = Mathf.InverseLerp(runThreshold, runThreshold + 1f, _speed);
                target[Walk] = 1f - k; target[Run] = k;
            }

            float step = dt / Mathf.Max(0.01f, fade);
            float total = 0f;
            for (int i = 0; i < Count; i++)
            {
                _weights[i] = Mathf.MoveTowards(_weights[i], target[i], step);
                if (i < Loops && !_loops[i].IsValid()) _weights[i] = 0f;
                if (i >= Loops && !_actions[i - Loops].IsValid()) _weights[i] = 0f;
                total += _weights[i];
            }
            if (total <= 0.001f) { _weights[Idle] = 1f; total = 1f; }
            for (int i = 0; i < Count; i++) _mixer.SetInputWeight(i, _weights[i] / total);

            // Ritmo del paso según la velocidad real y repetición de los ciclos
            if (_loops[Walk].IsValid()) _loops[Walk].SetSpeed(Mathf.Clamp(_speed / walkClipSpeed, 0.5f, 1.6f));
            if (_loops[Run].IsValid()) _loops[Run].SetSpeed(Mathf.Clamp(_speed / runClipSpeed, 0.7f, 1.5f));
            for (int i = 0; i < 5; i++)
            {
                if (!_loops[i].IsValid()) continue;
                double len = _loopClips[i].length;
                double t = _loops[i].GetTime();
                if (len > 0 && t > len) _loops[i].SetTime(t % len);
            }

            // La muerte se congela en su último cuadro
            if (_hasAction && _actionHolds)
            {
                AnimationClipPlayable p = _actions[_current];
                double len = p.GetAnimationClip().length;
                if (p.GetTime() >= len) { p.SetTime(len); p.Pause(); }
            }
            if (_headHidden && Head != null) _head.localScale = Vector3.one * 0.001f;

            // Acciones que ya no se ven: en pausa (no gastan)
            for (int a = 0; a < ActionNames.Length; a++)
                if (_actions[a].IsValid() && a != _current && _weights[Loops + a] <= 0f && _actions[a].GetPlayState() == PlayState.Playing)
                    _actions[a].Pause();
        }

        private void FixPositions()
        {
            if (_bones == null) return;
            Vector3 hipsAnimated = _hips >= 0 ? _bones[_hips].localPosition : Vector3.zero;

            // Altura "normal" de la cadera según Unity: se mide mientras está quieto en Idle
            if (_hips >= 0 && !_hipsIdleKnown && _weights[Idle] >= 0.999f && Time.time > 0.2f)
            {
                _hipsIdle = hipsAnimated;
                _hipsIdleKnown = true;
            }

            for (int b = 0; b < _bones.Length; b++)
            {
                _bones[b].localPosition = _restPos[b];
                if (_isRigNode[b]) _bones[b].localRotation = _restRot[b];
            }

            if (_hips >= 0 && _hipsIdleKnown)
            {
                Vector3 offset = Vector3.ClampMagnitude(hipsAnimated - _hipsIdle, 1.0f);
                _bones[_hips].localPosition = _restPos[_hips] + offset;
            }
        }

        private bool IsGrounded()
        {
            Vector3 origin = _collider != null
                ? new Vector3(_collider.bounds.center.x, _collider.bounds.min.y + 0.1f, _collider.bounds.center.z)
                : transform.position + Vector3.up * 0.1f;
            return Physics.Raycast(origin, Vector3.down, 0.35f, ~0, QueryTriggerInteraction.Ignore);
        }
    }
}
