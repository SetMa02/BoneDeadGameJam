using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class HandSyncTests
    {
        HandControlConfig config;

        [SetUp]
        public void SetUp() => config = ScriptableObject.CreateInstance<HandControlConfig>(); // SendRate 20, ResendAfter 0.25

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(config);

        [Test]
        public void HitstopFreezesThenEasesBackWithinOneSecond()
        {
            // Defaults: frozen 0.1 s, then 0.2 rising to 1 by 1 s.
            Assert.AreEqual(1f, config.Hitstop(-1f));
            Assert.AreEqual(0f, config.Hitstop(0.05f));
            Assert.AreEqual(0.2f, config.Hitstop(0.1f), 1e-4f);
            Assert.AreEqual(0.6f, config.Hitstop(0.55f), 1e-4f);
            Assert.AreEqual(1f, config.Hitstop(1f));
            Assert.AreEqual(1f, config.Hitstop(5f));
        }

        [Test]
        public void SenderIsRateLimitedAndOnlySendsChanges()
        {
            var s = new HandPoseSender(config);
            Assert.IsTrue(s.ShouldSend(Vector2.zero, 0.0, 0, out int seq1));
            Assert.AreEqual(1, seq1);
            Assert.IsFalse(s.ShouldSend(new Vector2(0.5f, 0f), 0.02, 1, out _), "faster than SendRate");
            Assert.IsTrue(s.ShouldSend(new Vector2(0.5f, 0f), 0.06, 1, out int seq2));
            Assert.AreEqual(2, seq2);
            Assert.IsFalse(s.ShouldSend(new Vector2(0.5f, 0f), 0.2, 2, out _), "unchanged and confirmed");
        }

        [Test]
        public void SenderResendsUnconfirmedPose()
        {
            var s = new HandPoseSender(config);
            s.ShouldSend(new Vector2(0.3f, 0.3f), 0.0, 0, out _);
            Assert.IsFalse(s.ShouldSend(new Vector2(0.3f, 0.3f), 0.1, 0, out _), "too early to resend");
            Assert.IsTrue(s.ShouldSend(new Vector2(0.3f, 0.3f), 0.3, 0, out int seq), "lost packet is resent");
            Assert.AreEqual(2, seq, "resend uses a new sequence so the server accepts it");
            Assert.IsFalse(s.ShouldSend(new Vector2(0.3f, 0.3f), 0.7, 2, out _), "confirmed: no more resends");
        }

        [Test]
        public void SenderResetStartsSequenceOver()
        {
            var s = new HandPoseSender(config);
            s.ShouldSend(Vector2.one, 0.0, 0, out _);
            s.Reset();
            Assert.IsTrue(s.ShouldSend(Vector2.one, 0.01, 0, out int seq));
            Assert.AreEqual(1, seq);
        }

        [Test]
        public void InterpolatesBetweenSamplesAndHoldsAtEnds()
        {
            var p = new PoseInterpolator(0.1);
            p.Add(1.0, new Vector2(0f, 0f));
            p.Add(1.05, new Vector2(1f, 0f));
            Assert.AreEqual(0f, p.Sample(0.5, Vector2.one).x, 1e-4f, "before first sample");
            Assert.AreEqual(0.5f, p.Sample(1.025, Vector2.one).x, 1e-4f);
            Assert.AreEqual(1f, p.Sample(5.0, Vector2.zero).x, 1e-4f, "no extrapolation past newest");
        }

        [Test]
        public void AfterPauseOldPoseIsHeldUntilJustBeforeNewSample()
        {
            var p = new PoseInterpolator(0.1);
            p.Add(1.0, new Vector2(0f, 0f));
            p.Add(5.0, new Vector2(1f, 0f)); // hand stood still for 4 s, then moved
            Assert.AreEqual(0f, p.Sample(4.8, Vector2.one).x, 1e-4f, "still at old pose during the pause");
            Assert.AreEqual(0.5f, p.Sample(4.95, Vector2.one).x, 1e-4f, "moves only in the last holdGap");
        }

        [Test]
        public void LateSampleIsInsertedInOrder()
        {
            var p = new PoseInterpolator(1.0);
            p.Add(1.0, new Vector2(0f, 0f));
            p.Add(1.2, new Vector2(1f, 0f));
            p.Add(1.1, new Vector2(0.2f, 0f));
            Assert.AreEqual(0.2f, p.Sample(1.1, Vector2.zero).x, 1e-4f);
        }

        [Test]
        public void PoseIsClampedToUnitRange()
        {
            Assert.AreEqual(new Vector2(1f, -1f), HandPoseState.Clamp(new Vector2(3f, -7f)));
        }
    }
}
