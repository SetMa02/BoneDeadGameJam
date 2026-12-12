using UnityEngine;

namespace Bonedead
{
    /// Server-side inventory logic of the chimera: one shared backpack plus the Left and Right hand.
    /// Pure C# (no networking) so every rule is unit-testable. Every operation is all-or-nothing:
    /// it returns null on success, or a player-facing reason and changes nothing.
    /// Requests name the instance they expect, so a slot that changed meanwhile is never mis-used.
    public sealed class Inventory
    {
        public readonly ItemInstance[] Backpack;
        public ItemInstance Left, Right;

        public Inventory(int backpackSize) { Backpack = new ItemInstance[backpackSize]; }

        public ItemInstance Hand(Side side) => side == Side.Left ? Left : side == Side.Right ? Right : ItemInstance.None;

        void SetHand(Side side, ItemInstance item)
        {
            if (side == Side.Left) Left = item; else Right = item;
        }

        public int FreeSlot()
        {
            for (int i = 0; i < Backpack.Length; i++) if (Backpack[i].IsEmpty) return i;
            return -1;
        }

        public bool Contains(uint id)
        {
            if (id == 0) return false;
            if (Left.Id == id || Right.Id == id) return true;
            foreach (var s in Backpack) if (s.Id == id) return true;
            return false;
        }

        public void Clear()
        {
            Left = Right = ItemInstance.None;
            for (int i = 0; i < Backpack.Length; i++) Backpack[i] = ItemInstance.None;
        }

        public string TryAdd(ItemInstance item)
        {
            if (item.IsEmpty) return "No item";
            if (Contains(item.Id)) return "Already in inventory";
            int slot = FreeSlot();
            if (slot < 0) return "Inventory full";
            Backpack[slot] = item;
            return null;
        }

        /// Backpack slot -> own hand. An occupied hand swaps into the freed slot (works when full).
        public string Equip(Side side, int slot, uint expectedId)
        {
            if (side == Side.None) return "Not in this session";
            string stale = CheckSlot(slot, expectedId);
            if (stale != null) return stale;
            var held = Hand(side);
            SetHand(side, Backpack[slot]);
            Backpack[slot] = held; // empty if the hand was empty
            return null;
        }

        /// Own hand -> first free backpack slot.
        public string Unequip(Side side, uint expectedId)
        {
            if (side == Side.None) return "Not in this session";
            var held = Hand(side);
            if (held.IsEmpty) return "Hand is empty";
            if (held.Id != expectedId) return "That item is no longer in your hand";
            int slot = FreeSlot();
            if (slot < 0) return "Inventory full";
            Backpack[slot] = held;
            SetHand(side, ItemInstance.None);
            return null;
        }

        /// Validates a slot for removal (drop). Call Remove only after the world item exists.
        public string CheckSlot(int slot, uint expectedId)
        {
            if (slot < 0 || slot >= Backpack.Length) return "No such slot";
            if (Backpack[slot].IsEmpty || Backpack[slot].Id != expectedId) return "That item is no longer there";
            return null;
        }

        public void Remove(int slot) => Backpack[slot] = ItemInstance.None;

        public int Count
        {
            get
            {
                int n = (Left.IsEmpty ? 0 : 1) + (Right.IsEmpty ? 0 : 1);
                foreach (var s in Backpack) if (!s.IsEmpty) n++;
                return n;
            }
        }
    }

    public enum HandAction : byte { Idle, Windup, Strike, Recovery, Block }

    /// What one hand is doing with its item. Server-side, pure C#. Empty hand never attacks or blocks.
    public sealed class HandActionMachine
    {
        ItemDefinition item;
        bool blockHeld;

        public HandAction State { get; private set; }
        public double Until { get; private set; } // end of the current timed phase
        public bool IsIdle => State == HandAction.Idle;
        public bool HitboxActive => State == HandAction.Strike;
        public bool Blocking => State == HandAction.Block;

        /// The item in this hand changed (already checked to be Idle): old behaviour is dropped entirely.
        public void SetItem(ItemDefinition def)
        {
            item = def;
            Reset();
        }

        public void Reset()
        {
            State = HandAction.Idle;
            Until = 0;
            blockHeld = false;
        }

        public string TryAttack(double now)
        {
            if (item == null || item.Kind != ItemKind.Sword) return "No sword in this hand";
            if (!IsIdle) return "Hand is busy";
            Enter(HandAction.Windup, now + item.Behaviour.WindupTime);
            return null;
        }

        public void SetBlockHeld(bool held, double now)
        {
            blockHeld = held && item != null && item.Kind == ItemKind.Shield;
            if (blockHeld && IsIdle) Enter(HandAction.Block, double.PositiveInfinity);
            else if (!blockHeld && Blocking) Enter(HandAction.Recovery, now + item.Behaviour.RecoveryTime);
        }

        public void Tick(double now)
        {
            if (now < Until) return;
            switch (State)
            {
                case HandAction.Windup: Enter(HandAction.Strike, Until + item.Behaviour.StrikeTime); break;
                case HandAction.Strike: Enter(HandAction.Recovery, Until + item.Behaviour.RecoveryTime); break;
                case HandAction.Recovery:
                    State = HandAction.Idle;
                    if (blockHeld) Enter(HandAction.Block, double.PositiveInfinity); // still held: raise again
                    break;
            }
            if (State != HandAction.Idle && State != HandAction.Block && now >= Until) Tick(now); // a long frame skips phases
        }

        void Enter(HandAction state, double until)
        {
            State = state;
            Until = until;
        }
    }

    /// Server checks for picking up / dropping items in the world.
    public static class WorldItemRules
    {
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly Collider[] overlaps = new Collider[16];

        /// Null if the item at `target` can be picked up from `head`, else the reason.
        public static string CheckPickup(Vector3 head, Vector3 target, float maxDistance, Collider ignore = null)
        {
            if (Vector3.Distance(head, target) > maxDistance) return "Too far away";
            if (Blocked(head, target, ignore)) return "Something is in the way";
            return null;
        }

        /// A free spot in front of the body for a dropped item, not inside or behind a wall.
        public static bool TryFindDropSpot(Vector3 head, Vector3 bodyPos, Vector3 forward, float distance, float height, out Vector3 spot, Collider ignore = null)
        {
            foreach (float d in new[] { distance, distance * 0.6f })
                foreach (float angle in new[] { 0f, -45f, 45f, -90f, 90f })
                {
                    spot = bodyPos + Quaternion.Euler(0f, angle, 0f) * forward * d;
                    spot.y = bodyPos.y + height;
                    if (!Blocked(head, spot, ignore) && !Overlaps(spot, 0.25f, ignore)) return true;
                }
            spot = default;
            return false;
        }

        // Triggers never block; `ignore` is the chimera's own body (rays from the head start inside it).
        static bool Blocked(Vector3 from, Vector3 to, Collider ignore)
        {
            Vector3 dir = to - from;
            int n = Physics.RaycastNonAlloc(from, dir.normalized, hits, dir.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hits[i].collider != ignore) return true;
            return false;
        }

        static bool Overlaps(Vector3 at, float radius, Collider ignore)
        {
            int n = Physics.OverlapSphereNonAlloc(at, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (overlaps[i] != ignore) return true;
            return false;
        }
    }
}
