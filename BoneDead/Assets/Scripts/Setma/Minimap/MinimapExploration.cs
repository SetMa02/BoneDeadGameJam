using System.Collections.Generic;
using UnityEngine;

namespace BoneDead.Setma.Minimap
{
    public sealed class MinimapExploration
    {
        private readonly Dictionary<Vector2Int, float> _seen = new Dictionary<Vector2Int, float>();
        private Vector2 _min, _max;
        public float Resolution { get; private set; } = 0.75f;
        public int ExploredCount => _seen.Count;

        public void Configure(MapEditorMinimapData data, float resolution)
        {
            _seen.Clear();
            Resolution = Mathf.Clamp(resolution, 0.5f, 3f);
            _min = new Vector2(float.MaxValue, float.MaxValue);
            _max = new Vector2(float.MinValue, float.MinValue);
            foreach (var cell in data.Floor)
            {
                Vector2 a = new Vector2(cell.x, cell.y) * data.CellSize;
                _min = Vector2.Min(_min, a - Vector2.one * Resolution);
                _max = Vector2.Max(_max, a + Vector2.one * (data.CellSize + Resolution));
            }
        }
        public void Clear() => _seen.Clear();

        public void Reveal(Vector2 center, float radius, float now)
        {
            if (radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius)) return;
            radius = Mathf.Min(radius, Resolution * 128f);
            var min = Vector2Int.FloorToInt(Vector2.Max(center - Vector2.one * radius, _min) / Resolution);
            var max = Vector2Int.FloorToInt(Vector2.Min(center + Vector2.one * radius, _max) / Resolution);
            for (int y = min.y; y <= max.y; y++)
                for (int x = min.x; x <= max.x; x++)
                {
                    var key = new Vector2Int(x, y);
                    Vector2 point = ((Vector2)key + Vector2.one * 0.5f) * Resolution;
                    if ((point - center).sqrMagnitude > radius * radius || _seen.ContainsKey(key)) continue;
                    if (_seen.Count >= 200000) return;
                    _seen.Add(key, now);
                }
        }

        public float Visibility(Vector2 point, Vector2 center, float radius, float now, float fade, float exploredBrightness)
        {
            if (!_seen.TryGetValue(Vector2Int.FloorToInt(point / Resolution), out float time)) return 0f;
            float reveal = fade <= 0f ? 1f : Mathf.Clamp01((now - time) / fade);
            float brightness = (point - center).sqrMagnitude <= radius * radius ? 1f : Mathf.Clamp01(exploredBrightness);
            return reveal * brightness;
        }
    }
}
