using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    /// Sword swipe measuring and damage, shared HP with magic, shield area and recoil.
    public class CombatTests
    {
        ItemBehaviourConfig sword;

        [SetUp] public void SetUp() => sword = ScriptableObject.CreateInstance<ItemBehaviourConfig>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(sword);

        static SwipeMeter Swing(float fps, float duration, float travel, float window)
        {
            var meter = new SwipeMeter();
            for (double t = 0; t <= duration + 1e-6; t += 1.0 / fps)
                meter.Add(t, new Vector2(travel * 0.5f - travel * (float)(t / duration), 0f), window);
            return meter;
        }

        [Test]
        public void SwipeSpeedDoesNotDependOnFrameRate()
        {
            float slow = Swing(30f, 0.15f, 1.2f, sword.SwipeSampleWindow).PeakSpeed;
            float fast = Swing(240f, 0.15f, 1.2f, sword.SwipeSampleWindow).PeakSpeed;
            Assert.That(slow, Is.EqualTo(8f).Within(0.4f));
            Assert.That(fast, Is.EqualTo(8f).Within(0.4f));
        }

        [Test]
        public void JitterIsNotASwing()
        {
            var meter = new SwipeMeter();
            for (int i = 0; i < 200; i++) meter.Add(i / 240.0, new Vector2(i % 2 == 0 ? 0.01f : -0.01f, 0f), sword.SwipeSampleWindow);
            Assert.Less(meter.Distance, sword.MinSwipeDistance);
            Assert.Less(sword.SwingPower(meter.PeakSpeed), 0f);
        }

        [Test]
        public void OneSpikeCannotMaxTheSpeed()
        {
            // A single 1/240 s frame jumping 0.1: raw frame speed 24, windowed speed far lower.
            var meter = new SwipeMeter();
            for (int i = 0; i < 60; i++) meter.Add(i / 240.0, new Vector2(i >= 30 ? 0.1f : 0f, 0f), sword.SwipeSampleWindow);
            Assert.Less(meter.PeakSpeed, 2f);
        }

        [Test]
        public void ServerPeakOnlyCountsRecentPoses()
        {
            var meter = Swing(20f, 0.2f, 1.2f, float.PositiveInfinity);
            Assert.Greater(meter.PeakSince(0, 0.1f), 4f);
            Assert.AreEqual(0f, meter.PeakSince(10, 0.1f));
        }

        [Test]
        public void DamageFollowsSwingSpeed()
        {
            Assert.Less(sword.SwingPower(sword.MinSwipeSpeed - 0.01f), 0f);
            Assert.AreEqual(0f, sword.DamageFor(sword.SwingPower(0.5f)));
            Assert.AreEqual(sword.MinDamage, sword.DamageFor(sword.SwingPower(sword.MinSwipeSpeed)), 1e-4f);
            Assert.AreEqual(sword.MaxDamage, sword.DamageFor(sword.SwingPower(sword.MaxSwipeSpeed * 3f)), 1e-4f);
            float mid = sword.DamageFor(sword.SwingPower((sword.MinSwipeSpeed + sword.MaxSwipeSpeed) / 2f));
            Assert.That(mid, Is.GreaterThan(sword.MinDamage).And.LessThan(sword.MaxDamage));
        }

        [Test]
        public void MagicAbsorbsFirstThenHealth()
        {
            float health = 100f, magic = 10f;
            Assert.AreEqual(10f, HealthPool.Apply(15f, ref health, ref magic));
            Assert.AreEqual(95f, health);
            Assert.AreEqual(0f, magic);

            magic = 30f;
            Assert.AreEqual(15f, HealthPool.Apply(15f, ref health, ref magic));
            Assert.AreEqual(95f, health);
            Assert.AreEqual(15f, magic);

            HealthPool.Apply(500f, ref health, ref magic);
            Assert.AreEqual(0f, health);
        }

        [Test]
        public void RecoilFliesOutThenRecovers()
        {
            var state = new HandRecoilState { Push = new Vector2(0.9f, 0f), StartTime = 10, ShieldDef = 2 };
            Assert.AreEqual(Vector2.zero, HandRecoil.Offset(state, sword, 10));
            Assert.AreEqual(0.9f, HandRecoil.Offset(state, sword, 10 + sword.RecoilDuration).x, 1e-3f);
            Assert.AreEqual(0f, HandRecoil.Offset(state, sword, 10 + sword.RecoilDuration + sword.RecoilRecoveryTime).x, 1e-3f);

            Assert.AreEqual(sword.MinimumControlMultiplier, HandRecoil.Control(state, sword, 10.05), 1e-4f);
            float half = HandRecoil.Control(state, sword, 10 + sword.RecoilDuration + sword.RecoilRecoveryTime / 2);
            Assert.That(half, Is.GreaterThan(sword.MinimumControlMultiplier).And.LessThan(1f));
            Assert.AreEqual(1f, HandRecoil.Control(state, sword, 100), 1e-4f);
            Assert.AreEqual(1f, HandRecoil.Control(default, sword, 10.05));
        }

        [Test]
        public void SixAttackDirectionsPushDifferently()
        {
            var pushes = new List<Vector2>();
            foreach (float x in new[] { -0.4f, 0.4f })
                foreach (float y in new[] { 0.5f, 0.1f, -0.3f })
                    pushes.Add(HandRecoil.PushFor(new Vector2(x, y), sword));
            for (int i = 0; i < pushes.Count; i++)
                for (int j = i + 1; j < pushes.Count; j++)
                    Assert.Greater((pushes[i] - pushes[j]).magnitude, 0.05f, $"{i} vs {j}");
            Assert.Greater(pushes[0].x, 0f, "a blow from the left throws the hand right");
            Assert.Less(pushes[0].y, 0f, "a blow from above throws the hand down");
        }

        [Test]
        public void ShieldBlocksOnlyWhereItIsOnScreen()
        {
            Vector3 head = Vector3.zero, ahead = new Vector3(0f, 0f, 2f);
            Assert.IsTrue(ShieldGuard.Blocks(head, Quaternion.identity, ahead, new Vector2(0.5f, 0.5f), 0.15f, 75f, 16f / 9f));
            Assert.IsFalse(ShieldGuard.Blocks(head, Quaternion.identity, ahead, new Vector2(0.9f, 0.5f), 0.15f, 75f, 16f / 9f));
            // Shield at the screen's right: blocks a blow from the right, not from the left.
            var right = new Vector2(0.75f, 0.5f);
            float tan = Mathf.Tan(37.5f * Mathf.Deg2Rad);
            var fromRight = new Vector3(0.5f * tan * 16f / 9f * 2f, 0f, 2f);
            Assert.IsTrue(ShieldGuard.Blocks(head, Quaternion.identity, fromRight, right, 0.1f, 75f, 16f / 9f));
            Assert.IsFalse(ShieldGuard.Blocks(head, Quaternion.identity, new Vector3(-fromRight.x, 0f, 2f), right, 0.1f, 75f, 16f / 9f));
            // Turning the view turns the area with it.
            var turned = Quaternion.Euler(0f, 90f, 0f);
            Assert.IsTrue(ShieldGuard.Blocks(head, turned, new Vector3(2f, 0f, 0f), new Vector2(0.5f, 0.5f), 0.15f, 75f, 16f / 9f));
        }
    
        [Test]
        public void FeelSpringSettlesAndShakeScalesWithTrauma()
        {
            var feel = ScriptableObject.CreateInstance<FeelConfig>();
            float x = 0f, v = -GameFeel.Impulse(0.07f, feel.KickStiffness), low = 0f;
            for (int i = 0; i < 120; i++) { GameFeel.Spring(ref x, ref v, feel.KickStiffness, feel.KickDamping, 1f / 60f); low = Mathf.Min(low, x); }
            Assert.That(low, Is.InRange(-0.09f, -0.05f), "footfall drops about FootfallDrop");
            Assert.AreEqual(0f, x, 0.005f, "and comes back within 2 s");
            GameFeel.Shake(0f, 1.3f, feel, out var calm, out _);
            Assert.AreEqual(Vector3.zero, calm);
            GameFeel.Shake(1f, 1.3f, feel, out var full, out _);
            Assert.That(full.magnitude, Is.GreaterThan(0f).And.LessThanOrEqualTo(feel.MaxShakeAngle * 1.8f));
            Assert.Less(feel.HealthDamageCurve.Evaluate(0.1f), feel.HealthDamageCurve.Evaluate(1f), "low HP hits weaker");
            Object.DestroyImmediate(feel);
        }
    }
}
