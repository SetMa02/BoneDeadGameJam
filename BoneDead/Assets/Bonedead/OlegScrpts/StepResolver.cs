using System.Collections.Generic;

namespace Bonedead
{
    public enum Side : byte { None = 0, Left = 1, Right = 2 }

    public enum StepDirection : byte { Forward = 1, Backward = 2 }

    /// A step accepted by the resolver; the motor consumes its distance.
    public sealed class Step
    {
        public StepDirection Direction;
        public float Multiplier;
        public float Remaining;
        public float Speed;
    }

    /// Server-side rules for the shared body: step turn order, conflict window, cadence,
    /// bounded step buffer and turn holds. Plain C# with explicit time so it can be unit tested.
    /// All times are one server timeline (seconds), taken when the server receives a command.
    public sealed class StepResolver
    {
        struct Command
        {
            public Side Side;
            public StepDirection Direction;
            public double Time;
            public int Seq;
        }

        readonly MovementConfig config;
        readonly List<Command> arbitration = new List<Command>();
        readonly Queue<Step> buffered = new Queue<Step>();
        readonly int[] lastSeq = { int.MinValue, int.MinValue, int.MinValue };

        double lastAcceptTime = double.NegativeInfinity;
        StepDirection lastDirection;
        float lastMultiplier = 1f;
        bool leftTurnHeld, rightTurnHeld;
        bool active;

        StepMode mode;

        public StepResolver(MovementConfig config)
        {
            this.config = config;
            mode = config.Mode;
        }

        /// Walking rules; the host may switch them at any time. Switching drops presses still waiting
        /// for a decision and the rhythm chain; a step already in progress finishes.
        public StepMode Mode
        {
            get => mode;
            set
            {
                if (mode == value) return;
                mode = value;
                arbitration.Clear();
                ResetChain();
                ExpectedSide = Side.None;
            }
        }

        /// Who may take the next step; None means either player.
        public Side ExpectedSide { get; private set; }
        public Step Current { get; private set; }
        public int BufferedCount => buffered.Count;
        public float AngularVelocity { get; private set; }
        public double StallUntil { get; private set; } = double.NegativeInfinity;
        public int LastAcceptedSeq { get; private set; }
        public string LastReject { get; private set; } = "";
        public int AcceptedCount { get; private set; }
        public int RejectCount { get; private set; }
        public bool TurnConflict => leftTurnHeld && rightTurnHeld;

        /// Deadline for the partner's next step to keep the chain (server time); -inf when no chain.
        public double ChainDeadline => lastAcceptTime + config.CadenceWindow;
        public float ChainMultiplier => lastMultiplier;

        public bool Active
        {
            get => active;
            set
            {
                if (active == value) return;
                active = value;
                ResetAll();
            }
        }

        public bool SubmitStep(Side side, StepDirection direction, int seq, double now)
        {
            if (!AcceptSeq(side, seq)) return false;
            if (!active) return Reject(side, "Session not active");
            if (TurnConflict) return Reject(side, "Turn conflict");
            var command = new Command { Side = side, Direction = direction, Time = now, Seq = seq };
            if (mode == StepMode.Together) return SubmitTogether(command);

            for (int i = 0; i < arbitration.Count; i++)
            {
                var other = arbitration[i];
                if (other.Side != side && other.Direction != direction && now - other.Time <= config.ConflictWindow)
                {
                    Stall(now, "Stall: opposite steps");
                    return false;
                }
            }

            arbitration.Add(command);
            return true;
        }

        // Together mode: a press waits for the partner's press; same key -> one step, opposite -> Stall.
        bool SubmitTogether(Command command)
        {
            for (int i = 0; i < arbitration.Count; i++)
            {
                var other = arbitration[i];
                if (other.Side == command.Side || command.Time - other.Time > config.TogetherWindow) continue;
                if (other.Direction != command.Direction)
                {
                    Stall(command.Time, "Stall: opposite steps");
                    return false;
                }
                arbitration.RemoveAt(i);
                if (Current != null && buffered.Count >= config.MaxPendingSteps) return Reject(command.Side, "Step buffer full");
                Accept(command);
                return true;
            }
            arbitration.RemoveAll(c => c.Side == command.Side); // a newer press replaces the same player's older one
            arbitration.Add(command);
            return true;
        }

        // Together mode: a press nobody joined in time is dropped.
        void ExpireLonePresses(double now)
        {
            for (int i = arbitration.Count - 1; i >= 0; i--)
            {
                if (now - arbitration[i].Time <= config.TogetherWindow) continue;
                Reject(arbitration[i].Side, "Partner did not press");
                arbitration.RemoveAt(i);
            }
        }

