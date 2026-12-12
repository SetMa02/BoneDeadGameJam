using System.Collections.Generic;
using UnityEngine;

namespace BoneDead.Setma.Minimap
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CircularMinimapGraphic : UnityEngine.UI.MaskableGraphic
    {
        private MapEditorMinimapData _data;
        private MinimapExploration _fog;
        private readonly List<Vector2> _enemies = new List<Vector2>();
        private Vector2 _center;
        private float _yaw, _viewRadius, _revealRadius, _now, _fade, _explored, _lineWidth, _playerSize, _enemySize;
        private bool _visible;

        public void Present(MapEditorMinimapData data, MinimapExploration fog, Vector2 center, float yaw,
            float viewRadius, float revealRadius, float now, float fade, float explored, float lineWidth,
            float playerSize, float enemySize, List<Vector2> enemies, bool visible)
        {
            _data = data; _fog = fog; _center = center; _yaw = yaw;
            _viewRadius = viewRadius; _revealRadius = revealRadius; _now = now; _fade = fade; _explored = explored;
            _lineWidth = lineWidth; _playerSize = playerSize; _enemySize = enemySize; _visible = visible;
            _enemies.Clear(); if (enemies != null) _enemies.AddRange(enemies);
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
        {
            vh.Clear();
            if (!_visible || _data == null || _fog == null || _viewRadius <= 0f) return;
            float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f - 2f;
            if (radius < 2f) return;
            Vector2 origin = rectTransform.rect.center;
            Circle(vh, origin, radius, new Color(0.015f, 0.021f, 0.03f, 0.96f), origin, radius, 96);
            float scale = (radius - 3f) / _viewRadius;
            foreach (var edge in _data.Edges)
            {
                Vector2 a = MapEditorMinimapData.Project(edge.A, _center, _yaw) * scale;
                Vector2 b = MapEditorMinimapData.Project(edge.B, _center, _yaw) * scale;
                if (!ClipLine(ref a, ref b, radius - _lineWidth)) continue;
                int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(edge.A, edge.B) / (_fog.Resolution * 0.5f)));
                for (int part = 0; part < pieces; part++)
                {
                    if (vh.currentVertCount > 63000) break;
                    Vector2 p = Vector2.Lerp(edge.A, edge.B, (float)part / pieces);
                    Vector2 q = Vector2.Lerp(edge.A, edge.B, (float)(part + 1) / pieces);
                    float alpha = _fog.Visibility((p + q) * 0.5f, _center, _revealRadius, _now, _fade, _explored);
                    if (alpha <= 0f) continue;
                    Vector2 start = MapEditorMinimapData.Project(p, _center, _yaw) * scale;
                    Vector2 end = MapEditorMinimapData.Project(q, _center, _yaw) * scale;
                    if (!ClipLine(ref start, ref end, radius - _lineWidth)) continue;
                    Line(vh, origin + start, origin + end, _lineWidth, new Color(1f, 1f, 1f, alpha));
                }
            }
            foreach (var enemy in _enemies)
            {
                if ((enemy - _center).sqrMagnitude > _revealRadius * _revealRadius) continue;
                Vector2 point = MapEditorMinimapData.Project(enemy, _center, _yaw) * scale;
                if (point.sqrMagnitude > (radius - 3f) * (radius - 3f)) continue;
                Circle(vh, origin + point, _enemySize * 0.5f, new Color(1f, 0.15f, 0.12f), origin, radius - 3f, 16);
            }
            Circle(vh, origin, _playerSize * 0.5f, new Color(0.15f, 1f, 0.35f), origin, radius, 20);
            for (int i = 0; i < 96; i++)
            {
                float a = i * Mathf.PI * 2f / 96f, b = (i + 1) * Mathf.PI * 2f / 96f;
                Line(vh, origin + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius - 1f),
                    origin + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * (radius - 1f), 1.5f, new Color(0.75f, 0.82f, 0.85f, 0.9f));
            }
        }

        public static bool ClipLine(ref Vector2 a, ref Vector2 b, float radius)
        {
            Vector2 d = b - a; float aa = Vector2.Dot(d, d);
            if (aa < 0.000001f) return a.sqrMagnitude <= radius * radius;
            float bb = 2f * Vector2.Dot(a, d), cc = a.sqrMagnitude - radius * radius;
            float disc = bb * bb - 4f * aa * cc;
            if (disc < 0f) return false;
            float root = Mathf.Sqrt(disc);
            float lo = Mathf.Max(0f, (-bb - root) / (2f * aa));
            float hi = Mathf.Min(1f, (-bb + root) / (2f * aa));
            if (lo > hi) return false;
            Vector2 original = a; a = original + d * lo; b = original + d * hi; return true;
        }
        private static void Vertex(UnityEngine.UI.VertexHelper vh, Vector2 p, Color color) => vh.AddVert(p, color, new Vector2(0.5f, 0.5f));
        private static void Line(UnityEngine.UI.VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            if ((a - b).sqrMagnitude < 0.000001f) return;
            Vector2 n = new Vector2(-(b - a).y, (b - a).x).normalized * width * 0.5f;
            int i = vh.currentVertCount;
            Vertex(vh, a - n, color); Vertex(vh, a + n, color); Vertex(vh, b + n, color); Vertex(vh, b - n, color);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
        private static void Circle(UnityEngine.UI.VertexHelper vh, Vector2 center, float size, Color color, Vector2 clipCenter, float clipRadius, int segments)
        {
            int start = vh.currentVertCount;
            Vertex(vh, center, color);
            for (int n = 0; n <= segments; n++)
            {
                float angle = n * Mathf.PI * 2f / segments;
                Vector2 p = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size;
                Vector2 delta = p - clipCenter;
                if (delta.sqrMagnitude > clipRadius * clipRadius) p = clipCenter + delta.normalized * clipRadius;
                Vertex(vh, p, color);
                if (n > 0) vh.AddTriangle(start, start + n, start + n + 1);
            }
        }
    }
}
