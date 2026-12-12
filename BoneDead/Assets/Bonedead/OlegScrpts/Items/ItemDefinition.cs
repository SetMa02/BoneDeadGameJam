using System;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    public enum ItemKind : byte { Sword = 1, Shield = 2, Spellbook = 3, HealthPotion = 4, ManaPotion = 5 }

    /// Shared, read-only description of a kind of item (e.g. "Sword"). Never stores who holds it:
    /// runtime state lives in ItemInstance values on the server. Assets: Assets/Bonedead/Items.
    [CreateAssetMenu(menuName = "Bonedead/Item Definition")]
    public class ItemDefinition : ScriptableObject
    {
        [Tooltip("Stable id sent over the network. Unique, never reuse or renumber (0 = no item).")]
        public ushort Id;
        public string DisplayName = "Item";
        public ItemKind Kind;
        [Tooltip("Inventory slot icon; also the floating picture of the item in the world.")]
        public Sprite Icon;
        [Tooltip("Drawn over the LEFT hand while equipped there.")]
        public Sprite LeftHandSprite;
        [Tooltip("Drawn over the RIGHT hand while equipped there.")]
        public Sprite RightHandSprite;
        [Tooltip("Timings of what the hand does with this item.")]
        public ItemBehaviourConfig Behaviour;
        [Tooltip("Size of the in-hand picture relative to HandsOverlay.ItemHeight (a potion is smaller than a shield).")]
        public float HandScale = 1f;

        public Sprite HandSprite(Side side) => side == Side.Left ? LeftHandSprite : RightHandSprite;

        /// May go into a weapon slot (both hands use the same rule).
        public bool Equippable => Kind == ItemKind.Sword || Kind == ItemKind.Shield || Kind == ItemKind.Spellbook || IsPotion;
        /// Put into a hand, a potion is drunk by itself (see InventoryNetwork.AutoDrink) and is gone.
        public bool IsPotion => Kind == ItemKind.HealthPotion || Kind == ItemKind.ManaPotion;
    }

    /// One concrete item (this particular sword). Id is unique per session; Def says what it is.
    /// Id 0 = empty slot. The same instance is only ever in one place: a slot, a hand or the world.
    public struct ItemInstance : INetworkSerializable, IEquatable<ItemInstance>
    {
        public uint Id;
        public ushort Def;

        public ItemInstance(uint id, ushort def) { Id = id; Def = def; }
        public bool IsEmpty => Id == 0;
        public static readonly ItemInstance None = default;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Id);
            serializer.SerializeValue(ref Def);
        }

        public bool Equals(ItemInstance o) => Id == o.Id && Def == o.Def;
        public override bool Equals(object obj) => obj is ItemInstance o && Equals(o);
        public override int GetHashCode() => (int)Id;
        public override string ToString() => IsEmpty ? "empty" : $"#{Id}(def {Def})";
    }
}
