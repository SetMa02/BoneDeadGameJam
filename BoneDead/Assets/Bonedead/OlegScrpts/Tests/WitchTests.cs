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
    }
}
