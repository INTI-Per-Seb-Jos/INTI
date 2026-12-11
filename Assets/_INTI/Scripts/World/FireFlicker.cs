using UnityEngine;

namespace INTI.World
{
    /// <summary>Hace parpadear la luz del fogón.</summary>
    public class FireFlicker : MonoBehaviour
    {
        private Light _light;
        private float _seed;
        private void Awake() { _light = GetComponent<Light>(); _seed = Random.value * 100f; }
        private void Update()
        {
            if (_light == null) return;
            float n = Mathf.PerlinNoise(_seed, Time.time * 3f);
            _light.intensity = 1.5f + n;
            transform.localScale = Vector3.one * (0.45f + n * 0.12f);
        }
    }
}
