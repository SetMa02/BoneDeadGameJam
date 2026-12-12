using NUnit.Framework;
using UnityEngine;

namespace Bonedead.Tests
{
    public class StepResolverTests
    {
        const StepDirection W = StepDirection.Forward;
        const StepDirection S = StepDirection.Backward;
        const Side P1 = Side.Left;
        const Side P2 = Side.Right;

        MovementConfig config;
        StepResolver r;
        int seq;
        double now;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<MovementConfig>();
            r = new StepResolver(config) { Active = true };
            seq = 0;
            now = 10.0;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(config);

        // Submit at the current time, let the conflict window close, then finish the step.
        Step Press(Side side, StepDirection dir, bool finish = true)
        {
            r.SubmitStep(side, dir, ++seq, now);
            Advance(config.ConflictWindow + 0.001);
            var step = r.Current;
            if (finish) FinishSteps();
            return step;
        }

        void Advance(double seconds)
        {
            now += seconds;
            r.Tick(now, (float)seconds);
        }

        void FinishSteps()
        {
            while (r.Current != null) r.ConsumeStep(r.Current.Remaining, false);
        }

        [Test]
        public void SamePlayerCannotStepTwice()
        {
            Assert.NotNull(Press(P1, W));
            Assert.IsNull(Press(P1, W));
            Assert.AreEqual(P2, r.ExpectedSide);
        }

        [Test]
        public void EitherPlayerMayStart()
        {
            Assert.AreEqual(Side.None, r.ExpectedSide);
            Assert.NotNull(Press(P2, W));
            Assert.AreEqual(P1, r.ExpectedSide);
        }

        [Test]
        public void AlternatingStepsChainAndCapAtMax()
        {
            var sides = new[] { P1, P2 };
            float last = 0f;
            for (int i = 0; i < 10; i++)
            {
                last = Press(sides[i % 2], W).Multiplier;
                Advance(0.2);
            }
            Assert.AreEqual(config.MaxSpeedMultiplier, last, 1e-4f);
        }

        [Test]
        public void SecondStepAddsIncrement()
        {
            Assert.AreEqual(1f, Press(P1, W).Multiplier, 1e-4f);
            Advance(0.2);
            Assert.AreEqual(1f + config.SpeedIncreasePerChainedStep, Press(P2, W).Multiplier, 1e-4f);
        }

        [Test]
        public void CadenceBoundaryIsInclusive()
        {
            // Receive times exactly CadenceWindow apart keep the chain.
            r.SubmitStep(P1, W, ++seq, 10.0);
            r.Tick(10.1, 0.1f);
            FinishSteps();
            r.SubmitStep(P2, W, ++seq, 10.5);
            r.Tick(10.6, 0.1f);
            Assert.Greater(r.Current.Multiplier, 1f);
        }

        [Test]
        public void PauseOverWindowResetsSpeedButKeepsTurnOrder()
        {
            Press(P1, W);
            Advance(0.6);
            Assert.IsNull(Press(P1, W), "same player still rejected after pause");
            Assert.AreEqual(P2, r.ExpectedSide);
            Assert.AreEqual(1f, Press(P2, W).Multiplier, 1e-4f);
        }

        [Test]
        public void DirectionChangeResetsSpeedKeepsAlternation()
        {
            Press(P1, W);
            Advance(0.2);
            var back = Press(P2, S);
            Assert.AreEqual(S, back.Direction);
            Assert.AreEqual(1f, back.Multiplier, 1e-4f);
            Assert.AreEqual(P1, r.ExpectedSide);
        }

        [Test]
        public void OppositeStepsInConflictWindowStall()
        {
            Press(P1, W);
            Advance(0.3);
            r.SubmitStep(P2, S, ++seq, now);
            r.SubmitStep(P1, W, ++seq, now + 0.03);
            Advance(0.1);
            Assert.IsNull(r.Current);
            Assert.AreEqual(P2, r.ExpectedSide, "conflict pair does not change turn order");
            Assert.Greater(r.StallUntil, now - 0.2);
        }

        [Test]
        public void ConflictStopsCurrentStepAndClearsBuffer()
        {
            Press(P1, W, finish: false);
            Assert.NotNull(r.Current);
            r.SubmitStep(P2, W, ++seq, now);   // will be buffered
            Advance(config.ConflictWindow + 0.001);
            Assert.AreEqual(1, r.BufferedCount);
            r.SubmitStep(P1, S, ++seq, now);
            r.SubmitStep(P2, W, ++seq, now + 0.01);
            Advance(0.1);
            Assert.IsNull(r.Current);
            Assert.AreEqual(0, r.BufferedCount);
        }

