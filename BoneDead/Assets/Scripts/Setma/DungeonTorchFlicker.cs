using UnityEngine;

namespace BoneDead.Setma
{
    [RequireComponent(typeof(Light))]
    public sealed class DungeonTorchFlicker : MonoBehaviour
    {
        [Header("Torch light")]
        [SerializeField, Min(0f)] private float _baseIntensity = 4f;
        [SerializeField, Range(0f, 0.5f)] private float _variation = 0.16f;
        [SerializeField, Min(0.1f)] private float _speed = 4f;
        [SerializeField] private float _seed;
        private Light _light;

        public void Configure(float baseIntensity, float seed)
        {
            _baseIntensity = baseIntensity;
            _seed = seed;
        }

        private void Awake() => _light = GetComponent<Light>();

        private void Update()
        {
            float noise = Mathf.PerlinNoise(_seed, Time.time * _speed);
            _light.intensity = _baseIntensity * (1f + (noise * 2f - 1f) * _variation);
        }

        private void OnDisable()
        {
            if (_light != null) _light.intensity = _baseIntensity;
        }
    }
}