        public void SetTurnHeld(Side side, bool held, int seq, double now)
        {
            if (!AcceptSeq(side, seq)) return;
            if (!active) held = false;
            bool wasConflict = TurnConflict;
            if (side == Side.Left) leftTurnHeld = held;
            else if (side == Side.Right) rightTurnHeld = held;

            if (TurnConflict && !wasConflict)
            {
                Stall(now, "Turn conflict");
                AngularVelocity = 0f;
            }
        }

        /// Resolves commands whose conflict window has closed and updates turning.
        public void Tick(double now, float deltaTime)
        {
            if (mode == StepMode.Together) ExpireLonePresses(now);
            else ResolveRipeCommands(now);
            UpdateTurn(deltaTime);
        }

        /// Motor reports how far the current step moved this frame and whether a wall stopped it.
        public void ConsumeStep(float distance, bool blocked)
        {
            if (Current == null) return;
            Current.Remaining -= distance;
            if (blocked)
            {
                // Blocked step is spent: no stored distance, chain resets, buffered step starts at base speed.
                ResetChain();
                foreach (var step in buffered) SetMultiplier(step, 1f);
                Current = null;
            }
            else if (Current.Remaining > 1e-4f) return;

            Current = buffered.Count > 0 ? buffered.Dequeue() : null;
        }

        void ResolveRipeCommands(double now)
        {
            if (arbitration.Count == 0) return;
            // Same receive time: stable P1 (Left) before P2 (Right).
            arbitration.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Side.CompareTo(b.Side));
            while (arbitration.Count > 0 && now - arbitration[0].Time >= config.ConflictWindow)
            {
                var command = arbitration[0];
                arbitration.RemoveAt(0);
                Resolve(command);
            }
        }

        void Resolve(Command command)
        {
            if (!active) { Reject(command.Side, "Session not active"); return; }
            if (TurnConflict) { Reject(command.Side, "Turn conflict"); return; }
            if (ExpectedSide != Side.None && command.Side != ExpectedSide) { Reject(command.Side, "Not your step"); return; }
            if (Current != null && buffered.Count >= config.MaxPendingSteps) { Reject(command.Side, "Step buffer full"); return; }
            Accept(command);
        }

        void Accept(Command command)
        {
            bool chained = command.Time - lastAcceptTime <= config.CadenceWindow && command.Direction == lastDirection;
            float multiplier = chained
                ? System.Math.Min(lastMultiplier + config.SpeedIncreasePerChainedStep, config.MaxSpeedMultiplier)
                : 1f;

            lastAcceptTime = command.Time;
            lastDirection = command.Direction;
            lastMultiplier = multiplier;
            ExpectedSide = mode == StepMode.Together ? Side.None
                : command.Side == Side.Left ? Side.Right : Side.Left;
            LastAcceptedSeq = command.Seq;
            AcceptedCount++;

            var step = new Step { Direction = command.Direction, Remaining = config.StepDistance };
            SetMultiplier(step, multiplier);
            if (Current == null) Current = step;
            else buffered.Enqueue(step);
        }

        void UpdateTurn(float deltaTime)
        {
            if (TurnConflict || !active)
            {
                AngularVelocity = 0f;
                return;
            }

            // Each half turns toward its own side: P1 (Left half) turns left, P2 (Right half) turns right.
            float target = leftTurnHeld ? -config.TurnSpeed : rightTurnHeld ? config.TurnSpeed : 0f;
            float maxChange = config.TurnAccelerationTime > 0f
                ? config.TurnSpeed / config.TurnAccelerationTime * deltaTime
                : float.MaxValue;
            float diff = target - AngularVelocity;
            AngularVelocity += System.Math.Max(-maxChange, System.Math.Min(maxChange, diff));
        }

        void Stall(double now, string reason)
        {
            // Conflict pair and future steps are dropped; turn order is untouched; current step stops in place.
            arbitration.Clear();
            buffered.Clear();
            Current = null;
            ResetChain();
            StallUntil = now + config.StallDisplayTime;
            LastReject = reason;
            RejectCount++;
        }

        void ResetChain()
        {
            lastAcceptTime = double.NegativeInfinity;
            lastMultiplier = 1f;
        }

        void ResetAll()
        {
            arbitration.Clear();
            buffered.Clear();
            Current = null;
            ResetChain();
            ExpectedSide = Side.None;
            leftTurnHeld = rightTurnHeld = false;
            AngularVelocity = 0f;
            StallUntil = double.NegativeInfinity;
        }

        void SetMultiplier(Step step, float multiplier)
        {
            step.Multiplier = multiplier;
            step.Speed = config.StepDistance / (config.BaseStepDuration / multiplier);
        }

        bool AcceptSeq(Side side, int seq)
        {
            if (side == Side.None) return Reject(side, "Unknown sender");
            if (seq <= lastSeq[(int)side]) return Reject(side, "Stale sequence");
            lastSeq[(int)side] = seq;
            return true;
        }

        bool Reject(Side side, string reason)
        {
            LastReject = $"{side}: {reason}";
            RejectCount++;
            return false;
        }
    }
}
