using UnityEngine;

namespace Bonedead
{
    /// Inventory rules and the list of every item definition in the game (the id -> asset lookup).
    [CreateAssetMenu(menuName = "Bonedead/Inventory Config")]
    public class InventoryConfig : ScriptableObject
    {
        [Tooltip("Shared inventory grid (both players use every cell, one item per cell). The two weapon slots are extra.")]
        [Min(1)] public int GridColumns = 4;
        [Min(1)] public int GridRows = 4;
        [Tooltip("Max distance from the head to an item that can be picked up.")]
        public float PickupDistance = 2.5f;
        [Tooltip("Half-angle of the aim cone (degrees) used to pick the item the chimera looks at.")]
        public float AimConeAngle = 30f;
        [Tooltip("Extra pickup range the server allows, because the client's view of a moving body lags a little.")]
        public float PickupLagTolerance = 0.3f;

        [Header("Drop (from the body's DropOrigin, along the shared view)")]
        [Tooltip("Preferred distance from DropOrigin along the view. A wall closer than this pulls the item in.")]
        public float DropDistance = 1f;
        [Tooltip("Closest allowed spot (must clear the body). Less free room than this = the drop is refused.")]
        public float DropMinDistance = 0.55f;
        [Tooltip("Speed along the view given to a dropped item (0 = it just falls).")]
        public float DropThrowSpeed = 0f;
        [Tooltip("What blocks sight lines, drop sweeps and drop spots. World items themselves sit on Ignore Raycast.")]
        public LayerMask ObstacleLayers = Physics.DefaultRaycastLayers;
        [Tooltip("Every item definition. Ids must be unique.")]
        public ItemDefinition[] Items = new ItemDefinition[0];

        public ItemDefinition Find(ushort id)
        {
            if (id == 0) return null;
            foreach (var d in Items) if (d != null && d.Id == id) return d;
            return null;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            for (int i = 0; i < Items.Length; i++)
                for (int j = i + 1; j < Items.Length; j++)
                    if (Items[i] != null && Items[j] != null && Items[i].Id == Items[j].Id)
                        Debug.LogError($"[Bonedead] Item id {Items[i].Id} used by both {Items[i].name} and {Items[j].name}", this);
        }
#endif
    }
}
