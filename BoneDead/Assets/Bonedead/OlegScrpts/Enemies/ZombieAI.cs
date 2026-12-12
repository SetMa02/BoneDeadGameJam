using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// What every instance needs to draw a zombie. Changes a few times per swing, never per frame.
    public struct ZombieNetState : INetworkSerializable, IEquatable<ZombieNetState>
    {
        public ZombieState State;
        public AttackHeight Height;
        public bool Flipped;
        public double StateStart; // server time
        public double HurtUntil;  // server time

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref Height);
            serializer.SerializeValue(ref Flipped);
            serializer.SerializeValue(ref StateStart);
            serializer.SerializeValue(ref HurtUntil);
        }

        public bool Equals(ZombieNetState o) => State == o.State && Height == o.Height && Flipped == o.Flipped &&
                                                 StateStart == o.StateStart && HurtUntil == o.HurtUntil;
    }

    /// Server-run zombie: ZombieBrain decides, BodyMotor walks (gravity, stairs, walls - the same motor as
    /// the chimera), the blow is checked once from the visible palm. Clients only draw (ZombieView).
    [RequireComponent(typeof(CharacterController))]
    public class ZombieAI : NetworkBehaviour
    {
        public static readonly List<ZombieAI> All = new List<ZombieAI>();

        [SerializeField] ZombieConfig config;
        [Tooltip("Where swords aim at (chest height).")]
        [SerializeField] Transform hitPoint;

        public readonly NetworkVariable<ZombieNetState> Net = new NetworkVariable<ZombieNetState>();

        CharacterController controller;
        BodyMotor motor;
        ZombieBrain brain;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        public ZombieConfig Config => config;
        public bool Alive => Net.Value.State != ZombieState.Death;
        public Vector3 HitPoint => hitPoint.position;
        public Collider Body => controller;
        double Now => NetworkManager.ServerTime.Time;

        void Awake() => controller = GetComponent<CharacterController>();

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            controller.enabled = IsServer; // clients follow NetworkTransform
            if (!IsServer) return;
            brain = new ZombieBrain(config, (int)NetworkObjectId * 7919 + Environment.TickCount);
            motor = new BodyMotor(controller, config.Physics);
            Publish();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            GetComponent<ZombieView>().DetachParticles();
        }

        /// Server: a sword hit. Returns true if it killed the zombie.
        public bool TakeDamage(float damage, string source)
        {
            if (!IsServer || !brain.Alive) return false;
            bool died = brain.TakeDamage(damage, Now);
            Debug.Log($"[Bonedead] Zombie {NetworkObjectId} took {damage:0.#} from {source} -> HP {brain.Health:0.#}, {brain.State}");
            if (died) Die();
            Publish();
            return died;
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || brain == null || !brain.Alive) return;
            var body = SharedBody.Instance;
            bool hasTarget = body != null && body.IsSpawned && body.SessionActive;
            float distance = hasTarget ? Flat(body.transform.position - transform.position).magnitude : float.PositiveInfinity;

            var command = brain.Tick(Now, distance);
            Walk(hasTarget && brain.WantsToMove && distance > config.StoppingDistance ? body.transform.position : (Vector3?)null);
            if (command == ZombieBrain.Command.ResolveHit) ResolveHit(body);
#if UNITY_EDITOR
            if (brain.State == ZombieState.Windup && hasTarget)
            {
                Vector3 palm = ZombiePose.Palm(config, transform.position, body.Head.position, brain.Height, brain.Flipped, brain.State, (float)(Now - brain.StateStart));
                Debug.DrawLine(palm, body.Head.position, Color.red);
            }
