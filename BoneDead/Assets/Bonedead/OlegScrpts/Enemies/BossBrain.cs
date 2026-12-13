using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// A spot of the circle attack: where it was dropped and when.
    public struct BossCircle : System.IEquatable<BossCircle>, Unity.Netcode.INetworkSerializeByMemcpy
    {
        public Vector3 At;
        public double Start;
        public bool Equals(BossCircle o) => At == o.At && Start == o.Start;
    }

    /// Boss decisions and timing, pure C# (unit-tested). BossAI feeds it the chimera and deals the damage it reports.
    public sealed class BossBrain
    {
        public enum HitKind { Cross, Circle }
        public struct Hit { public HitKind Kind; public Vector3 At; }

        readonly BossConfig config;
        public BossState State { get; private set; }
        public double StateStart { get; private set; }
        public float Health { get; private set; }
        public int Phase { get; private set; } = 1;
        public double HurtUntil { get; private set; }
        /// Yaw of the current cross (deg, world).
        public float CrossAngle { get; private set; }
        /// Circles on the floor: waiting to burst, then burning until CircleWarnTime + CircleBurnTime.
        public readonly List<BossCircle> Circles = new List<BossCircle>();
        public bool Alive => State != BossState.Death;
        /// Does a sword hurt it now? (Fireballs always do.)
        public bool SwordHurts => Phase >= config.SwordFromPhase;

        bool nextIsCross = true;
        double nextAttackAt;
        int dropped;
        double nextDropAt;
        readonly HashSet<double> burst = new HashSet<double>();

        public BossBrain(BossConfig config, float startYaw = 0f)
        {
            this.config = config;
            Health = config.Health;
            CrossAngle = startYaw - config.CrossTurn; // the first cross lines up with the boss
        }

        /// `inArena`: the chimera is within ArenaRadius. `target`: where it stands (feet). Damage to check goes to `hits`.
        public void Tick(double now, bool inArena, Vector3 target, List<Hit> hits)
        {
            if (!Alive) return;
            UpdateCircles(now, hits);
            double age = now - StateStart;
            switch (State)
            {
                case BossState.Idle:
                    if (inArena) { Enter(BossState.Fight, now); nextAttackAt = now + config.FirstAttackDelay; }
                    break;
                case BossState.Fight:
                    if (!inArena) Enter(BossState.Idle, now);
                    else if (now >= nextAttackAt)
                    {
                        if (nextIsCross) { CrossAngle += config.CrossTurn; Enter(BossState.Cross, now); }
                        else { dropped = 0; nextDropAt = now; Enter(BossState.Circles, now); }
                        nextIsCross = !nextIsCross;
                    }
                    break;
                case BossState.Cross:
                    if (age >= config.CrossWarnTime)
                    {
                        hits.Add(new Hit { Kind = HitKind.Cross });
                        Enter(BossState.Fight, now);
                        nextAttackAt = now + config.AttackPause;
                    }
                    break;
            }
            if (State != BossState.Circles) return; // also on the tick it started: the first circle drops at once
            if (dropped < config.CircleCount && now >= nextDropAt)
            {
                Circles.Add(new BossCircle { At = target, Start = now });
                dropped++;
                nextDropAt += config.CircleInterval;
            }
            if (dropped >= config.CircleCount)
            {
                Enter(BossState.Fight, now);
                nextAttackAt = now + config.CircleWarnTime + config.AttackPause; // the last circle bursts first
            }
        }

        void UpdateCircles(double now, List<Hit> hits)
        {
            for (int i = Circles.Count - 1; i >= 0; i--)
            {
                var c = Circles[i];
                if (now >= c.Start + config.CircleWarnTime && burst.Add(c.Start))
                    hits.Add(new Hit { Kind = HitKind.Circle, At = c.At });
                if (now >= c.Start + config.CircleWarnTime + config.CircleBurnTime) { Circles.RemoveAt(i); burst.Remove(c.Start); }
            }
        }

        /// Returns true if this killed it. Below Phase2At of its health it turns to phase 2 (once).
        public bool TakeDamage(float damage, double now)
        {
            if (!Alive) return false;
            Health = Mathf.Max(0f, Health - damage);
            HurtUntil = now + config.HurtDuration;
            if (Phase == 1 && Health <= config.Health * config.Phase2At) Phase = 2;
            if (Health > 0f) return false;
            Circles.Clear();
            Enter(BossState.Death, now);
            return true;
        }

        /// Is a point (feet) inside a cross centred at `centre`, turned `yaw` degrees?
        public static bool InCross(Vector3 point, Vector3 centre, float yaw, float width, float length)
        {
            Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * (point - centre);
            float x = Mathf.Abs(local.x), z = Mathf.Abs(local.z), half = width * 0.5f;
            return (x <= half && z <= length) || (z <= half && x <= length);
        }

        public static bool InCircle(Vector3 point, Vector3 centre, float radius) =>
            new Vector2(point.x - centre.x, point.z - centre.z).sqrMagnitude <= radius * radius;

        void Enter(BossState state, double now)
        {
            State = state;
            StateStart = now;
        }
    }
}
