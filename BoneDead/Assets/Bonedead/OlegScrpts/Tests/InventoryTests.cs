using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class InventoryTests
    {
        const Side P1 = Side.Left;
        const Side P2 = Side.Right;

        static readonly ItemInstance SwordA = new ItemInstance(1, 1), SwordB = new ItemInstance(2, 1);
        static readonly ItemInstance ShieldA = new ItemInstance(3, 2), ShieldB = new ItemInstance(4, 2);

        Inventory inv;

        [SetUp]
        public void SetUp() => inv = new Inventory(6);

        int SlotOf(ItemInstance item) => System.Array.IndexOf(inv.Backpack, item);

        void Fill(params ItemInstance[] items)
        {
            foreach (var item in items) Assert.IsNull(inv.TryAdd(item));
        }

        [Test]
        public void CopiesOfOneDefinitionAreDistinct()
        {
            Fill(SwordA, SwordB);
            Assert.AreEqual(2, inv.Count);
            Assert.AreNotEqual(SwordA, SwordB);
            Assert.AreEqual("Already in inventory", inv.TryAdd(SwordA), "one instance can't be in two places");
        }

        [Test]
        public void TwoSwordsInTwoHands()
        {
            Fill(SwordA, SwordB);
            Assert.IsNull(inv.Equip(P1, SlotOf(SwordA), SwordA.Id));
            Assert.IsNull(inv.Equip(P2, SlotOf(SwordB), SwordB.Id));
            Assert.AreEqual(SwordA, inv.Left);
            Assert.AreEqual(SwordB, inv.Right);
            Assert.AreEqual(2, inv.Count);
        }

        [Test]
        public void SwordAndShieldEitherWay()
        {
            Fill(SwordA, ShieldA);
            Assert.IsNull(inv.Equip(P1, SlotOf(ShieldA), ShieldA.Id));
            Assert.IsNull(inv.Equip(P2, SlotOf(SwordA), SwordA.Id));
            Assert.IsNull(inv.Unequip(P1, ShieldA.Id));
            Assert.IsNull(inv.Unequip(P2, SwordA.Id));
            Assert.IsNull(inv.Equip(P1, SlotOf(SwordA), SwordA.Id));
            Assert.IsNull(inv.Equip(P2, SlotOf(ShieldA), ShieldA.Id));
            Assert.AreEqual(SwordA, inv.Left);
            Assert.AreEqual(ShieldA, inv.Right);
        }

        [Test]
        public void SameInstanceEquippedOnlyOnce()
        {
            Fill(SwordA);
            int slot = SlotOf(SwordA);
            Assert.IsNull(inv.Equip(P1, slot, SwordA.Id));
            Assert.AreEqual("That item is no longer there", inv.Equip(P2, slot, SwordA.Id));
            Assert.IsTrue(inv.Right.IsEmpty);
            Assert.AreEqual(1, inv.Count);
        }

        [Test]
        public void StaleSlotDoesNotEquipAnotherItem()
        {
            Fill(SwordA);
            int slot = SlotOf(SwordA);
            Assert.IsNull(inv.Equip(P1, slot, SwordA.Id)); // partner took it, slot now empty
            Fill(ShieldA);                                  // ...and something else landed in that slot
            Assert.AreEqual(slot, SlotOf(ShieldA));
            Assert.AreEqual("That item is no longer there", inv.Equip(P2, slot, SwordA.Id));
            Assert.IsTrue(inv.Right.IsEmpty);
        }

        [Test]
        public void SwapWorksWithFullBackpack()
        {
            Fill(SwordA, SwordB, ShieldA, ShieldB, new ItemInstance(5, 1), new ItemInstance(6, 2));
            inv.Left = new ItemInstance(7, 1);
            Assert.AreEqual(-1, inv.FreeSlot());
            int slot = SlotOf(ShieldA);
            Assert.IsNull(inv.Equip(P1, slot, ShieldA.Id));
            Assert.AreEqual(ShieldA, inv.Left);
            Assert.AreEqual(7u, inv.Backpack[slot].Id, "old item goes to the freed slot");
            Assert.AreEqual(7, inv.Count);
        }

        [Test]
        public void UnequipWithFullBackpackIsRejected()
        {
            Fill(SwordA, SwordB, ShieldA, ShieldB, new ItemInstance(5, 1), new ItemInstance(6, 2));
            inv.Right = new ItemInstance(7, 1);
            Assert.AreEqual("Inventory full", inv.Unequip(P2, 7));
            Assert.AreEqual(7u, inv.Right.Id);
            Assert.AreEqual(7, inv.Count);
        }

        [Test]
        public void PickupIntoFullBackpackIsRejected()
        {
            Fill(SwordA, SwordB, ShieldA, ShieldB, new ItemInstance(5, 1), new ItemInstance(6, 2));
            Assert.AreEqual("Inventory full", inv.TryAdd(new ItemInstance(8, 1)));
            Assert.AreEqual(6, inv.Count);
        }

        [Test]
        public void CannotTouchPartnersHandOrEmptyHand()
        {
            Fill(SwordA);
            Assert.IsNull(inv.Equip(P1, SlotOf(SwordA), SwordA.Id));
            // P2 can only name their own hand: the server never takes a hand number from the client.
            Assert.AreEqual("Hand is empty", inv.Unequip(P2, SwordA.Id));
            Assert.AreEqual(SwordA, inv.Left);
            Assert.AreEqual("That item is no longer in your hand", inv.Unequip(P1, 99));
        }

        [Test]
        public void DropCheckDoesNotChangeStateUntilRemove()
        {
            Fill(SwordA);
            int slot = SlotOf(SwordA);
            Assert.IsNull(inv.CheckSlot(slot, SwordA.Id));
            Assert.AreEqual(1, inv.Count, "a failed world spawn leaves the item in the backpack");
            inv.Remove(slot);
            Assert.AreEqual(0, inv.Count);
            Assert.IsNull(inv.TryAdd(SwordA), "picked up again: same instance, no duplicate");
            Assert.AreEqual(1, inv.Count);
        }

        [Test]
        public void ClearGivesEmptyInventory()
        {
            Fill(SwordA, ShieldA);
            inv.Equip(P1, SlotOf(SwordA), SwordA.Id);
            inv.Clear();
            Assert.AreEqual(0, inv.Count);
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

        [Test]
        public void DropSpotIgnoresTheBodyItself()
        {
            var body = new GameObject("Body").AddComponent<CharacterController>();
            body.transform.position = new Vector3(0f, 0.05f, -2f);
            body.height = 1.8f; body.radius = 0.35f; body.center = new Vector3(0f, 0.9f, 0f);
            Physics.SyncTransforms();
            try
            {
                var head = new Vector3(0f, 1.7f, -2f);
                Assert.IsTrue(WorldItemRules.TryFindDropSpot(head, body.transform.position, Vector3.forward, 1.2f, 1f, out var spot, body));
                Assert.AreEqual(-0.8f, spot.z, 0.01f, "straight ahead when nothing is in the way");
                Assert.IsNull(WorldItemRules.CheckPickup(head, new Vector3(0f, 1.1f, -0.7f), 2.5f, body));
            }
            finally { Object.DestroyImmediate(body.gameObject); }
        }

        [Test]
        public void DropSpotAvoidsWalls()
        {
            var head = new Vector3(0f, 1.7f, 0f);
            Assert.IsTrue(WorldItemRules.TryFindDropSpot(head, Vector3.zero, Vector3.forward, 1.2f, 1f, out var spot));
            Assert.IsFalse(WorldItemRules.CheckPickup(head, spot, 5f) != null, "spot is reachable, not behind the wall");
            Assert.Less(spot.z, 0.85f);
        }
    }
}
