using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    /// Zombie decisions (state machine with explicit time), the palm the blow starts from, and the blow's line checks.
    public class ZombieTests
    {
        const float Dt = 1f / 30f;
        ZombieConfig config;
        readonly List<Object> objects = new List<Object>();

        [SetUp] public void SetUp() => config = ScriptableObject.CreateInstance<ZombieConfig>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in objects) Object.DestroyImmediate(o);
            objects.Clear();
            Object.DestroyImmediate(config);
        }

        // Runs the brain until `until`, returning how many blows it resolved.
        static int Run(ZombieBrain brain, ref double now, double until, float distance)
        {
            int hits = 0;
            for (; now < until; now += Dt)
                if (brain.Tick(now, distance) == ZombieBrain.Command.ResolveHit) hits++;
            return hits;
        }

        [Test]
        public void NoticesChasesAndGivesUp()
        {
            var brain = new ZombieBrain(config, 1);
            double now = 0;
            Run(brain, ref now, 1, 6f);
            Assert.AreEqual(ZombieState.Idle, brain.State, "6 m is beyond DetectionRadius 5");
            Run(brain, ref now, 2, 4.5f);
            Assert.AreEqual(ZombieState.Chase, brain.State);
            Run(brain, ref now, 3, 17f);
            Assert.AreEqual(ZombieState.Chase, brain.State, "keeps chasing until LoseTargetRadius");
            Run(brain, ref now, 4, 19f);
            Assert.AreEqual(ZombieState.Idle, brain.State);
        }

        [Test]
        public void SwingHitsOnceAfterTheWindupThenRecovers()
        {
            var brain = new ZombieBrain(config, 1);
            double now = 0;
            Run(brain, ref now, 0.1, 5f);
            Assert.AreEqual(0, Run(brain, ref now, 0.2, 1.5f));
            Assert.AreEqual(ZombieState.Windup, brain.State);
            double windupStart = brain.StateStart;
            Assert.AreEqual(0, Run(brain, ref now, windupStart + config.WindupDuration - 0.05, 1.5f), "no hit before the windup ends");
            Assert.AreEqual(1, Run(brain, ref now, windupStart + config.WindupDuration + config.AttackDuration + 0.1, 1.5f));
            Assert.AreEqual(ZombieState.Recovery, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, now + config.RecoveryDuration - 0.2, 1.5f), "no instant re-attack");
        }

        [Test]
        public void AfterRecoveryItDecidesByDistance()
        {
            foreach (var (distance, expected) in new[] { (1.5f, ZombieState.Windup), (6f, ZombieState.Chase), (25f, ZombieState.Idle) })
            {
                var brain = new ZombieBrain(config, 1);
                double now = 0;
                Run(brain, ref now, config.WindupDuration + config.AttackDuration + 0.2, 1.5f);
                Assert.AreEqual(ZombieState.Recovery, brain.State);
                Run(brain, ref now, now + config.RecoveryDuration + 0.1, distance);
                Assert.AreEqual(expected, brain.State, $"at {distance} m");
            }
        }

        [Test]
        public void AllSixDirectionsAreUsed()
        {
            var seen = new HashSet<(AttackHeight, bool)>();
            for (int seed = 0; seed < 200; seed++)
            {
                var brain = new ZombieBrain(config, seed);
                brain.Tick(0, 1f);   // notices
                brain.Tick(0.1, 1f); // in range: picks the swing
                seen.Add((brain.Height, brain.Flipped));
            }
            Assert.AreEqual(6, seen.Count);
        }

        [Test]
        public void DeathCancelsThePreparedSwing()
        {
            var brain = new ZombieBrain(config, 1);
            double now = 0;
            Run(brain, ref now, 0.5, 1.5f);
            Assert.AreEqual(ZombieState.Windup, brain.State);
            Assert.IsTrue(brain.TakeDamage(config.Health, now));
            Assert.AreEqual(ZombieState.Death, brain.State);
            Assert.AreEqual(0, Run(brain, ref now, 10, 1.5f));
            Assert.AreEqual(ZombieState.Death, brain.State);
            Assert.IsFalse(brain.TakeDamage(10f, now), "the dead take no damage");
        }

        [Test]
        public void HurtInterruptsAWindupOnlyOncePerCooldown()
        {
            var brain = new ZombieBrain(config, 1);
            double now = 0;
            Run(brain, ref now, 0.5, 1.5f);
            brain.TakeDamage(5f, now);
            Assert.AreEqual(ZombieState.Hurt, brain.State);
            Run(brain, ref now, now + config.HurtDuration + 0.05, 1.5f);
            Assert.AreEqual(ZombieState.Windup, brain.State, "swings again after the flinch");
            brain.TakeDamage(5f, now);
            Assert.AreEqual(ZombieState.Windup, brain.State, "within InterruptCooldown: no stun-lock");
            Assert.Greater(brain.HurtUntil, now, "still shows the hurt flash");
            Assert.AreEqual(config.Health - 10f, brain.Health, 1e-4f);
        }

        Sprite TestSprite()
        {
            var tex = new Texture2D(108, 192);
            var sprite = Sprite.Create(tex, new Rect(0, 0, 108, 192), new Vector2(0.5f, 20f / 1920f), 100f);
            objects.Add(tex);
            objects.Add(sprite);
            return sprite;
        }

        [Test]
        public void PalmIsOnTheScreenLeftAndMirrorsWithTheFlip()
        {
            config.AttackUpper = TestSprite();
            Vector3 feet = Vector3.zero, viewer = new Vector3(0f, 1.6f, -3f); // viewer looks along +z: +x is screen right
            var left = ZombiePose.Palm(config, feet, viewer, AttackHeight.Upper, false, ZombieState.Idle, 0f);
            var right = ZombiePose.Palm(config, feet, viewer, AttackHeight.Upper, true, ZombieState.Idle, 0f);
            Assert.AreEqual((0.162f - 0.5f) * 1.08f, left.x, 1e-3f);
            Assert.AreEqual(-left.x, right.x, 1e-3f);
            Assert.AreEqual((0.927f - 20f / 1920f) * 1.92f, left.y, 1e-3f);
        }

        [Test]
        public void StrikeStartsWhereTheWindupEnded()
        {
            config.AttackMiddle = TestSprite();
            Vector3 feet = new Vector3(2f, 0f, 1f), viewer = new Vector3(-1f, 1.6f, -2f);
            var endOfWindup = ZombiePose.Palm(config, feet, viewer, AttackHeight.Middle, true, ZombieState.Windup, config.WindupDuration);
            var hitMoment = ZombiePose.Palm(config, feet, viewer, AttackHeight.Middle, true, ZombieState.Attack, 0f);
            Assert.Less((endOfWindup - hitMoment).magnitude, 1e-4f);
        }

        GameObject Cube(Vector3 pos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = pos;
            go.transform.localScale = size;
            objects.Add(go);
            return go;
        }

        [Test]
        public void BlowNeedsReachAndAClearLine()
        {
            var attacker = Cube(new Vector3(0f, 1f, 0f), new Vector3(0.5f, 2f, 0.5f)).GetComponent<Collider>();
            var target = Cube(new Vector3(0f, 1.6f, 2f), new Vector3(0.4f, 0.4f, 0.4f)).GetComponent<Collider>();
            Physics.SyncTransforms();
            Vector3 palm = new Vector3(0f, 1.6f, 0f), head = target.transform.position;
            Assert.IsNull(ZombieAttack.Reach(palm, head, 2.6f, Physics.DefaultRaycastLayers, attacker, target), "own body and target are skipped");
            StringAssert.StartsWith("out of reach", ZombieAttack.Reach(palm, head, 1.5f, Physics.DefaultRaycastLayers, attacker, target));
            Cube(new Vector3(0f, 1.6f, 1f), new Vector3(2f, 2f, 0.2f)).name = "Wall";
            Physics.SyncTransforms();
            StringAssert.StartsWith("blocked by Wall", ZombieAttack.Reach(palm, head, 2.6f, Physics.DefaultRaycastLayers, attacker, target));
        }
    
        [Test]
        public void SilhouetteUntilAggroThenRevealed()
        {
            Assert.AreEqual(0f, ZombieView.Reveal(-1f, ZombieState.Idle, 0.016f, 0.6f), "spawns as a silhouette");
            Assert.AreEqual(1f, ZombieView.Reveal(-1f, ZombieState.Chase, 0.016f, 0.6f), "joining mid-chase: visible at once");
            float r = ZombieView.Reveal(0f, ZombieState.Chase, 0.3f, 0.6f);
            Assert.AreEqual(0.5f, r, 1e-5f, "half way after half RevealTime");
            r = ZombieView.Reveal(r, ZombieState.Windup, 0.3f, 0.6f);
            Assert.AreEqual(1f, r, 1e-5f);
            Assert.AreEqual(0.5f, ZombieView.Reveal(1f, ZombieState.Idle, 0.3f, 0.6f), 1e-5f, "gave up: fades back to a silhouette");
        }
    }
}
