using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    /// Spellbook casting phases in the hand and the fireball's flight check.
    public class SpellTests
    {
        readonly List<Object> objects = new List<Object>();
        HandActionMachine hand;
        ItemDefinition book;
        SpellConfig fireball, heal;

        T Make<T>() where T : ScriptableObject
        {
            var o = ScriptableObject.CreateInstance<T>();
            objects.Add(o);
            return o;
        }

        [SetUp]
        public void SetUp()
        {
            fireball = Make<SpellConfig>();
            fireball.Kind = SpellKind.Fireball;
            fireball.CastTime = 0.6f;
            heal = Make<SpellConfig>();
            heal.Kind = SpellKind.Heal;
            heal.CastTime = 0.5f;
            heal.HealDuration = 3f;
            book = Make<ItemDefinition>();
            book.Kind = ItemKind.Spellbook;
            book.Behaviour = Make<ItemBehaviourConfig>();
            book.Behaviour.Spells = new[] { fireball, heal };
            hand = new HandActionMachine();
            hand.SetItem(book);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in objects) Object.DestroyImmediate(o);
            objects.Clear();
        }

        [Test]
        public void CastWindsUpThenFiresOnceThenRecovers()
        {
            Assert.IsNull(hand.TryCast(10, fireball));
            Assert.AreEqual(HandAction.Windup, hand.State);
            Assert.AreEqual("Hand is busy", hand.TryCast(10.1, fireball), "no second cast while casting");
            hand.Tick(10.59);
            Assert.AreEqual(0, hand.StrikeCount, "effect waits for the whole CastTime");
            hand.Tick(10.61);
            Assert.AreEqual(1, hand.StrikeCount);
            Assert.AreSame(fireball, hand.Spell);
            hand.Tick(10.6 + book.Behaviour.StrikeTime + book.Behaviour.RecoveryTime + 0.01);
            Assert.IsTrue(hand.IsIdle);
            Assert.AreEqual(1, hand.StrikeCount);
        }

        [Test]
        public void HealChannelsAndCanBeInterrupted()
        {
            hand.TryCast(0, heal);
            hand.Tick(0.5);
            Assert.AreEqual(HandAction.Strike, hand.State);
            Assert.AreEqual(0.5, hand.StrikeStart, 1e-9);
            hand.Tick(3.4);
            Assert.AreEqual(HandAction.Strike, hand.State, "channel lasts HealDuration");
            hand.Interrupt(3.4);
            Assert.AreEqual(HandAction.Recovery, hand.State);
        }

        [Test]
        public void OnlyABookCasts()
        {
            var sword = Make<ItemDefinition>();
            sword.Kind = ItemKind.Sword;
            sword.Behaviour = Make<ItemBehaviourConfig>();
            hand.SetItem(sword);
            Assert.IsNotNull(hand.TryCast(0, fireball));
            hand.SetItem(null);
            Assert.IsNotNull(hand.TryCast(0, fireball));
            Assert.IsTrue(book.Equippable);
        }

        [Test]
        public void SwordAttackIsNotTakenForASpell()
        {
            hand.TryCast(0, fireball);
            hand.Tick(5);
            var sword = Make<ItemDefinition>();
            sword.Kind = ItemKind.Sword;
            sword.Behaviour = Make<ItemBehaviourConfig>();
            hand.SetItem(sword);
            Assert.IsNull(hand.TryAttack(6));
            Assert.IsNull(hand.Spell);
        }

        [Test]
        public void ComboCastsOnLastKeyAndRestartsOnAMistake()
        {
            var combo = new SpellCombo();
            combo.Start("DRRU");
            Assert.IsFalse(combo.Feed('D', 0));
            Assert.IsFalse(combo.Feed('R', 0));
            Assert.IsFalse(combo.Feed('U', 1), "wrong key");
            Assert.AreEqual(0, combo.Progress);
            Assert.AreEqual(1, combo.FailTime);
            foreach (char k in "DRR") Assert.IsFalse(combo.Feed(k, 2));
            Assert.IsTrue(combo.Feed('U', 2));
            Assert.AreEqual(0, combo.Progress, "ready to be typed again");
            combo.Start("");
            Assert.IsFalse(combo.Feed('U', 3), "no combo: nothing to type");
            Assert.AreEqual("\u2193\u2192\u2192\u2191", SpellCombo.Arrows("DRRU"));
        }

        [Test]
        public void FireballHomesOnTheNearestZombieAhead()
        {
            Vector3 at = Vector3.zero, flight = Vector3.forward;
            Assert.AreEqual(5f, Fireball.HomingScore(at, flight, new Vector3(3f, 0f, 4f), 14f, 75f), 1e-4f);
            Assert.IsTrue(float.IsPositiveInfinity(Fireball.HomingScore(at, flight, new Vector3(0f, 0f, 20f), 14f, 75f)), "too far");
            Assert.IsTrue(float.IsPositiveInfinity(Fireball.HomingScore(at, flight, new Vector3(0f, 0f, -3f), 14f, 75f)), "behind");
            var turned = Fireball.Steer(flight, Vector3.right, 150f, 0.1f);
            Assert.AreEqual(15f, Vector3.Angle(flight, turned), 0.01f, "turn rate caps the turn");
            Assert.AreEqual(0f, Vector3.Angle(Vector3.right, Fireball.Steer(flight, Vector3.right, 150f, 1f)), 0.01f, "never overshoots");
        }

        [Test]
        public void PotionIsDrunkOnceWhenItWouldHelp()
        {
            var potion = Make<ItemDefinition>();
            potion.Kind = ItemKind.HealthPotion;
            potion.Behaviour = Make<ItemBehaviourConfig>();
            potion.Behaviour.DrinkTime = 0.9f;
            Assert.IsTrue(potion.Equippable && potion.IsPotion);
            Assert.IsFalse(HandActionMachine.PotionWanted(ItemKind.HealthPotion, 100f, 100f, 0f, 100f), "full HP: keep it");
            Assert.IsTrue(HandActionMachine.PotionWanted(ItemKind.HealthPotion, 60f, 100f, 100f, 100f));
            Assert.IsTrue(HandActionMachine.PotionWanted(ItemKind.ManaPotion, 100f, 100f, 99f, 100f));
            Assert.IsFalse(HandActionMachine.PotionWanted(ItemKind.Sword, 1f, 100f, 1f, 100f));

            Assert.IsNotNull(hand.TryDrink(0), "a book is not drunk");
            hand.SetItem(potion);
            Assert.IsNull(hand.TryDrink(0));
            Assert.AreEqual("Hand is busy", hand.TryDrink(0.1));
            hand.Tick(0.89);
            Assert.AreEqual(0, hand.StrikeCount, "takes the whole DrinkTime");
            hand.Tick(0.91);
            Assert.AreEqual(1, hand.StrikeCount);
            Assert.IsNull(hand.Spell, "not mistaken for a spell");
        }

        [Test]
        public void FireballStopsAtAWallAndIgnoresTheCaster()
        {
            var caster = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objects.Add(caster);
            objects.Add(wall);
            wall.transform.position = new Vector3(0f, 1f, 5f);
            wall.transform.localScale = new Vector3(4f, 4f, 0.2f);
            Physics.SyncTransforms();
            var casterCollider = caster.GetComponent<Collider>();
            Vector3 start = new Vector3(0f, 1f, 0f); // inside the caster's own capsule
            Assert.IsTrue(Fireball.Sweep(start, Vector3.forward, 10f, 0.15f, Physics.DefaultRaycastLayers, casterCollider, out float at));
            Assert.AreEqual(4.9f - 0.15f, at, 0.02f);
            Assert.IsFalse(Fireball.Sweep(start, Vector3.forward, 3f, 0.15f, Physics.DefaultRaycastLayers, casterCollider, out _));
            Assert.IsFalse(Fireball.Sweep(start, Vector3.back, 10f, 0.15f, Physics.DefaultRaycastLayers, casterCollider, out _), "own body never stops it");
        }
    }
}
