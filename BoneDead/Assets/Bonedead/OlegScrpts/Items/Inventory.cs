using UnityEngine;

namespace Bonedead
{
    /// Server-side inventory logic of the chimera: a weapon slot per player plus pockets
    /// (by default 2 per player, 4 in total). Layout: [0] P1 weapon (Left hand), [1] P2 weapon (Right hand),
    /// then P1's pockets, then P2's pockets. Pure C# (no networking) so every rule is unit-testable.
    /// Rights: a player may use ANY pocket, but only their OWN weapon slot; the partner's is view-only.
    /// Every operation is all-or-nothing: null = done, otherwise a player-facing reason and no change.
    /// Requests name the items they expect in both slots, so a slot that changed meanwhile is never mis-used.
    public sealed class Inventory
    {
        public const int LeftWeapon = 0, RightWeapon = 1, FirstPocket = 2;

        public readonly ItemInstance[] Slots;
        public readonly int PocketsPerPlayer;

        public Inventory(int pocketsPerPlayer)
        {
            PocketsPerPlayer = pocketsPerPlayer;
            Slots = new ItemInstance[FirstPocket + 2 * pocketsPerPlayer];
        }

        public static int WeaponSlot(Side side) => side == Side.Left ? LeftWeapon : RightWeapon;
        public static bool IsWeaponSlot(int slot) => slot == LeftWeapon || slot == RightWeapon;
        public int Pocket(Side owner, int n) => FirstPocket + (owner == Side.Right ? PocketsPerPlayer : 0) + n;
        public bool IsValid(int slot) => slot >= 0 && slot < Slots.Length;

        public ItemInstance Hand(Side side) => side == Side.None ? ItemInstance.None : Slots[WeaponSlot(side)];
        public ItemInstance Left => Slots[LeftWeapon];
        public ItemInstance Right => Slots[RightWeapon];

        /// Whether `side` may take from / put into this slot: any pocket, or their own weapon slot.
        public static bool CanUse(Side side, int slot) => side != Side.None && (!IsWeaponSlot(slot) || slot == WeaponSlot(side));

        /// First free pocket, the player's own pockets first.
        public int FreePocket(Side prefer)
        {
            var other = prefer == Side.Right ? Side.Left : Side.Right;
            foreach (var owner in new[] { prefer == Side.Right ? Side.Right : Side.Left, other })
                for (int n = 0; n < PocketsPerPlayer; n++)
                    if (Slots[Pocket(owner, n)].IsEmpty) return Pocket(owner, n);
            return -1;
        }

        public bool Contains(uint id)
        {
            if (id == 0) return false;
            foreach (var s in Slots) if (s.Id == id) return true;
            return false;
        }

        public void Clear()
        {
            for (int i = 0; i < Slots.Length; i++) Slots[i] = ItemInstance.None;
        }

        /// Picked-up item into a free pocket (never straight into a hand).
        public string TryAdd(ItemInstance item, Side prefer)
        {
            if (item.IsEmpty) return "No item";
            if (Contains(item.Id)) return "Already in inventory";
            int slot = FreePocket(prefer);
            if (slot < 0) return "Pockets are full";
            Slots[slot] = item;
            return null;
        }

        /// The one transfer operation: move `from` -> `to`; an occupied target swaps places.
        /// Covers pocket<->pocket, equip from any pocket (old weapon goes back to that pocket),
        /// and unequip into a pocket (a swap only if the pocket item can be equipped).
        public string Move(Side side, int from, int to, uint expectedFrom, uint expectedTo, System.Func<ItemInstance, bool> canEquip)
        {
            if (side == Side.None) return "Not in this session";
            if (!IsValid(from) || !IsValid(to)) return "No such slot";
            if (from == to) return "Same slot";
            if (!CanUse(side, from) || !CanUse(side, to)) return "That is your partner's weapon - view only";
            var moving = Slots[from];
            var target = Slots[to];
            if (moving.IsEmpty || moving.Id != expectedFrom || target.Id != expectedTo) return "That slot has changed - try again";
            if (IsWeaponSlot(to) && !canEquip(moving)) return "This item can't be equipped";
            if (IsWeaponSlot(from) && !target.IsEmpty && !canEquip(target)) return "Can't swap: that item can't be equipped";
            Slots[from] = target;
            Slots[to] = moving;
            return null;
        }

        /// Validates a pocket for dropping. Call Remove only after the world item exists.
        public string CheckDrop(Side side, int slot, uint expectedId)
        {
            if (!IsValid(slot)) return "No such slot";
            if (IsWeaponSlot(slot)) return CanUse(side, slot) ? "Put the weapon in a pocket first" : "That is your partner's weapon - view only";
            if (Slots[slot].IsEmpty || Slots[slot].Id != expectedId) return "That slot has changed - try again";
            return null;
        }

        public void Remove(int slot) => Slots[slot] = ItemInstance.None;

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var s in Slots) if (!s.IsEmpty) n++;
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
