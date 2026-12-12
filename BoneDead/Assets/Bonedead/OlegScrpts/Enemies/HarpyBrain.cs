using System;

namespace Bonedead
{
    /// Harpy decisions and timing, pure C# (unit-tested). HarpyAI feeds it what the server sees and does the flying.
    public sealed class HarpyBrain
    {
        public enum Command { None, StartDive, ResolveHit }

        readonly HarpyConfig config;

        public HarpyState State { get; private set; }
        public double StateStart { get; private set; }
        public double HurtUntil { get; private set; }
        public double NextAttack { get; private set; }
        public float Health { get; private set; }
        public bool Alive => State != HarpyState.Death;
        /// Screeching or diving: takes DamageTakenWhileAttacking times the damage.
        public bool Attacking => State == HarpyState.Windup || State == HarpyState.Dive;

        public HarpyBrain(HarpyConfig config)
        {
            this.config = config;
            Health = config.Health;
        }

        /// `distance`: to the chimera's head, +infinity when there is none. `sight`: nothing in between.
        /// `clearShot`: inside the chimera's view cone with a free flight path to the head.
        /// `arrived`: the dive reached its point (or hit something).
        public Command Tick(double now, float distance, bool sight, bool clearShot, bool arrived)
        {
            double age = now - StateStart;
            switch (State)
            {
                case HarpyState.Idle:
                    if (distance <= config.DetectionRadius && sight)
                    {
                        Enter(HarpyState.Hover, now);
                        NextAttack = now + config.FirstAttackDelay;
                    }
                    break;
                case HarpyState.Hover:
                    if (distance > config.LoseTargetRadius) Enter(HarpyState.Idle, now);
                    else if (now >= NextAttack && sight && clearShot && distance <= config.DiveRange) Enter(HarpyState.Windup, now);
                    break;
                case HarpyState.Windup:
                    if (age >= config.WindupDuration)
                    {
                        Enter(HarpyState.Dive, now);
                        return Command.StartDive;
                    }
                    break;
                case HarpyState.Dive:
                    if (arrived || age >= config.DiveMaxTime)
                    {
                        Enter(HarpyState.Recovery, now);
                        NextAttack = now + config.RecoveryDuration + config.AttackCooldown;
                        return Command.ResolveHit;
                    }
                    break;
                case HarpyState.Recovery:
                    if (age >= config.RecoveryDuration) Enter(HarpyState.Hover, now);
                    break;
                case HarpyState.Hurt:
                    if (age >= config.HurtDuration) Enter(HarpyState.Hover, now);
                    break;
                case HarpyState.Stunned:
                    if (age >= config.StunDuration)
                    {
                        Enter(HarpyState.Recovery, now);
                        NextAttack = now + config.RecoveryDuration + config.AttackCooldown;
                    }
                    break;
            }
            return Command.None;
        }

        /// The dive was blocked by the shield: it hangs stunned for StunDuration.
        public void Stun(double now)
        {
            if (Alive) Enter(HarpyState.Stunned, now);
        }

        /// Returns true if this killed it. A hit knocks it out of the screech or the dive (no blow lands);
        /// a stunned harpy takes more and stays stunned.
        public bool TakeDamage(float damage, double now, out float taken)
        {
            taken = 0f;
            if (!Alive) return false;
            taken = Attacking ? damage * config.DamageTakenWhileAttacking
                  : State == HarpyState.Stunned ? damage * config.DamageTakenWhileStunned : damage;
            Health -= taken;
            HurtUntil = now + config.HurtDuration;
            if (Health <= 0f)
            {
                Health = 0f;
                Enter(HarpyState.Death, now);
                return true;
            }
            if (Attacking || State == HarpyState.Idle)
            {
                Enter(HarpyState.Hurt, now);
                NextAttack = Math.Max(NextAttack, now + config.HurtDuration + config.AttackCooldown);
            }
            return false;
        }

        void Enter(HarpyState state, double now)
        {
            State = state;
            StateStart = now;
        }
    }
}