        [Test]
        public void SimultaneousSameStepsBecomeTwoSequentialSteps()
        {
            r.SubmitStep(P2, W, ++seq, now);
            r.SubmitStep(P1, W, ++seq, now);
            Advance(config.ConflictWindow + 0.001);
            Assert.NotNull(r.Current);
            Assert.AreEqual(1, r.BufferedCount, "P1 first by stable order, P2 buffered");
            Assert.AreEqual(P1, r.ExpectedSide);
        }

        [Test]
        public void BufferIsBoundedAndNoMarchingAfterSpam()
        {
            Press(P1, W, finish: false);
            for (int i = 0; i < 6; i++)
            {
                r.SubmitStep(i % 2 == 0 ? P2 : P1, W, ++seq, now);
                Advance(config.ConflictWindow + 0.001);
            }
            Assert.AreEqual(config.MaxPendingSteps, r.BufferedCount);
            int steps = 0;
            while (r.Current != null) { r.ConsumeStep(r.Current.Remaining, false); steps++; }
            Assert.AreEqual(2, steps, "current step + one buffered, then stop");
        }

        [Test]
        public void StaleSequenceIsIgnored()
        {
            r.SubmitStep(P1, W, 5, now);
            r.SubmitStep(P1, W, 5, now);
            r.SubmitStep(P1, W, 3, now);
            Advance(config.ConflictWindow + 0.001);
            FinishSteps();
            Assert.AreEqual(5, r.LastAcceptedSeq);
            Assert.AreEqual(P2, r.ExpectedSide);
        }

        [Test]
        public void BlockedStepResetsChain()
        {
            Press(P1, W);
            Advance(0.2);
            var step = Press(P2, W, finish: false);
            Assert.Greater(step.Multiplier, 1f);
            r.ConsumeStep(0.01f, blocked: true);
            Assert.IsNull(r.Current);
            Advance(0.1);
            Assert.AreEqual(1f, Press(P1, W).Multiplier, 1e-4f);
        }

        [Test]
        public void TurnsBySideAndConflict()
        {
            r.SetTurnHeld(P1, true, ++seq, now);
            Advance(0.5);
            Assert.AreEqual(-config.TurnSpeed, r.AngularVelocity, 1e-3f);

            Press(P2, W, finish: false);
            r.SetTurnHeld(P2, true, ++seq, now);
            Assert.IsTrue(r.TurnConflict);
            Assert.IsNull(r.Current, "turn conflict stops the step");
            Advance(0.1);
            Assert.AreEqual(0f, r.AngularVelocity);
            Assert.IsNull(Press(P1, W), "no steps during turn conflict");

            r.SetTurnHeld(P1, false, ++seq, now);
            Advance(0.5);
            Assert.AreEqual(config.TurnSpeed, r.AngularVelocity, 1e-3f);
            Assert.IsNull(r.Current, "walking does not resume by itself");
        }

        [Test]
        public void InactiveSessionRejectsEverything()
        {
            r.Active = false;
            Assert.IsNull(Press(P1, W));
            r.SetTurnHeld(P1, true, ++seq, now);
            Advance(0.5);
            Assert.AreEqual(0f, r.AngularVelocity);
        }

        // ---- Simple walk (Together): walk while both HOLD the same key ----

        void Hold(Side side, StepDirection held) => r.SetStepHeld(side, held, ++seq, now);

        // Advance in small frames, letting the motor eat each step like SharedBody does.
        float Walk(double seconds)
        {
            float moved = 0f;
            for (double t = 0; t < seconds; t += 0.02)
            {
                Advance(0.02);
                if (r.Current == null) continue;
                float d = System.Math.Min(r.Current.Speed * 0.02f, r.Current.Remaining);
                moved += r.Current.Direction == W ? d : -d;
                r.ConsumeStep(d, false);
            }
            return moved;
        }

        [Test]
        public void SimpleWalkNeedsBothHolding()
        {
            r.Mode = StepMode.Together;
            Hold(P1, W);
            Assert.AreEqual(0f, Walk(1.0), 1e-4f, "one player holding: body stands");
            Hold(P2, W);
            Assert.Greater(Walk(1.0), 1.5f, "both hold W: body keeps walking");
            Hold(P2, StepDirection.None);
            Advance(0.02);
            Assert.IsNull(r.Current, "release stops at once");
            Assert.AreEqual(0f, Walk(0.5), 1e-4f);
        }

