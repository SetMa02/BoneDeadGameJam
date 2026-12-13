using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class BossTests
    {
        static BossConfig Config()
        {
            var c = ScriptableObject.CreateInstance<BossConfig>();
            c.Health = 100f; c.Phase2At = 0.5f; c.FirstAttackDelay = 1f; c.AttackPause = 2f;
            c.CrossWarnTime = 2f; c.CrossTurn = 45f; c.CircleCount = 3; c.CircleInterval = 1.5f; c.CircleWarnTime = 2f; c.CircleBurnTime = 1.5f;
            return c;
        }

        [Test]
        public void WaitsForTheArenaThenCrossThenThreeCirclesThatBurstWhereDropped()
        {
            var brain = new BossBrain(Config());
            var hits = new List<BossBrain.Hit>();
            brain.Tick(0, false, Vector3.zero, hits);
            Assert.AreEqual(BossState.Idle, brain.State);
            brain.Tick(1, true, Vector3.zero, hits);
            Assert.AreEqual(BossState.Fight, brain.State);
            brain.Tick(2, true, Vector3.zero, hits);
            Assert.AreEqual(BossState.Cross, brain.State);
            Assert.AreEqual(0f, brain.CrossAngle, 0.01f, "the first cross lines up with the boss");
            brain.Tick(3.9, true, Vector3.zero, hits);
            Assert.IsEmpty(hits, "the cross is only shown during its warning");
            brain.Tick(4, true, Vector3.zero, hits);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(BossBrain.HitKind.Cross, hits[0].Kind);

            hits.Clear();
            brain.Tick(6, true, new Vector3(1, 0, 0), hits);
            Assert.AreEqual(BossState.Circles, brain.State);
            Assert.AreEqual(1, brain.Circles.Count);
            brain.Tick(7.5, true, new Vector3(2, 0, 0), hits);
            brain.Tick(9, true, new Vector3(3, 0, 0), hits);
            Assert.AreEqual(3, brain.Circles.Count, "three circles, 1.5 s apart");
            Assert.AreEqual(BossState.Fight, brain.State);
            Assert.AreEqual(1, hits.Count, "the first circle burst 2 s after it appeared");
            Assert.AreEqual(new Vector3(1, 0, 0), hits[0].At, "it stays where it was dropped");
            brain.Tick(10.5, true, Vector3.zero, hits);
            brain.Tick(11, true, Vector3.zero, hits);
            Assert.AreEqual(3, hits.Count);
            brain.Tick(12.6, true, Vector3.zero, hits);
            Assert.IsEmpty(brain.Circles, "burnt out");
            brain.Tick(13, true, Vector3.zero, hits);
            Assert.AreEqual(BossState.Cross, brain.State, "then the cross again");
            Assert.AreEqual(45f, brain.CrossAngle, 0.01f, "turned 45 degrees");
        }

        [Test]
        public void SecondPhaseAtHalfHealthThenDies()
        {
            var brain = new BossBrain(Config());
            Assert.IsFalse(brain.TakeDamage(49f, 0));
            Assert.AreEqual(1, brain.Phase);
            Assert.IsFalse(brain.TakeDamage(1f, 0));
            Assert.AreEqual(2, brain.Phase);
            Assert.IsTrue(brain.TakeDamage(60f, 0));
            Assert.AreEqual(BossState.Death, brain.State);
            Assert.IsFalse(brain.TakeDamage(10f, 1), "dead stays dead");
        }

        [Test]
        public void CrossAndCircleAreas()
        {
            Assert.IsTrue(BossBrain.InCross(new Vector3(0, 0, 10), Vector3.zero, 0f, 3f, 18f));
            Assert.IsTrue(BossBrain.InCross(new Vector3(-17, 0, 1.4f), Vector3.zero, 0f, 3f, 18f));
            Assert.IsFalse(BossBrain.InCross(new Vector3(5, 0, 5), Vector3.zero, 0f, 3f, 18f), "between the arms is safe");
            Assert.IsTrue(BossBrain.InCross(new Vector3(5, 0, 5), Vector3.zero, 45f, 3f, 18f), "the X covers the diagonal");
            Assert.IsFalse(BossBrain.InCross(new Vector3(0, 0, 19), Vector3.zero, 0f, 3f, 18f), "past the arm's end");
            Assert.IsTrue(BossBrain.InCircle(new Vector3(2, 5, 0), new Vector3(0, 0, 0.5f), 2.2f), "height does not matter");
            Assert.IsFalse(BossBrain.InCircle(new Vector3(2.5f, 0, 0), Vector3.zero, 2.2f));
        }

        [Test]
        public void FogWallSidesTellArenaFromCorridor()
        {
            var wall = new Vector3(0, 0, 5); var normal = Vector3.forward; var boss = new Vector3(0, 0, 15);
            Assert.IsTrue(BossFogWall.SameSide(wall, normal, new Vector3(3, 0, 8), boss), "in the arena");
            Assert.IsFalse(BossFogWall.SameSide(wall, normal, new Vector3(0, 0, 2), boss), "in the corridor behind the fog");
            Assert.IsTrue(BossFogWall.SameSide(wall, -normal, new Vector3(3, 0, 8), boss), "the wall's facing does not matter");
        }

        [Test]
        public void SwordHurtsOnlyFromTheSecondPhase()
        {
            var brain = new BossBrain(Config());
            Assert.IsFalse(brain.SwordHurts, "phase 1: fireballs only");
            brain.TakeDamage(50f, 0);
            Assert.IsTrue(brain.SwordHurts, "phase 2: swords too");
        }
    }
}
