using UnityEngine;

namespace Bonedead
{
    /// Server-side inventory logic of the chimera: per player a weapon slot and 2 personal pockets (keys 1-2),
    /// plus one shared grid of cells (4x4 by default, one item per cell). Layout: [0] P1 weapon (Left hand),
    /// [1] P2 weapon (Right hand), [2..3] P1 pockets, [4..5] P2 pockets, then the cells row by row.
    /// Pure C# (no networking) so every rule is unit-testable.
    /// Rights: a player may use ANY cell, but only their OWN weapon slot and pockets; the partner's are view-only.
    /// Every operation is all-or-nothing: null = done, otherwise a player-facing reason and no change.
    /// Requests name the items they expect in both slots, so a slot that changed meanwhile is never mis-used.
    public sealed class Inventory
    {
        public const int LeftWeapon = 0, RightWeapon = 1, FirstPocket = 2, PocketsPerPlayer = 2,
            FirstCell = FirstPocket + 2 * PocketsPerPlayer;

        public readonly ItemInstance[] Slots;

        public Inventory(int cells) => Slots = new ItemInstance[FirstCell + cells];

        public int Cells => Slots.Length - FirstCell;
        public static int Cell(int n) => FirstCell + n;
        public static int Pocket(Side owner, int n) => FirstPocket + (owner == Side.Right ? PocketsPerPlayer : 0) + n;
        public static bool IsPocket(int slot) => slot >= FirstPocket && slot < FirstCell;
        public static Side PocketOwner(int slot) => slot < FirstPocket + PocketsPerPlayer ? Side.Left : Side.Right;

        public static int WeaponSlot(Side side) => side == Side.Left ? LeftWeapon : RightWeapon;
        public static bool IsWeaponSlot(int slot) => slot == LeftWeapon || slot == RightWeapon;
        public bool IsValid(int slot) => slot >= 0 && slot < Slots.Length;

        public ItemInstance Hand(Side side) => side == Side.None ? ItemInstance.None : Slots[WeaponSlot(side)];
        public ItemInstance Left => Slots[LeftWeapon];
        public ItemInstance Right => Slots[RightWeapon];

        /// Whether `side` may take from / put into this slot: any cell, or their own weapon slot and pockets.
        public static bool CanUse(Side side, int slot) =>
            side != Side.None && (IsWeaponSlot(slot) ? slot == WeaponSlot(side) : !IsPocket(slot) || PocketOwner(slot) == side);

        static string Locked(int slot) => IsPocket(slot) ? "That is your partner's pocket - view only" : "That is your partner's weapon - view only";

        /// Key 1/2: pocket `n` <-> own hand. A full pocket goes to the hand (the weapon in it back to the pocket);
        /// an empty pocket takes the hand's item. False when both are empty.
        public static bool QuickSwap(Side side, int n, ItemInstance pocketItem, ItemInstance handItem, out int from, out int to)
        {
            int pocket = Pocket(side, n), hand = WeaponSlot(side);
            if (!pocketItem.IsEmpty) { from = pocket; to = hand; return true; }
            if (!handItem.IsEmpty) { from = hand; to = pocket; return true; }
            from = to = -1;
            return false;
        }

