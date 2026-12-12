using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class HarpyTests
    {
        const double Dt = 0.02;
        HarpyConfig config;

        [SetUp] public void SetUp() => config = ScriptableObject.CreateInstance<HarpyConfig>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(config);

        static int Run(HarpyBrain brain, ref double now, double until, float distance, bool sight, bool inView, bool arrived = false)
        {
            int hits = 0;
            for (; now < until; now += Dt)
                if (brain.Tick(now, distance, sight, inView, arrived) == HarpyBrain.Command.ResolveHit) hits++;
            return hits;
        }

        [Test]
        public void NoticesOnlyWithLineOfSight()
        {
            var brain = new HarpyBrain(config);
            double now = 0;
            Run(brain, ref now, 1, 8f, false, true);
            Assert.AreEqual(HarpyState.Idle, brain.State, "behind a wall: does not notice");
            Run(brain, ref now, 1.1, 8f, true, true);
            Assert.AreEqual(HarpyState.Hover, brain.State);
            Run(brain, ref now, 2, 19f, true, true);
            Assert.AreEqual(HarpyState.Idle, brain.State, "beyond LoseTargetRadius: back to the perch");
        }

        [Test]
        public void DivesOnlyFromInsideTheViewAndInRange()
        {
            var brain = new HarpyBrain(config);
            double now = 0;
            Run(brain, ref now, 0.1, 8f, true, false);
            Run(brain, ref now, 5, 8f, true, false);
            Assert.AreEqual(HarpyState.Hover, brain.State, "out of the chimera's view: never attacks");
            Run(brain, ref now, 8, 11f, true, true);
            Assert.AreEqual(HarpyState.Hover, brain.State, "in view but beyond DiveRange");
            Run(brain, ref now, 8.1, 8f, true, true);
            Assert.AreEqual(HarpyState.Windup, brain.State);
        }

        [Test]
        public void ScreechThenDiveThenOneHitThenRecovery()
        {
            var brain = new HarpyBrain(config);
            double now = 0;
            Run(brain, ref now, 0.1, 8f, true, true);
            Run(brain, ref now, 0.1 + config.FirstAttackDelay + Dt, 8f, true, true);
            Assert.AreEqual(HarpyState.Windup, brain.State);
            HarpyBrain.Command start = HarpyBrain.Command.None;
            for (; brain.State == HarpyState.Windup; now += Dt) start = brain.Tick(now, 8f, true, true, false);
            Assert.AreEqual(HarpyBrain.Command.StartDive, start);
            Assert.AreEqual(HarpyState.Dive, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, now + 0.3, 3f, true, true), "still flying");
            Assert.AreEqual(1, Run(brain, ref now, now + 0.1, 1f, true, true, arrived: true), "the blow is checked once");
            Assert.AreEqual(HarpyState.Recovery, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, now + config.RecoveryDuration + config.AttackCooldown - 0.3, 6f, true, true));
            Assert.AreEqual(HarpyState.Hover, brain.State, "cooldown before the next screech");
        }

        [Test]
        public void TwoFireballsKillOneKillsWhileAttacking()
        {
            const float fireball = 60f; // SpellConfig.BlastDamage
            var calm = new HarpyBrain(config);
            Assert.IsFalse(calm.TakeDamage(fireball, 0, out _));
            Assert.IsTrue(calm.TakeDamage(fireball, 1, out _), "second fireball");

            var attacking = new HarpyBrain(config);
            double now = 0;
            Run(attacking, ref now, 0.1, 8f, true, true);
            Run(attacking, ref now, 0.1 + config.FirstAttackDelay + Dt, 8f, true, true);
            Assert.AreEqual(HarpyState.Windup, attacking.State);
            Assert.IsTrue(attacking.TakeDamage(fireball, now, out float taken), "one fireball while it screeches");
            Assert.AreEqual(fireball * config.DamageTakenWhileAttacking, taken);
        }

        [Test]
        public void BlockedDiveStunsThenItFliesBackAndTwoSwordSwingsKillItStunned()
        {
            var brain = new HarpyBrain(config);
            double now = 0;
            Run(brain, ref now, 0.1, 8f, true, true);
            Run(brain, ref now, 0.1 + config.FirstAttackDelay + config.WindupDuration + 0.1, 8f, true, true);
            Assert.AreEqual(1, Run(brain, ref now, now + Dt, 1f, true, true, arrived: true));
            brain.Stun(now); // the shield took the blow
            Assert.AreEqual(HarpyState.Stunned, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, now + config.StunDuration - 0.1, 1f, true, true), "no attack while stunned");
            Assert.AreEqual(HarpyState.Stunned, brain.State);
            Assert.IsFalse(brain.TakeDamage(35f, now, out float taken), "a full sword swing");
            Assert.AreEqual(35f * config.DamageTakenWhileStunned, taken);
            Assert.AreEqual(HarpyState.Stunned, brain.State, "a hit does not wake it");
            Assert.IsTrue(brain.TakeDamage(35f, now, out _), "the second swing kills it (90 HP)");

            var other = new HarpyBrain(config);
            now = 0;
            other.Stun(now);
            Run(other, ref now, config.StunDuration + 0.05, 1f, true, true);
            Assert.AreEqual(HarpyState.Recovery, other.State, "flies back up after the stun");
        }

        [Test]
        public void HitInterruptsTheDive()
        {
            var brain = new HarpyBrain(config);
            double now = 0;
            Run(brain, ref now, 0.1, 8f, true, true);
            Run(brain, ref now, 0.1 + config.FirstAttackDelay + config.WindupDuration + 0.1, 8f, true, true);
            Assert.AreEqual(HarpyState.Dive, brain.State);
            Assert.IsFalse(brain.TakeDamage(20f, now, out _));
            Assert.AreEqual(HarpyState.Hurt, brain.State, "knocked out of the dive");
            Assert.AreEqual(0, Run(brain, ref now, now + 1, 1f, true, true, arrived: true), "an interrupted dive never hits");
        }

        [Test]
        public void CirclesRoundIntoTheViewAndKeepsItsDistance()
        {
            Vector3 head = new Vector3(0f, 1.6f, 0f), forward = Vector3.forward;
            Vector3 behind = new Vector3(0f, 2f, -6f);
            Assert.IsFalse(HarpyAI.InView(forward, head, behind, 35f));
            Vector3 p = behind;
            for (int i = 0; i < 200; i++) p = HarpyAI.OrbitPoint(head, forward, p, 6f, 2f, 2f);
            Assert.IsTrue(HarpyAI.InView(forward, head, p, 35f), "came round to the front");
            Assert.AreEqual(6f, new Vector2(p.x - head.x, p.z - head.z).magnitude, 1e-3f);
            Assert.AreEqual(2f, p.y, 1e-5f);
        }
    }
}
