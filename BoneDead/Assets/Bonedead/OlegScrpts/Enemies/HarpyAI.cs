using System;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// What every instance needs to draw a harpy. Changes a few times per attack, never per frame.
    public struct HarpyNetState : INetworkSerializable, IEquatable<HarpyNetState>
    {
        public HarpyState State;
        public double StateStart; // server time
        public double HurtUntil;  // server time

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref StateStart);
            serializer.SerializeValue(ref HurtUntil);
        }

        public bool Equals(HarpyNetState o) => State == o.State && StateStart == o.StateStart && HurtUntil == o.HurtUntil;
    }

    /// Server-run harpy: HarpyBrain decides, this flies (CharacterController without gravity, so walls stop it).
    /// Circles at PreferredDistance toward the front of the chimera's view, screeches, dives at the head
    /// it saw when the dive began; the blow is checked once at the end of the dive. A shield block stuns it
    /// where it is (in front of the chimera) for StunDuration.
    /// Clients only draw (HarpyView).
    [RequireComponent(typeof(CharacterController))]
    public class HarpyAI : Enemy
    {
        [SerializeField] HarpyConfig config;

        public readonly NetworkVariable<HarpyNetState> Net = new NetworkVariable<HarpyNetState>();

        CharacterController controller;
        HarpyBrain brain;
        Vector3 home;        // spawn point on the floor
        Vector3 diveTarget;  // root position that puts the hit point on the head seen at the dive start
        bool arrived;
        double nextCry;

        public HarpyConfig Config => config;
        public override bool Alive => Net.Value.State != HarpyState.Death;
        public override Collider Body => controller;
        double Now => NetworkManager.ServerTime.Time;
        Vector3 Center => hitPoint.position - transform.position; // root -> hit point

        void Awake() => controller = GetComponent<CharacterController>();

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            controller.enabled = IsServer; // clients follow NetworkTransform
            if (!IsServer) return;
            brain = new HarpyBrain(config);
            // Harpies pass through each other: a dive must not stop on a sister hanging in the way.
            foreach (var other in All)
                if (other is HarpyAI harpy && harpy != this) Physics.IgnoreCollision(controller, harpy.controller);
            home = transform.position;
            transform.position = home + Vector3.up * config.HoverHeight; // starts on its perch in the air
            nextCry = Now + UnityEngine.Random.Range(0f, config.IdleCryInterval.y);
            Publish();
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            GetComponent<HarpyView>().DetachParticles();
        }

        public override bool TakeDamage(float damage, string source)
        {
            if (!IsServer || brain == null || !brain.Alive) return false;
            bool attacking = brain.Attacking;
            bool died = brain.TakeDamage(damage, Now, out float taken);
            Debug.Log($"[Bonedead] Harpy {NetworkObjectId} took {taken:0.#}{(attacking ? " (attacking: x" + config.DamageTakenWhileAttacking + ")" : "")} from {source} -> HP {brain.Health:0.#}, {brain.State}");
            if (died) Die();
            Publish();
            return died;
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || brain == null) return;
            if (!brain.Alive) return; // hangs where it died and dissolves (HarpyView)
            var body = SharedBody.Instance;
            bool hasTarget = body != null && body.IsSpawned && body.SessionActive;
            Vector3 head = hasTarget ? body.Head.position : Vector3.zero;
            Vector3 me = HitPoint;
            float distance = hasTarget ? (head - me).magnitude : float.PositiveInfinity;
            bool sight = hasTarget && distance <= config.LoseTargetRadius &&
                         ZombieAttack.Reach(me, head, distance + 0.01f, config.ObstacleLayers, controller, body.Collider) == null;
            bool clearShot = sight && InView(body.Head.forward, head, me, config.ViewAngle) && FreePath(me, head, body.Collider);

            var command = brain.Tick(Now, distance, sight, clearShot, arrived);
            arrived = false;
            if (command == HarpyBrain.Command.StartDive)
            {
                diveTarget = head - Center;
                Debug.Log($"[Bonedead] Harpy {NetworkObjectId} dives from {distance:0.0} m");
                FeelNetwork.Send(FeelCue.HarpyDive, me);
            }
            Fly(hasTarget ? body : null, head);
            if (command == HarpyBrain.Command.ResolveHit) ResolveHit(body);
            Cry();
            Publish();
        }

        /// Is `point` inside the half-angle `cone` of a view looking along `forward` from `eye` (horizontal plane)?
        public static bool InView(Vector3 forward, Vector3 eye, Vector3 point, float cone) =>
            Vector3.Angle(Flat(forward), Flat(point - eye)) <= cone;

        /// Where it wants to be while circling: PreferredDistance from the head, its bearing turned toward
        /// the view's forward by at most `maxTurn` degrees (so it comes round into sight), at hover height.
        public static Vector3 OrbitPoint(Vector3 head, Vector3 viewForward, Vector3 current, float distance, float height, float maxTurn)
        {
            Vector3 bearing = Flat(current - head);
            Vector3 front = Flat(viewForward);
            if (bearing.sqrMagnitude < 1e-4f) bearing = front;
            bearing = Vector3.RotateTowards(bearing.normalized, front.normalized, maxTurn * Mathf.Deg2Rad, 0f);
            Vector3 point = head + bearing * distance;
            point.y = height;
            return point;
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];
        // Test aid: "-logPos" logs its distance to the head twice a second.
        static readonly bool logPositions = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logPos") >= 0;
        float nextPositionLog;

        // First thing a ball of the harpy's width meets going from `from` toward `to` (itself and the chimera skipped).
        float Clearance(Vector3 from, Vector3 to, Collider chimera)
        {
            Vector3 dir = to - from;
            float length = dir.magnitude, free = length;
            if (length < 1e-3f) return 0f;
            int n = Physics.SphereCastNonAlloc(from, controller.radius * 0.8f, dir / length, hits, length, config.ObstacleLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].collider != controller && hits[i].collider != chimera && hits[i].distance > 0f) free = Mathf.Min(free, hits[i].distance);
            return free;
        }

        // A dive needs room for its body all the way to the head, not just a clear line (pillars, door frames).
        bool FreePath(Vector3 from, Vector3 head, Collider chimera) => Clearance(from, head, chimera) >= (head - from).magnitude - 0.05f;

        void Fly(SharedBody body, Vector3 head)
        {
            float dt = Time.deltaTime;
            float bob = Mathf.Sin((float)Now * config.BobRate * Mathf.PI * 2f) * config.BobHeight;
            float height = home.y + config.HoverHeight + bob;
            Vector3 goal;
            float speed = config.FlySpeed;
            switch (brain.State)
            {
                case HarpyState.Idle:
                    goal = new Vector3(home.x, height, home.z);
                    break;
                case HarpyState.Windup:
                case HarpyState.Hurt:
                case HarpyState.Stunned:
                    return; // hangs in the air: the moment to shoot it (stunned: right in front, in sword reach)
                case HarpyState.Dive:
                    goal = diveTarget;
                    speed = config.DiveSpeed;
                    break;
                default: // Hover, Recovery
                    if (body == null) return;
                    // Each harpy aims at its own spot in the view (centre, left or right of it), so a flock spreads out.
                    float slot = ((int)(NetworkObjectId % 3) - 1) * config.ViewAngle * 0.55f;
                    var front = Quaternion.Euler(0f, slot, 0f) * body.Head.forward;
                    var point = OrbitPoint(head, front, HitPoint, config.PreferredDistance, height + Center.y, config.OrbitSpeed * dt);
                    // A wall closer than PreferredDistance: circle in front of it instead of sliding along it.
                    var level = new Vector3(head.x, point.y, head.z);
                    Vector3 bearing = (point - level).normalized;
                    float free = Clearance(level, point, body.Collider);
                    // Cornered (dead end): it slips round to the side with the most room, so it cannot be walked up to.
                    if (free < config.PreferredDistance * 0.7f)
                        for (int turn = 30; turn <= 180; turn += 30)
                            foreach (int sign in new[] { 1, -1 })
                            {
                                Vector3 dir = Quaternion.Euler(0f, sign * turn, 0f) * bearing;
                                float room = Clearance(level, level + dir * config.PreferredDistance, body.Collider);
                                if (room > free + 0.5f) { free = room; bearing = dir; }
                            }
                    point = level + bearing * Mathf.Max(1.5f, Mathf.Min(config.PreferredDistance, free - 0.2f));
                    goal = point - Center;
                    if (brain.State == HarpyState.Recovery) goal.y += 0.5f; // pulls up after a dive
                    break;
            }
            if (logPositions && body != null && Time.time >= nextPositionLog)
            {
                nextPositionLog = Time.time + 0.5f;
                Debug.Log($"[Bonedead] Harpy {NetworkObjectId} {brain.State} {(HitPoint - head).magnitude:0.0} m from the head");
            }
            Vector3 to = goal - transform.position;
            float step = speed * dt;
            var flags = controller.Move(to.magnitude <= step ? to : to.normalized * step);
            if (brain.State == HarpyState.Dive && (to.magnitude <= step || flags != CollisionFlags.None)) arrived = true;
        }

        // The blow: once, at the end of the dive, from its body to the shared head.
        void ResolveHit(SharedBody body)
        {
            if (body == null) return;
            string miss = ZombieAttack.Reach(HitPoint, body.Head.position, config.AttackReach, config.ObstacleLayers, controller, body.Collider);
            if (miss != null)
            {
                Debug.Log($"[Bonedead] Harpy {NetworkObjectId} dive missed: {miss}");
                return;
            }
            if (InventoryNetwork.Instance.TryBlock(HitPoint, out Side blockedBy))
            {
                brain.Stun(Now);
                Debug.Log($"[Bonedead] Harpy {NetworkObjectId} dive blocked by the {blockedBy} shield: stunned {config.StunDuration:0.#} s at {(HitPoint - body.Head.position).magnitude:0.0} m");
                return;
            }
            ChimeraHealth.Instance.ApplyDamage(config.AttackDamage, $"harpy {NetworkObjectId} (dive)");
        }

        void Cry()
        {
            if (Now < nextCry) return;
            nextCry = Now + UnityEngine.Random.Range(config.IdleCryInterval.x, config.IdleCryInterval.y);
            if (brain.State == HarpyState.Idle || brain.State == HarpyState.Hover || brain.State == HarpyState.Recovery)
                FeelNetwork.Send(FeelCue.HarpyIdle, HitPoint);
        }

        void Die()
        {
            controller.enabled = false; // no more blocking or being hit
            Debug.Log($"[Bonedead] Harpy {NetworkObjectId} died");
            FeelNetwork.Send(FeelCue.ZombieDeath, HitPoint);
            Invoke(nameof(Despawn), config.DeathDuration);
        }

        void Despawn()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        void Publish()
        {
            var state = new HarpyNetState { State = brain.State, StateStart = brain.StateStart, HurtUntil = brain.HurtUntil };
            if (Net.Value.Equals(state)) return;
            if (state.State != Net.Value.State)
                Debug.Log($"[Bonedead] Harpy {NetworkObjectId}: {Net.Value.State} -> {state.State} at {Fmt(transform.position)}");
            Net.Value = state;
        }
    }
}
