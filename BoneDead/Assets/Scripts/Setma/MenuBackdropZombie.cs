using UnityEngine;

namespace BoneDead.Setma
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class MenuBackdropZombie : MonoBehaviour
    {
        [SerializeField] private Sprite[] _frames;
        [SerializeField, Min(0.1f)] private float _frameRate = 3f;
        [SerializeField] private float _phase;
        private SpriteRenderer _renderer;
        private Vector3 _restPosition;

        public void Configure(Sprite[] frames, float phase)
        {
            _frames = frames;
            _phase = phase;
        }
        private void Awake()
        {
            _renderer = GetComponent<SpriteRenderer>();
            _restPosition = transform.localPosition;
        }
        private void Update()
        {
            if (_frames != null && _frames.Length > 0)
                _renderer.sprite = _frames[Mathf.FloorToInt((Time.time + _phase) * _frameRate) % _frames.Length];
            transform.localPosition = _restPosition + Vector3.up * (Mathf.Sin(Time.time * 1.4f + _phase) * 0.025f);
        }
    }
}