        [Test]
        public void SimpleWalkBackwardAndSpeedsUp()
        {
            r.Mode = StepMode.Together;
            Hold(P1, S);
            Hold(P2, S);
            Assert.Less(Walk(0.4), 0f, "both hold S: walks backward");
            Walk(2.0);
            Assert.AreEqual(config.MaxSpeedMultiplier, r.Current.Multiplier, 1e-4f, "holding keeps the rhythm chain");
        }

        [Test]
        public void SimpleWalkOppositeKeysStall()
        {
            r.Mode = StepMode.Together;
            Hold(P1, W);
            Hold(P2, S);
            Assert.Greater(r.StallUntil, now);
            Assert.AreEqual(0f, Walk(1.0), 1e-4f);
        }

        [Test]
        public void SimpleWalkIgnoresPresses()
        {
            r.Mode = StepMode.Together;
            Assert.IsNull(Press(P1, W));
            Assert.IsNull(Press(P2, W));
            Assert.AreEqual(0, r.AcceptedCount);
        }

        [Test]
        public void SimpleWalkHoldBeforeSessionStartCounts()
        {
            r.Active = false;
            r.Mode = StepMode.Together;
            Hold(P1, W);
            Hold(P2, W);
            Assert.AreEqual(0f, Walk(0.5), 1e-4f, "no walking before the session");
            r.Active = true;
            Assert.Greater(Walk(0.5), 0.5f);
        }

        [Test]
        public void SimpleWalkAgainstWallDoesNotRetryEveryFrame()
        {
            r.Mode = StepMode.Together;
            Hold(P1, W);
            Hold(P2, W);
            Advance(0.02);
            r.ConsumeStep(0f, blocked: true);
            int accepted = r.AcceptedCount;
            for (int i = 0; i < 5; i++) Advance(0.02);
            Assert.AreEqual(accepted, r.AcceptedCount, "waits before trying again");
            Advance(config.BaseStepDuration);
            Assert.NotNull(r.Current, "tries again later (e.g. after turning away)");
        }

        [Test]
        public void HostCanSwitchModeDuringSession()
        {
            Assert.NotNull(Press(P1, W));
            Assert.AreEqual(P2, r.ExpectedSide);

            r.Mode = StepMode.Together;
            Assert.AreEqual(Side.None, r.ExpectedSide, "turn order is dropped");
            Hold(P1, W);
            Hold(P2, W);
            Assert.Greater(Walk(0.5), 0f);

            r.Mode = StepMode.Alternating;
            Walk(0.5);
            Assert.IsNull(r.Current, "holding does nothing in Alternating");
            Assert.NotNull(Press(P2, W), "Alternating again: anyone may start");
        }

        // ---- Ground: steps only with footing; losing it cancels the step but not the turn order ----

        [Test]
        public void NoStepWhileAirborne()
        {
            r.SetGrounded(false);
            Assert.IsNull(Press(P1, W));
            StringAssert.Contains("Not on the ground", r.LastReject);
            Assert.AreEqual(Side.None, r.ExpectedSide, "a refused step is not a spent turn");
        }

        [Test]
        public void LosingFootingCancelsStepKeepsTurnOrder()
        {
            Press(P1, W);
            Advance(0.2);
            var step = Press(P2, W, finish: false);
            Assert.Greater(step.Multiplier, 1f);
            r.SubmitStep(P1, W, ++seq, now);
            Advance(config.ConflictWindow + 0.001);
            Assert.AreEqual(1, r.BufferedCount);

            r.SetGrounded(false);
            Assert.IsNull(r.Current, "rest of the step dropped");
            Assert.AreEqual(0, r.BufferedCount, "queued step dropped");
            Assert.AreEqual(1f, r.ChainMultiplier, "speed reset");

            r.SetGrounded(true);
            Advance(0.1);
            Assert.IsNull(r.Current, "nothing replayed after landing");
            Assert.AreEqual(P1, r.ExpectedSide, "P2's started step stays spent; P1's queued step never started, so P1 goes again");
            var next = Press(P1, W);
            Assert.NotNull(next);
            Assert.AreEqual(1f, next.Multiplier);
        }

        [Test]
        public void HeldWalkStopsWhileAirborne()
        {
            r.Mode = StepMode.Together;
            Hold(P1, W); Hold(P2, W);
            Advance(0.01);
            Assert.NotNull(r.Current);
            r.SetGrounded(false);
            Advance(0.01);
            Assert.IsNull(r.Current);
            r.SetGrounded(true);
            Advance(0.01);
            Assert.NotNull(r.Current, "still held together: walking resumes with a fresh step");
        }
    }
}
