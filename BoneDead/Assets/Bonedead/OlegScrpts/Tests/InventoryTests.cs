using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class InventoryTests
    {
        const Side P1 = Side.Left;
        const Side P2 = Side.Right;
        const int W1 = Inventory.LeftWeapon, W2 = Inventory.RightWeapon;

        static readonly ItemInstance SwordA = new ItemInstance(1, 1), SwordB = new ItemInstance(2, 1);
        static readonly ItemInstance ShieldA = new ItemInstance(3, 2), ShieldB = new ItemInstance(4, 2);
        static readonly ItemInstance Potion = new ItemInstance(9, 50); // def 50: not equippable

        Inventory inv;
        int P1a, P1b, P2a, P2b;

        static bool CanEquip(ItemInstance item) => item.Def == 1 || item.Def == 2;

        [SetUp]
        public void SetUp()
        {
            inv = new Inventory(4); // small grid: four shared cells
            P1a = Inventory.Cell(0); P1b = Inventory.Cell(1);
            P2a = Inventory.Cell(2); P2b = Inventory.Cell(3);
        }

        string Move(Side side, int from, int to) => inv.Move(side, from, to, inv.Slots[from].Id, inv.Slots[to].Id, CanEquip);

        [Test]
        public void LayoutIsTwoWeaponsAndTheGrid()
        {
            var grid = new Inventory(4 * 4);
            Assert.AreEqual(22, grid.Slots.Length, "2 weapons + 2x2 pockets + 16 cells");
            Assert.AreEqual(16, grid.Cells);
            CollectionAssert.AreEqual(new[] { 2, 3, 4, 5 },
                new[] { Inventory.Pocket(P1, 0), Inventory.Pocket(P1, 1), Inventory.Pocket(P2, 0), Inventory.Pocket(P2, 1) });
            Assert.AreEqual(6, Inventory.Cell(0));
            Assert.AreEqual(21, Inventory.Cell(15));
            for (uint i = 1; i <= 16; i++) Assert.IsNull(grid.TryAdd(new ItemInstance(i, 1)), $"item {i}");
            Assert.AreEqual("Inventory is full", grid.TryAdd(new ItemInstance(17, 1)), "one item per cell");
            Assert.AreEqual(16, grid.Count);
        }

        [Test]
        public void CopiesOfOneDefinitionAreDistinct()
        {
            Assert.IsNull(inv.TryAdd(SwordA));
            Assert.IsNull(inv.TryAdd(SwordB));
            Assert.AreEqual(2, inv.Count);
            Assert.AreEqual("Already in inventory", inv.TryAdd(SwordA), "one instance can't be in two places");
        }

        [Test]
        public void PickupFillsTheFirstFreeCellAndStopsWhenFull()
        {
            inv.Slots[P1a] = SwordA;
            Assert.IsNull(inv.TryAdd(SwordB));
            Assert.AreEqual(SwordB, inv.Slots[P1b]);
            inv.Remove(P1a);
            Assert.IsNull(inv.TryAdd(ShieldA));
            Assert.AreEqual(ShieldA, inv.Slots[P1a], "a gap is filled first");
            inv.TryAdd(ShieldB); inv.TryAdd(Potion);
            Assert.AreEqual("Inventory is full", inv.TryAdd(new ItemInstance(5, 1)));
            Assert.AreEqual(4, inv.Count);
        }

        [Test]
        public void BothPlayersEquipTheirOwnWeapon()
        {
            inv.Slots[P1a] = SwordA; inv.Slots[P2a] = ShieldA;
            Assert.IsNull(Move(P1, P1a, W1));
            Assert.IsNull(Move(P2, P2a, W2));
            Assert.AreEqual(SwordA, inv.Left);
            Assert.AreEqual(ShieldA, inv.Right);
        }

        [Test]
        public void EquipFromPartnersPocket()
        {
            inv.Slots[P1a] = SwordA;
            Assert.IsNull(Move(P2, P1a, W2), "P2 takes the sword from P1's pocket");
            Assert.AreEqual(SwordA, inv.Right);
            Assert.IsTrue(inv.Slots[P1a].IsEmpty);
        }

        [Test]
        public void AnyoneMovesAndSwapsBetweenAnyPockets()
        {
            inv.Slots[P1a] = SwordA; inv.Slots[P1b] = ShieldA;
            Assert.IsNull(Move(P2, P1a, P1b), "P2 swaps two of P1's pockets");
            Assert.AreEqual(ShieldA, inv.Slots[P1a]);
            Assert.AreEqual(SwordA, inv.Slots[P1b]);
            Assert.IsNull(Move(P1, P1b, P2b), "P1 moves into P2's empty pocket");
            Assert.AreEqual(SwordA, inv.Slots[P2b]);
            Assert.IsTrue(inv.Slots[P1b].IsEmpty);
        }

        [Test]
        public void PartnersWeaponCannotBeTakenReplacedOrSwapped()
        {
            inv.Slots[W1] = SwordA; inv.Slots[P2a] = ShieldA;
            const string locked = "That is your partner's weapon - view only";
            Assert.AreEqual(locked, Move(P2, W1, P2b), "take");
            Assert.AreEqual(locked, Move(P2, P2a, W1), "replace");
            Assert.AreEqual(locked, Move(P2, W1, W2), "weapon to weapon");
            Assert.AreEqual(locked, inv.CheckDrop(P2, W1, SwordA.Id), "drop");
            Assert.AreEqual(SwordA, inv.Left);
            Assert.AreEqual(ShieldA, inv.Slots[P2a]);
        }

        [Test]
        public void OwnerPutsWeaponAwayThenPartnerMayTakeIt()
        {
            inv.Slots[W1] = SwordA;
            Assert.IsNull(Move(P1, W1, P1a));
            Assert.IsNull(Move(P2, P1a, W2));
            Assert.AreEqual(SwordA, inv.Right);
            Assert.IsTrue(inv.Left.IsEmpty);
        }

        [Test]
        public void EquipSwapWorksWithAllPocketsFull()
        {
            inv.Slots[W1] = SwordA;
            inv.Slots[P1a] = ShieldA; inv.Slots[P1b] = SwordB; inv.Slots[P2a] = ShieldB; inv.Slots[P2b] = Potion;
            Assert.IsNull(Move(P1, P1a, W1));
            Assert.AreEqual(ShieldA, inv.Left);
            Assert.AreEqual(SwordA, inv.Slots[P1a], "old weapon goes to the source pocket");
            Assert.AreEqual(5, inv.Count);
        }

        [Test]
        public void UnequipIntoOccupiedPocketOnlySwapsEquippableItems()
        {
            inv.Slots[W2] = SwordA; inv.Slots[P2a] = Potion; inv.Slots[P2b] = ShieldA;
            Assert.AreEqual("Can't swap: that item can't be equipped", Move(P2, W2, P2a));
            Assert.AreEqual(SwordA, inv.Right);
            Assert.IsNull(Move(P2, W2, P2b), "shield may be equipped: swap allowed");
            Assert.AreEqual(ShieldA, inv.Right);
            Assert.AreEqual(SwordA, inv.Slots[P2b]);
        }

        [Test]
        public void NonEquippableItemCannotGoIntoWeaponSlot()
        {
            inv.Slots[P1a] = Potion;
            Assert.AreEqual("This item can't be equipped", Move(P1, P1a, W1));
            Assert.AreEqual(Potion, inv.Slots[P1a]);
        }

        [Test]
        public void SameItemTakenTwiceOnlyFirstWins()
        {
            inv.Slots[P1a] = SwordA;
            uint seenFrom = SwordA.Id, seenTarget = 0;
            Assert.IsNull(inv.Move(P1, P1a, W1, seenFrom, seenTarget, CanEquip));
            // P2 clicked at the same time, based on the same (now stale) view.
            Assert.AreEqual("That slot has changed - try again", inv.Move(P2, P1a, W2, seenFrom, seenTarget, CanEquip));
            Assert.AreEqual(SwordA, inv.Left);
            Assert.IsTrue(inv.Right.IsEmpty);
            Assert.AreEqual(1, inv.Count);
        }

        [Test]
        public void StaleTargetIsRejected()
        {
            inv.Slots[P1a] = SwordA; inv.Slots[P2a] = ShieldA;
            // P2 expected P2a to be empty, but P1 just put a shield there.
            Assert.AreEqual("That slot has changed - try again", inv.Move(P2, P1a, P2a, SwordA.Id, 0, CanEquip));
            Assert.AreEqual(SwordA, inv.Slots[P1a]);
            Assert.AreEqual(ShieldA, inv.Slots[P2a]);
        }

        [Test]
        public void StaleSourceDoesNotMoveAnotherItem()
        {
            inv.Slots[P1a] = ShieldA; // P2 still thinks SwordA is there
            Assert.AreEqual("That slot has changed - try again", inv.Move(P2, P1a, W2, SwordA.Id, 0, CanEquip));
            Assert.IsTrue(inv.Right.IsEmpty);
        }

        [Test]
        public void DropOnlyFromPocketsAndKeepsCountUntilRemove()
        {
            inv.Slots[W1] = SwordA; inv.Slots[P2a] = ShieldA;
            Assert.AreEqual("Put the weapon in the inventory first", inv.CheckDrop(P1, W1, SwordA.Id));
            Assert.IsNull(inv.CheckDrop(P1, P2a, ShieldA.Id), "any pocket");
            Assert.AreEqual(2, inv.Count, "a failed world spawn leaves the item where it was");
            inv.Remove(P2a);
            Assert.IsNull(inv.TryAdd(ShieldA), "picked up again: same instance, no duplicate");
            Assert.AreEqual(2, inv.Count);
        }

        [Test]
        public void EmptyOrSameSlotAndUnknownSideAreRejected()
        {
            Assert.AreEqual("That slot has changed - try again", inv.Move(P1, P1a, P1b, 0, 0, CanEquip));
            Assert.AreEqual("Same slot", inv.Move(P1, P1a, P1a, 0, 0, CanEquip));
            Assert.AreEqual("Not in this session", inv.Move(Side.None, P1a, P1b, 0, 0, CanEquip));
        }

        [Test]
        public void ClearGivesEmptyInventory()
        {
            inv.Slots[W1] = SwordA; inv.Slots[P2b] = ShieldA;
            inv.Clear();
            Assert.AreEqual(0, inv.Count);
        }

        [Test]
        public void PartnersPocketsAreOpenInTheWindow()
        {
            int p1 = Inventory.Pocket(P1, 0), p2 = Inventory.Pocket(P2, 0);
            inv.Slots[P1a] = SwordA; inv.Slots[P2a] = ShieldA;
            Assert.IsNull(Move(P1, P1a, p1), "own pocket from the shared grid");
            Assert.IsNull(Move(P2, P2a, p2));
            Assert.IsNull(Move(P2, p1, W2), "P2 takes the sword from P1's pocket into his hand");
            Assert.AreEqual(SwordA, inv.Right);
            Assert.IsNull(Move(P1, p2, P1b), "P1 takes the shield from P2's pocket into the grid");
            Assert.AreEqual(ShieldA, inv.Slots[P1b]);
            Assert.IsNull(Move(P1, P1b, p2), "and puts it back");
            Assert.IsNull(inv.CheckDrop(P1, p2, ShieldA.Id), "may drop from it too");
            Assert.AreEqual("That is your partner's weapon - view only", Move(P1, W2, p1), "the partner's hand stays locked");
        }

        [Test]
        public void PickupNeverFillsPockets()
        {
            inv.Slots[P1a] = SwordA; inv.Slots[P1b] = SwordB; inv.Slots[P2a] = ShieldA; inv.Slots[P2b] = ShieldB;
            Assert.AreEqual("Inventory is full", inv.TryAdd(Potion), "pockets stay free: they are filled by hand");
            Assert.IsTrue(inv.Slots[Inventory.Pocket(P1, 0)].IsEmpty);
        }

        [Test]
        public void QuickKeySwapsPocketAndHand()
        {
            int pocket = Inventory.Pocket(P2, 1);
            inv.Slots[pocket] = ShieldA; inv.Slots[W2] = SwordA;
            Assert.IsTrue(Inventory.QuickSwap(P2, 1, inv.Slots[pocket], inv.Right, out int from, out int to));
            Assert.AreEqual((pocket, W2), (from, to), "full pocket goes to the hand");
            Assert.IsNull(Move(P2, from, to));
            Assert.AreEqual(ShieldA, inv.Right);
            Assert.AreEqual(SwordA, inv.Slots[pocket], "old weapon back into the pocket");

            int empty = Inventory.Pocket(P2, 0);
            Assert.IsTrue(Inventory.QuickSwap(P2, 0, inv.Slots[empty], inv.Right, out from, out to));
            Assert.AreEqual((W2, empty), (from, to), "empty pocket takes the hand's item");
            Assert.IsNull(Move(P2, from, to));
            Assert.IsTrue(inv.Right.IsEmpty);

            Assert.IsFalse(Inventory.QuickSwap(P1, 0, ItemInstance.None, ItemInstance.None, out _, out _), "both empty: nothing");
        }
    }

    public class HandActionTests
    {
        ItemDefinition sword, shield;
        ItemBehaviourConfig behaviour;
        HandActionMachine hand;

        [SetUp]
        public void SetUp()
        {
            behaviour = ScriptableObject.CreateInstance<ItemBehaviourConfig>();
            sword = ScriptableObject.CreateInstance<ItemDefinition>();
            sword.Id = 1; sword.Kind = ItemKind.Sword; sword.Behaviour = behaviour;
            shield = ScriptableObject.CreateInstance<ItemDefinition>();
            shield.Id = 2; shield.Kind = ItemKind.Shield; shield.Behaviour = behaviour;
            hand = new HandActionMachine();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(sword);
            Object.DestroyImmediate(shield);
            Object.DestroyImmediate(behaviour);
        }

        [Test]
        public void EmptyHandNeitherAttacksNorBlocks()
        {
            Assert.IsNotNull(hand.TryAttack(0));
            hand.SetBlockHeld(true, 0);
            Assert.AreEqual(HandAction.Idle, hand.State);
        }

        [Test]
        public void SwordAttackRunsAllPhasesAndHitboxOnlyInStrike()
        {
            hand.SetItem(sword);
            Assert.IsNull(hand.TryAttack(10));
            Assert.AreEqual(HandAction.Windup, hand.State);
            Assert.IsFalse(hand.HitboxActive);
            hand.Tick(10 + behaviour.WindupTime + 0.01);
            Assert.AreEqual(HandAction.Strike, hand.State);
            Assert.IsTrue(hand.HitboxActive);
            hand.Tick(10 + behaviour.WindupTime + behaviour.StrikeTime + 0.01);
            Assert.AreEqual(HandAction.Recovery, hand.State);
            Assert.IsFalse(hand.IsIdle, "Recovery is not Idle: the item can't be swapped yet");
            Assert.IsNotNull(hand.TryAttack(10.35), "no new attack during Recovery");
            hand.Tick(10 + behaviour.WindupTime + behaviour.StrikeTime + behaviour.RecoveryTime + 0.01);
            Assert.IsTrue(hand.IsIdle);
        }

        [Test]
        public void LongFrameSkipsToTheRightPhase()
        {
            hand.SetItem(sword);
            hand.TryAttack(0);
            hand.Tick(5);
            Assert.IsTrue(hand.IsIdle);
        }

        [Test]
        public void ShieldBlocksWhileHeldThenRecovers()
        {
            hand.SetItem(shield);
            Assert.IsNotNull(hand.TryAttack(0), "a shield doesn't swing");
            hand.SetBlockHeld(true, 0);
            Assert.IsTrue(hand.Blocking);
            hand.Tick(100);
            Assert.IsTrue(hand.Blocking, "held = keeps blocking");
            hand.SetBlockHeld(false, 100);
            Assert.AreEqual(HandAction.Recovery, hand.State);
            hand.Tick(100 + behaviour.RecoveryTime + 0.01);
            Assert.IsTrue(hand.IsIdle);
        }

        [Test]
        public void SwordInEitherHandBehavesTheSame()
        {
            var other = new HandActionMachine();
            other.SetItem(sword);
            hand.SetItem(sword);
            Assert.IsNull(hand.TryAttack(0));
            Assert.IsNull(other.TryAttack(0));
            Assert.AreEqual(hand.State, other.State);
        }

        [Test]
        public void NewItemDropsOldBehaviour()
        {
            hand.SetItem(shield);
            hand.SetBlockHeld(true, 0);
            hand.SetItem(sword);
            Assert.IsTrue(hand.IsIdle);
            hand.Tick(1);
            Assert.IsFalse(hand.Blocking, "old shield hold does not carry over");
        }

        [Test]
        public void DefinitionAssetsAreNotChangedByUse()
        {
            hand.SetItem(sword);
            hand.TryAttack(0);
            hand.Tick(5);
            Assert.AreEqual(1, sword.Id);
            Assert.AreEqual(ItemKind.Sword, sword.Kind);
            Assert.AreEqual(0.15f, behaviour.WindupTime);
        }
    }

    public class WorldItemRulesTests
    {
        GameObject wall;

        [SetUp]
        public void SetUp()
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1f, 1f);
            wall.transform.localScale = new Vector3(4f, 3f, 0.3f);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(wall);

        [Test]
        public void PickupNeedsRangeAndLineOfSight()
        {
            var head = new Vector3(0f, 1.7f, 0f);
            Assert.IsNull(WorldItemRules.CheckPickup(head, new Vector3(1f, 1.1f, -1f), 2.5f));
            Assert.AreEqual("Too far away", WorldItemRules.CheckPickup(head, new Vector3(0f, 1.1f, -4f), 2.5f));
            Assert.AreEqual("Something is in the way", WorldItemRules.CheckPickup(head, new Vector3(0f, 1.1f, 2f), 2.5f));
        }

        static CharacterController Body(Vector3 feet)
        {
            var body = new GameObject("Body").AddComponent<CharacterController>();
            body.transform.position = feet;
            body.height = 1.8f; body.radius = 0.35f; body.center = new Vector3(0f, 0.9f, 0f);
            Physics.SyncTransforms();
            return body;
        }

        [Test]
        public void DropGoesAlongTheViewFromInsideTheBody()
        {
            var body = Body(new Vector3(0f, 0.05f, -2f));
            try
            {
                var origin = new Vector3(0f, 1.4f, -1.9f); // DropOrigin is inside the capsule
                Assert.IsTrue(WorldItemRules.TryFindDropSpot(origin, Vector3.forward, 1f, 0.55f, 0.15f, out var spot, body));
                Assert.AreEqual(-0.9f, spot.z, 0.01f, "full distance when nothing is in the way");
                Assert.AreEqual(1.4f, spot.y, 0.01f, "from the view height, not a fixed drop height");
                Assert.IsTrue(WorldItemRules.TryFindDropSpot(origin, Vector3.right, 1f, 0.55f, 0.15f, out spot, body));
                Assert.AreEqual(1f, spot.x, 0.01f, "follows the view direction");
                Assert.IsNull(WorldItemRules.CheckPickup(new Vector3(0f, 1.7f, -2f), new Vector3(0f, 1.1f, -0.7f), 2.5f, body));
            }
            finally { Object.DestroyImmediate(body.gameObject); }
        }

        [Test]
        public void DropStopsShortOfAWall()
        {
            // Wall front face at z = 0.85; the item sphere (r 0.15) must stay in front of it.
            Assert.IsTrue(WorldItemRules.TryFindDropSpot(new Vector3(0f, 1.4f, 0f), Vector3.forward, 1f, 0.55f, 0.15f, out var spot));
            Assert.LessOrEqual(spot.z, 0.85f - 0.15f);
            Assert.GreaterOrEqual(spot.z, 0.55f);
            Assert.IsNull(WorldItemRules.CheckPickup(new Vector3(0f, 1.7f, 0f), spot, 5f), "spot is in front of the wall, not behind it");
        }

        [Test]
        public void DropRefusedWhenTheWallIsTooClose()
        {
            Assert.IsFalse(WorldItemRules.TryFindDropSpot(new Vector3(0f, 1.4f, 0.5f), Vector3.forward, 1f, 0.55f, 0.15f, out _), "less free room than the minimum");
            Assert.IsFalse(WorldItemRules.TryFindDropSpot(new Vector3(0f, 1.4f, 1f), Vector3.forward, 1f, 0.55f, 0.15f, out _), "origin inside the wall");
        }

        [Test]
        public void DropSpotMayNotOverlapTheBody()
        {
            var body = Body(new Vector3(0f, 0.05f, -2f));
            try
            {
                Assert.IsFalse(WorldItemRules.TryFindDropSpot(new Vector3(0f, 1.4f, -2f), Vector3.forward, 0.3f, 0.1f, 0.15f, out _, body));
            }
            finally { Object.DestroyImmediate(body.gameObject); }
        }

        [Test]
        public void ItemsOnIgnoreRaycastDoNotBlock()
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            item.layer = 2;
            item.transform.position = new Vector3(0f, 1.4f, -1f);
            Physics.SyncTransforms();
            try
            {
                Assert.IsTrue(WorldItemRules.TryFindDropSpot(new Vector3(0f, 1.4f, -2f), Vector3.forward, 1f, 0.55f, 0.15f, out var spot));
                Assert.AreEqual(-1f, spot.z, 0.01f);
            }
            finally { Object.DestroyImmediate(item); }
        }
    }
}