#endif
            Publish();
        }

        // Gravity always; walking only while chasing. Pillars and corners: try a few headings around the direct one.
        void Walk(Vector3? target)
        {
            Vector3 move = Vector3.zero;
            if (target.HasValue)
            {
                Vector3 direct = Flat(target.Value - transform.position).normalized;
                move = FreeHeading(direct) * (config.MovementSpeed * Time.deltaTime);
            }
            motor.Move(move, Time.deltaTime);
        }

        static readonly float[] Headings = { 0f, 35f, -35f, 70f, -70f };

        Vector3 FreeHeading(Vector3 direct)
        {
            Vector3 center = transform.TransformPoint(controller.center);
            float radius = controller.radius * 0.9f;
            foreach (float angle in Headings)
            {
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * direct;
                if (!Blocked(center, radius, dir)) return dir;
            }
            return direct; // boxed in: push straight and let the controller slide
        }

        bool Blocked(Vector3 center, float radius, Vector3 dir)
        {
            int n = Physics.SphereCastNonAlloc(center, radius, dir, hits, config.AvoidanceProbe, config.ObstacleLayers, QueryTriggerInteraction.Ignore);
            var bodyCollider = SharedBody.Instance != null ? SharedBody.Instance.Collider : null;
            for (int i = 0; i < n; i++)
                if (hits[i].collider != controller && hits[i].collider != bodyCollider && hits[i].distance > 0f) return true;
            return false;
        }

        // The blow: once, at the end of the windup, from the palm the players see to the shared head.
        void ResolveHit(SharedBody body)
        {
            if (body == null) return;
            Vector3 head = body.Head.position;
            Vector3 palm = ZombiePose.Palm(config, transform.position, head, brain.Height, brain.Flipped, ZombieState.Attack, 0f);
            string swing = $"{brain.Height}/{(brain.Flipped ? "Right" : "Left")}";
            string miss = ZombieAttack.Reach(palm, head, config.AttackReach, config.ObstacleLayers, controller, body.Collider);
            if (miss != null)
            {
                Debug.Log($"[Bonedead] Zombie {NetworkObjectId} swing {swing} missed: {miss}");
                return;
            }
            if (InventoryNetwork.Instance.TryBlock(palm, out Side blockedBy))
            {
                Debug.Log($"[Bonedead] Zombie {NetworkObjectId} swing {swing} blocked by the {blockedBy} shield");
                return;
            }
            ChimeraHealth.Instance.ApplyDamage(config.AttackDamage, $"zombie {NetworkObjectId} ({swing})");
        }

        void Die()
        {
            controller.enabled = false; // no more blocking, pushing or being hit
            Debug.Log($"[Bonedead] Zombie {NetworkObjectId} died");
            FeelNetwork.Send(FeelCue.ZombieDeath, HitPoint);
            Invoke(nameof(Despawn), config.DeathDuration);
        }

        void Despawn()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        void Publish()
        {
            var state = new ZombieNetState
            {
                State = brain.State, Height = brain.Height, Flipped = brain.Flipped,
                StateStart = brain.StateStart, HurtUntil = brain.HurtUntil,
            };
            if (Net.Value.Equals(state)) return;
            if (state.State != Net.Value.State)
                Debug.Log($"[Bonedead] Zombie {NetworkObjectId}: {Net.Value.State} -> {state.State} at {Fmt(transform.position)}" +
                          (state.State == ZombieState.Windup ? $", swing {state.Height}/{(state.Flipped ? "Right" : "Left")}" : ""));
            if (state.State == ZombieState.Windup && Net.Value.State != ZombieState.Windup) FeelNetwork.Send(FeelCue.ZombieWindup, HitPoint);
            Net.Value = state;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        static string Fmt(Vector3 v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2})", v.x, v.y, v.z);
    }

    /// Server checks for a zombie blow (pure physics queries, unit tested).
    public static class ZombieAttack
    {
        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// Null if a blow from `palm` reaches `head`, else why not (too far, something in the way).
        public static string Reach(Vector3 palm, Vector3 head, float maxReach, int mask, Collider attacker, Collider target)
        {
            Vector3 to = head - palm;
            float distance = to.magnitude;
            if (distance > maxReach) return $"out of reach ({distance:0.00} m)";
            int n = Physics.RaycastNonAlloc(palm, to / distance, hits, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].collider != attacker && hits[i].collider != target) return $"blocked by {hits[i].collider.name}";
            return null;
        }
    }
}
