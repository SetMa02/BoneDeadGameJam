using UnityEngine;

namespace BoneDead.Setma
{
    [DisallowMultipleComponent]
    public sealed class SetmaMapRoot : MonoBehaviour
    {
        [SerializeField, HideInInspector] private float _cellSize = 1f;
        public float CellSize => _cellSize;
        public void Initialize(float cellSize) => _cellSize = Mathf.Max(0.1f, cellSize);
    }
}
