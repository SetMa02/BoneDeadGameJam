using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class WitchTests
    {
        const double Dt = 0.02;
        WitchConfig config;

        [SetUp] public void SetUp() => config = ScriptableObject.CreateInstance<WitchConfig>(); // detect 14, first shot 1 s, aim 0.9, cooldown 2.5
        [TearDown] public void TearDown() => Object.DestroyImmediate(config);

        static int Run(WitchBrain brain, ref double now, double until, float distance, bool sight)
        {
            int shots = 0;
            for (; now < until; now += Dt)
                if (brain.Tick(now, distance, sight)) shots++;
            return shots;
        }

        [Test]
        public void ShootsOnlyWhenSheSeesTheChimera()
        {
            var brain = new WitchBrain(config);
            double now = 0;
            Assert.AreEqual(0, Run(brain, ref now, 5, 8f, false), "behind a wall");
            Assert.AreEqual(0, Run(brain, ref now, 10, 30f, true), "too far");
            Assert.AreEqual(WitchState.Idle, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, 10.5, 8f, true), "first shot waits FirstShotDelay + AimDuration");
            Assert.AreEqual(1, Run(brain, ref now, 12.1, 8f, true), "noticed at 10, aims at 11, shoots at 11.9");
        }

        [Test]
        public void KeepsShootingWithACooldown()
        {
            var brain = new WitchBrain(config);
            double now = 0;
            // 1.9 s to the first shot, then one every 2.5 + 0.9 s: shots at 1.9, 5.3, 8.7.
            Assert.AreEqual(3, Run(brain, ref now, 9, 8f, true));
        }

        [Test]
        public void LosingSightWhileAimingCancelsTheShot()
        {
            var brain = new WitchBrain(config);
            double now = 0;
            Run(brain, ref now, 1.5, 8f, true);
            Assert.AreEqual(WitchState.Aim, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, 1.6, 8f, false));
            Assert.AreEqual(WitchState.Cooldown, brain.State);
        }

        [Test]
        public void HitWhileAimingStopsTheShotAndHitsKillHer()
        {
            var brain = new WitchBrain(config); // 70 HP
            double now = 0;
            Run(brain, ref now, 1.5, 8f, true);
            Assert.IsFalse(brain.TakeDamage(30f, now));
            Assert.AreEqual(WitchState.Hurt, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, 2.5, 8f, true), "no shot right after the hit");
            Assert.IsFalse(brain.TakeDamage(30f, now));
            Assert.IsTrue(brain.TakeDamage(30f, now));
            Assert.AreEqual(WitchState.Death, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, 10, 8f, true), "dead witches do not shoot");
        }

        [Test]
        public void SwordRaisesHerShieldAndOnlyFireDamagesHer()
        {
            var brain = new WitchBrain(config);
            double now = 0;
            Run(brain, ref now, 1.5, 8f, true); // noticed, aiming at 1.0
            Assert.AreEqual(WitchState.Aim, brain.State);
            brain.SwordBlocked(now);
            Assert.AreEqual(WitchState.Shield, brain.State, "a sword blow: shield, the shot is stopped");
            Assert.AreEqual(config.Health, brain.Health, "swords never hurt her");
            Assert.AreEqual(0, Run(brain, ref now, now + config.ShieldDuration - 0.1, 8f, true), "no shooting behind the shield");
            Assert.AreEqual(WitchState.Shield, brain.State);
            brain.SwordBlocked(now);
            Run(brain, ref now, now + config.ShieldDuration - 0.1, 8f, true);
            Assert.AreEqual(WitchState.Shield, brain.State, "each blow restarts the shield");
            Run(brain, ref now, now + 0.2, 8f, true);
            Assert.AreEqual(WitchState.Cooldown, brain.State, "then she goes back to shooting");

            brain.SwordBlocked(now);
            Assert.IsFalse(brain.TakeDamage(config.Health * 0.5f, now), "a fireball goes through the shield");
            Assert.AreEqual(WitchState.Hurt, brain.State);
            Assert.IsTrue(brain.TakeDamage(config.Health, now + 0.1));
            brain.SwordBlocked(now + 0.2);
            Assert.AreEqual(WitchState.Death, brain.State, "dead stays dead");
        }
    }
}