        /// First free cell, row by row.
        public int FreeCell()
        {
            for (int i = FirstCell; i < Slots.Length; i++)
                if (Slots[i].IsEmpty) return i;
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

        /// Picked-up item into the first free cell (never straight into a hand).
        public string TryAdd(ItemInstance item)
        {
            if (item.IsEmpty) return "No item";
            if (Contains(item.Id)) return "Already in inventory";
            int slot = FreeCell();
            if (slot < 0) return "Inventory is full";
            Slots[slot] = item;
            return null;
        }

        /// The one transfer operation: move `from` -> `to`; an occupied target swaps places.
        /// Covers cell<->cell, equip from any cell (old weapon goes back to that cell),
        /// and unequip into a cell (a swap only if the cell's item can be equipped).
        public string Move(Side side, int from, int to, uint expectedFrom, uint expectedTo, System.Func<ItemInstance, bool> canEquip)
        {
            if (side == Side.None) return "Not in this session";
            if (!IsValid(from) || !IsValid(to)) return "No such slot";
            if (from == to) return "Same slot";
            if (!CanUse(side, from)) return Locked(from);
            if (!CanUse(side, to)) return Locked(to);
            var moving = Slots[from];
            var target = Slots[to];
            if (moving.IsEmpty || moving.Id != expectedFrom || target.Id != expectedTo) return "That slot has changed - try again";
            if (IsWeaponSlot(to) && !canEquip(moving)) return "This item can't be equipped";
            if (IsWeaponSlot(from) && !target.IsEmpty && !canEquip(target)) return "Can't swap: that item can't be equipped";
            Slots[from] = target;
            Slots[to] = moving;
            return null;
        }

        /// Validates a cell for dropping. Call Remove only after the world item exists.
        public string CheckDrop(Side side, int slot, uint expectedId)
        {
            if (!IsValid(slot)) return "No such slot";
            if (IsWeaponSlot(slot)) return CanUse(side, slot) ? "Put the weapon in the inventory first" : Locked(slot);
            if (!CanUse(side, slot)) return Locked(slot);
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
        public ItemDefinition Item => item;
        /// The current/last swing: 0..1 strength and the damage the server worked out when it started.
        public float Power { get; private set; }
        public float Damage { get; private set; }
        /// Counts Strike phases entered; the owner resolves each hit once (a long frame may skip past Strike).
        public int StrikeCount { get; private set; }
        /// Spellbook: the spell being cast (its effect fires on entering Strike; Heal channels through Strike).
        public SpellConfig Spell { get; private set; }
        public double StrikeStart { get; private set; }
        float strikeTime;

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

        public string TryAttack(double now, float power = 1f, float damage = 0f)
        {
            if (item == null || item.Kind != ItemKind.Sword) return "No sword in this hand";
            if (!IsIdle) return "Hand is busy";
            Power = power;
            Damage = damage;
            Spell = null;
            strikeTime = item.Behaviour.StrikeTime;
            Enter(HandAction.Windup, now + item.Behaviour.WindupTime);
            return null;
        }

        /// Starts casting `spell` from the book in this hand (mana is the caller's business).
        public string TryCast(double now, SpellConfig spell)
        {
            if (item == null || item.Kind != ItemKind.Spellbook) return "No spellbook in this hand";
            if (spell == null) return "No such spell";
            if (!IsIdle) return "Hand is busy";
            Spell = spell;
            Power = 1f;
            strikeTime = spell.EffectTime(item.Behaviour.StrikeTime);
            Enter(HandAction.Windup, now + spell.CastTime);
            return null;
        }

        /// Starts drinking the potion in this hand; the effect comes when Strike begins (StrikeCount).
        public string TryDrink(double now)
        {
            if (item == null || !item.IsPotion) return "No potion in this hand";
            if (!IsIdle) return "Hand is busy";
            Spell = null;
            Power = 1f;
            strikeTime = item.Behaviour.StrikeTime;
            Enter(HandAction.Windup, now + item.Behaviour.DrinkTime);
            return null;
        }

        /// A potion in hand is drunk only when it would restore something.
        public static bool PotionWanted(ItemKind kind, float health, float maxHealth, float mana, float maxMana) =>
            kind == ItemKind.HealthPotion ? health < maxHealth : kind == ItemKind.ManaPotion && mana < maxMana;

        /// Cuts a channel (Heal) short: straight to Recovery.
        public void Interrupt(double now)
        {
            if (State == HandAction.Strike) Enter(HandAction.Recovery, now + item.Behaviour.RecoveryTime);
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
                case HandAction.Windup: StrikeStart = Until; Enter(HandAction.Strike, Until + strikeTime); StrikeCount++; break;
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
        const float ContactGap = 0.02f; // stop just short of a surface, so the spot does not touch it

        /// Null if the item at `target` can be picked up from `head`, else the reason.
        public static string CheckPickup(Vector3 head, Vector3 target, float maxDistance, Collider ignore = null, int mask = Physics.DefaultRaycastLayers)
        {
            if (Vector3.Distance(head, target) > maxDistance) return "Too far away";
            if (Blocked(head, target, ignore, mask)) return "Something is in the way";
            return null;
        }

        /// Where an item of `radius` dropped from `origin` along `direction` may appear: `distance` ahead, or just short
        /// of the first obstacle the item's sphere would touch. False if that leaves less than `minDistance` or the spot
        /// is not free (walls, floor, the body itself). The sweep skips `body`, since the origin is inside it.
        public static bool TryFindDropSpot(Vector3 origin, Vector3 direction, float distance, float minDistance, float radius,
            out Vector3 spot, Collider body = null, int mask = Physics.DefaultRaycastLayers)
        {
            direction.Normalize();
            float free = distance;
            // A collider the sphere already overlaps at the origin comes back at distance 0, so a head inside a wall fails too.
            int n = Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].collider != body) free = Mathf.Min(free, hits[i].distance - ContactGap);

            spot = origin + direction * free;
            // The body is checked by its bounds: overlap queries do not report a CharacterController.
            bool clearOfBody = body == null || !body.bounds.Intersects(new Bounds(spot, Vector3.one * (2f * radius)));
            if (free >= minDistance && clearOfBody && Physics.OverlapSphereNonAlloc(spot, radius, overlaps, mask, QueryTriggerInteraction.Ignore) == 0)
                return true;
            spot = default;
            return false;
        }

        // Triggers never block; `ignore` is the chimera's own body (rays from the head start inside it).
        static bool Blocked(Vector3 from, Vector3 to, Collider ignore, int mask)
        {
            Vector3 dir = to - from;
            int n = Physics.RaycastNonAlloc(from, dir.normalized, hits, dir.magnitude, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hits[i].collider != ignore) return true;
            return false;
        }
    }
}
