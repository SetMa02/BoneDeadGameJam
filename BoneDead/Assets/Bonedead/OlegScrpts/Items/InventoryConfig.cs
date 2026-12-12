using UnityEngine;

namespace Bonedead
{
    /// Inventory rules and the list of every item definition in the game (the id -> asset lookup).
    [CreateAssetMenu(menuName = "Bonedead/Inventory Config")]
    public class InventoryConfig : ScriptableObject
    {
        [Tooltip("Pockets per player (P1 and P2 each get this many; every player may use all of them). The two weapon slots are extra.")]
        [Min(1)] public int PocketsPerPlayer = 2;
        [Tooltip("Max distance from the head to an item that can be picked up.")]
        public float PickupDistance = 2.5f;
        [Tooltip("Half-angle of the aim cone (degrees) used to pick the item the chimera looks at.")]
        public float AimConeAngle = 30f;
        [Tooltip("How far in front of the body a dropped item appears.")]
        public float DropDistance = 1.2f;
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
