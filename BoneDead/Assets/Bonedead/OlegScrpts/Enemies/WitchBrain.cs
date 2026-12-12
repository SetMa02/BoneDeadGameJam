namespace Bonedead
{
    /// Witch decisions and timing, pure C# (unit-tested). WitchAI feeds it what the server sees and fires the shots.
    public sealed class WitchBrain
    {
        readonly WitchConfig config;

        public WitchState State { get; private set; }
        public double StateStart { get; private set; }
        public double HurtUntil { get; private set; }
        public float Health { get; private set; }
        public bool Alive => State != WitchState.Death;
        double nextAim;

        public WitchBrain(WitchConfig config)
        {
            this.config = config;
            Health = config.Health;
        }

        /// `distance`: to the chimera's head, +infinity when there is none. `sight`: nothing in between.
        /// Returns true on the tick the fireball must leave.
        public bool Tick(double now, float distance, bool sight)
        {
            double age = now - StateStart;
            switch (State)
            {
                case WitchState.Idle:
                    if (distance <= config.DetectionRadius && sight)
                    {
                        Enter(WitchState.Cooldown, now);
                        nextAim = now + config.FirstShotDelay;
                    }
                    break;
                case WitchState.Cooldown:
                    if (distance > config.LoseTargetRadius) Enter(WitchState.Idle, now);
                    else if (now >= nextAim && sight) Enter(WitchState.Aim, now);
                    break;
                case WitchState.Aim:
                    if (!sight || distance > config.LoseTargetRadius) Enter(WitchState.Cooldown, now); // lost the shot: aims again later
                    else if (age >= config.AimDuration)
                    {
                        Enter(WitchState.Cooldown, now);
                        nextAim = now + config.ShotCooldown;
                        return true;
                    }
                    break;
                case WitchState.Hurt:
                    if (age >= config.HurtDuration) Enter(WitchState.Cooldown, now);
                    break;
                case WitchState.Shield:
                    if (age >= config.ShieldDuration) Enter(WitchState.Cooldown, now);
                    break;
            }
            return false;
        }

        /// Returns true if this killed her. A hit while aiming stops the shot; a hit before she noticed wakes her.
        public bool TakeDamage(float damage, double now)
        {
            if (!Alive) return false;
            Health -= damage;
            HurtUntil = now + config.HurtDuration;
            if (Health <= 0f)
            {
                Health = 0f;
                Enter(WitchState.Death, now);
                return true;
            }
            if (State == WitchState.Aim || State == WitchState.Idle || State == WitchState.Shield)
            {
                Enter(WitchState.Hurt, now);
                nextAim = System.Math.Max(nextAim, now + config.HurtDuration + config.ShotCooldown * 0.5f);
            }
            return false;
        }

        /// A sword blow: no damage, she raises her shield (again) for ShieldDuration. Stops a shot being aimed.
        public void SwordBlocked(double now)
        {
            if (!Alive) return;
            Enter(WitchState.Shield, now);
            nextAim = System.Math.Max(nextAim, now + config.ShieldDuration + config.ShotCooldown * 0.5f);
        }

        void Enter(WitchState state, double now)
        {
            State = state;
            StateStart = now;
        }
    }
}
