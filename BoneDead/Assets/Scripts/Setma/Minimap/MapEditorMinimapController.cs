using System.Collections.Generic;
using UnityEngine;

namespace BoneDead.Setma.Minimap
{
    public sealed class MapEditorMinimapController : MonoBehaviour
    {
        [Header("MapEditor")]
        [SerializeField] private SetmaMapRoot _mapRoot;
        [SerializeField] private int _floorLayer;
        [SerializeField] private CircularMinimapGraphic _graphic;
        [SerializeField] private RectTransform _frame;
        [Header("Layout (1920x1080 reference pixels)")]
        [SerializeField, Range(120f, 500f)] private float _diameter = 260f;
        [SerializeField] private Vector2 _padding = new Vector2(24f, 24f);
        [SerializeField, Min(1f)] private float _viewRadius = 25f;
        [SerializeField, Range(1f, 6f)] private float _lineWidth = 1.5f;
        [SerializeField, Range(3f, 18f)] private float _playerDotSize = 9f;
        [SerializeField, Range(3f, 18f)] private float _enemyDotSize = 7f;
        [Header("Fog of war (world metres)")]
        [SerializeField, Range(0.5f, 64f)] private float _revealRadius = 12f;
        [SerializeField, Range(0.5f, 3f)] private float _explorationResolution = 0.75f;
        [SerializeField, Range(0f, 2f)] private float _fogFadeDuration = 0.4f;
        [SerializeField, Range(0.05f, 0.8f)] private float _exploredBrightness = 0.3f;
        [SerializeField, Range(2f, 30f)] private float _updateRate = 10f;
        private readonly MapEditorMinimapData _data = new MapEditorMinimapData();
        private readonly MinimapExploration _fog = new MinimapExploration();
        private readonly List<Vector2> _enemies = new List<Vector2>();
        private Bonedead.SharedBody _body;
        private SetmaMapRoot _builtRoot;
        private int _builtLayer;
        private float _builtResolution, _nextUpdate;
        private bool _valid;
        public string Status { get; private set; }
        public MapEditorMinimapData Data => _data;

        public void Configure(SetmaMapRoot root, CircularMinimapGraphic graphic, RectTransform frame)
        { _mapRoot = root; _graphic = graphic; _frame = frame; ApplyLayout(); RebuildMap(); }

        private void OnEnable() { _body = null; _enemies.Clear(); _nextUpdate = 0f; ApplyLayout(); RebuildMap(); }
        private void OnDisable()
        {
            _body = null; _fog.Clear(); _enemies.Clear();
            if (_graphic != null) _graphic.Present(null, null, Vector2.zero, 0f, 1f, 1f, 0f, 0f, 0f, 1f, 1f, 1f, null, false);
        }
        private static float Safe(float value, float fallback, float min, float max) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
        private void OnValidate()
        {
            _diameter = Safe(_diameter, 260f, 120f, 500f);
            _viewRadius = Safe(_viewRadius, 25f, 1f, 200f);
            _revealRadius = Safe(_revealRadius, 12f, 0.5f, 64f);
            _explorationResolution = Safe(_explorationResolution, 0.75f, 0.5f, 3f);
            _fogFadeDuration = Safe(_fogFadeDuration, 0.4f, 0f, 2f);
            _exploredBrightness = Safe(_exploredBrightness, 0.3f, 0.05f, 0.8f);
            _updateRate = Safe(_updateRate, 10f, 2f, 30f);
            _lineWidth = Safe(_lineWidth, 1.5f, 1f, 6f);
            _playerDotSize = Safe(_playerDotSize, 9f, 3f, 18f);
            _enemyDotSize = Safe(_enemyDotSize, 7f, 3f, 18f);
            _padding.x = Safe(_padding.x, 24f, 0f, 500f); _padding.y = Safe(_padding.y, 24f, 0f, 500f);
            _nextUpdate = 0f;
        }
        public void ApplyLayout()
        {
            if (_frame == null) return;
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(0f, 1f);
            _frame.anchoredPosition = new Vector2(_padding.x, -_padding.y);
            _frame.sizeDelta = Vector2.one * _diameter;
            if (_graphic != null) _graphic.rectTransform.sizeDelta = Vector2.one * _diameter;
        }
        [ContextMenu("Rebuild MapEditor Minimap")]
        public void RebuildMap()
        {
            _valid = _data.Build(_mapRoot, _floorLayer, out string error);
            Status = error.Length > 0 ? error : $"Floor cells: {_data.Floor.Count}, outline edges: {_data.Edges.Count}";
            _fog.Configure(_data, _explorationResolution);
            _builtRoot = _mapRoot; _builtLayer = _floorLayer; _builtResolution = _explorationResolution;
            _nextUpdate = 0f;
        }
        [ContextMenu("Reset Exploration")]
        public void ResetExploration() { _fog.Clear(); _nextUpdate = 0f; }

        private void LateUpdate()
        {
            if (_graphic == null) return;
            ApplyLayout();
            if (_builtRoot != _mapRoot || _builtLayer != _floorLayer || _builtResolution != _explorationResolution) RebuildMap();
            var body = Bonedead.SharedBody.Instance;
            bool visible = _valid && _mapRoot != null && body != null && body.IsSpawned && body.Head != null;
            if (body != _body) { _body = body; ResetExploration(); _enemies.Clear(); }
            if (!visible)
            {
                _graphic.Present(_data, _fog, Vector2.zero, 0f, _viewRadius, _revealRadius, Time.unscaledTime, _fogFadeDuration,
                    _exploredBrightness, _lineWidth, _playerDotSize, _enemyDotSize, null, false);
                return;
            }
            Vector3 local = body.transform.position - _mapRoot.transform.position;
            Vector2 center = new Vector2(local.x, local.z);
            float now = Time.unscaledTime;
            if (now >= _nextUpdate)
            {
                _nextUpdate = now + 1f / _updateRate;
                _fog.Reveal(center, _revealRadius, now);
            }
            _enemies.Clear();
            float height = _mapRoot.transform.position.y + (_floorLayer + 1) * _data.CellSize;
            foreach (var zombie in Bonedead.ZombieAI.All)
            {
                if (zombie == null || !zombie.IsSpawned || !zombie.Alive || Mathf.Abs(zombie.transform.position.y - height) > 1.8f) continue;
                Vector3 p = zombie.transform.position - _mapRoot.transform.position;
                Vector2 point = new Vector2(p.x, p.z);
                if ((point - center).sqrMagnitude <= _revealRadius * _revealRadius) _enemies.Add(point);
            }
            _graphic.Present(_data, _fog, center, body.Head.eulerAngles.y, _viewRadius, _revealRadius, now, _fogFadeDuration,
                _exploredBrightness, _lineWidth, _playerDotSize, _enemyDotSize, _enemies, true);
        }
    }
}
