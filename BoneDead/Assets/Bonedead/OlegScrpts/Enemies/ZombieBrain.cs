using UnityEngine;

namespace Bonedead
{
    /// The zombie's decisions as a plain state machine with explicit time (server only, unit tested).
    /// Idle -> Chase -> Windup (direction picked once) -> Attack (hit resolved once) -> Recovery -> ...
    /// Hurt may cut a windup short; Death beats everything and is final.
    public sealed class ZombieBrain
    {
        public enum Command { None, ResolveHit }

        readonly ZombieConfig config;
        readonly System.Random random;
        double interruptReadyAt = double.NegativeInfinity;

        public ZombieState State { get; private set; } = ZombieState.Idle;
        public double StateStart { get; private set; }
        public double HurtUntil { get; private set; } = double.NegativeInfinity;
        public AttackHeight Height { get; private set; }
        /// Flipped = the picture is mirrored, so the swing comes from the screen's right.
        public bool Flipped { get; private set; }
        public float Health { get; private set; }
        public bool Alive => State != ZombieState.Death;
        public bool WantsToMove => State == ZombieState.Chase;

        public ZombieBrain(ZombieConfig config, int seed)
        {
            this.config = config;
            random = new System.Random(seed);
            Health = config.Health;
        }

        /// `distance`: horizontal distance to the target, or +infinity when there is none.
        public Command Tick(double now, float distance)
        {
            double age = now - StateStart;
            switch (State)
            {
                case ZombieState.Idle:
                    if (distance <= config.DetectionRadius) Enter(ZombieState.Chase, now);
                    break;
                case ZombieState.Chase:
                    if (distance > config.LoseTargetRadius) Enter(ZombieState.Idle, now);
                    else if (distance <= config.AttackRange) BeginWindup(now);
                    break;
                case ZombieState.Windup:
                    if (age >= config.WindupDuration)
                    {
                        Enter(ZombieState.Attack, now);
                        return Command.ResolveHit;
                    }
                    break;
                case ZombieState.Attack:
                    if (age >= config.AttackDuration) Enter(ZombieState.Recovery, now);
                    break;
                case ZombieState.Recovery:
                    if (age >= config.RecoveryDuration) Decide(now, distance);
                    break;
                case ZombieState.Hurt:
                    if (age >= config.HurtDuration) Decide(now, distance);
                    break;
            }
            return Command.None;
        }

        /// Returns true if this hit killed it. Dead zombies take no more damage.
        public bool TakeDamage(float damage, double now)
        {
            if (!Alive || damage <= 0f) return false;
            Health = Mathf.Max(0f, Health - damage);
            if (Health <= 0f)
            {
                Enter(ZombieState.Death, now); // cancels any prepared swing
                return true;
            }
            HurtUntil = now + config.HurtDuration;
            if (State == ZombieState.Windup && config.HurtInterruptsWindup && now >= interruptReadyAt)
            {
                interruptReadyAt = now + config.InterruptCooldown;
                Enter(ZombieState.Hurt, now);
            }
            else if (State == ZombieState.Idle) Enter(ZombieState.Chase, now); // hit from afar: come and get them
            return false;
        }

        void Decide(double now, float distance)
        {
            if (distance <= config.AttackRange) BeginWindup(now);
            else if (distance <= config.LoseTargetRadius) Enter(ZombieState.Chase, now);
            else Enter(ZombieState.Idle, now);
        }

        void BeginWindup(double now)
        {
            Height = (AttackHeight)random.Next(3);
            Flipped = random.Next(2) == 1;
            Enter(ZombieState.Windup, now);
        }

        void Enter(ZombieState state, double now)
        {
            State = state;
            StateStart = now;
        }
    }
}
