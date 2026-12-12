using System.Collections.Generic;
using UnityEngine;

namespace BoneDead.Setma.Minimap
{
    public sealed class MapEditorMinimapData
    {
        public readonly struct Edge
        {
            public readonly Vector2 A, B;
            public Edge(Vector2 a, Vector2 b) { A = a; B = b; }
        }
        public readonly HashSet<Vector2Int> Floor = new HashSet<Vector2Int>();
        public readonly List<Edge> Edges = new List<Edge>();
        public float CellSize { get; private set; }
        public int FloorLayer { get; private set; }

        public bool Build(SetmaMapRoot root, int layer, out string error)
        {
            Floor.Clear(); Edges.Clear(); error = "";
            if (root == null) { error = "Assign Map Root."; return false; }
            if (root.transform.parent != null || Quaternion.Angle(root.transform.rotation, Quaternion.identity) > 0.01f || (root.transform.localScale - Vector3.one).sqrMagnitude > 0.00001f)
            { error = "Map Root must be unparented, rotation zero, scale one."; return false; }
            CellSize = root.CellSize; FloorLayer = layer;
            if (CellSize < 0.1f || float.IsNaN(CellSize) || float.IsInfinity(CellSize)) { error = "Invalid cell size."; return false; }
            var occupied = new HashSet<Vector3Int>();
            foreach (var block in root.GetComponentsInChildren<SetmaMapBlock>())
            {
                if (!block.gameObject.activeInHierarchy || block.transform.parent != root.transform) continue;
                occupied.Add(Vector3Int.FloorToInt(block.transform.localPosition / CellSize));
            }
            int clearance = Mathf.CeilToInt(1.8f / CellSize);
            foreach (var cell in occupied)
            {
                if (cell.y != layer) continue;
                bool blocked = false;
                for (int y = 1; y <= clearance; y++) if (occupied.Contains(cell + Vector3Int.up * y)) { blocked = true; break; }
                if (!blocked) Floor.Add(new Vector2Int(cell.x, cell.z));
            }
            BuildEdges();
            if (Floor.Count == 0) error = "Selected floor layer has no exposed walkable cells.";
            return true;
        }

        public void BuildEdges()
        {
            Edges.Clear();
            foreach (var cell in Floor)
            {
                var a = new Vector2(cell.x, cell.y) * CellSize;
                var b = a + Vector2.one * CellSize;
                if (!Floor.Contains(cell + Vector2Int.left)) Edges.Add(new Edge(a, new Vector2(a.x, b.y)));
                if (!Floor.Contains(cell + Vector2Int.right)) Edges.Add(new Edge(new Vector2(b.x, a.y), b));
                if (!Floor.Contains(cell + Vector2Int.down)) Edges.Add(new Edge(a, new Vector2(b.x, a.y)));
                if (!Floor.Contains(cell + Vector2Int.up)) Edges.Add(new Edge(new Vector2(a.x, b.y), b));
            }
        }
        public bool Contains(Vector2 point) => CellSize > 0f && Floor.Contains(Vector2Int.FloorToInt(point / CellSize));
        public static Vector2 Project(Vector2 point, Vector2 center, float yaw)
        {
            float angle = yaw * Mathf.Deg2Rad;
            Vector2 delta = point - center;
            return new Vector2(delta.x * Mathf.Cos(angle) - delta.y * Mathf.Sin(angle), delta.x * Mathf.Sin(angle) + delta.y * Mathf.Cos(angle));
        }
    }
}
