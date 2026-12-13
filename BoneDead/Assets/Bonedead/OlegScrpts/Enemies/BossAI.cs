using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// What every instance needs to draw the boss and its floor marks.
    public struct BossNetState : INetworkSerializable, IEquatable<BossNetState>
    {
        public BossState State;
        public double StateStart; // server time
        public double HurtUntil;  // server time
        public byte Phase;
        public float CrossAngle;
        public float Health;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref StateStart);
            serializer.SerializeValue(ref HurtUntil);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref CrossAngle);
            serializer.SerializeValue(ref Health);
        }

        public bool Equals(BossNetState o) => State == o.State && StateStart == o.StateStart && HurtUntil == o.HurtUntil &&
                                              Phase == o.Phase && CrossAngle == o.CrossAngle && Health == o.Health;
    }

    /// Server-run final boss: never moves. BossBrain decides; this checks whether the chimera stood in the
    /// cross / a circle when it struck and deals the (magic) damage. Swords and fireballs both hurt it.
    /// Clients only draw (BossView, BossHealthBar).
    [RequireComponent(typeof(CapsuleCollider))]
    public class BossAI : Enemy
    {
        [SerializeField] BossConfig config;

        public readonly NetworkVariable<BossNetState> Net = new NetworkVariable<BossNetState>();
        public readonly NetworkList<BossCircle> Circles = new NetworkList<BossCircle>();
        public static readonly List<BossAI> Bosses = new List<BossAI>();

        CapsuleCollider body;
        BossBrain brain;
        readonly List<BossBrain.Hit> hits = new List<BossBrain.Hit>();

        public BossConfig Config => config;
        public override bool Alive => Net.Value.State != BossState.Death;
        public override Collider Body => body;
        // Its centre is deep inside a big body, out of a sword's reach: swords reach for the nearest point of the body.
        public override Vector3 AimPoint(Vector3 from) => body != null && body.enabled ? body.ClosestPoint(from) : HitPoint;
        double Now => NetworkManager.ServerTime.Time;

                /// Within ArenaRadius and on the boss's side of all its fog walls (BossFogWall).
        public bool InArena(Vector3 feet) =>
            new Vector2(feet.x - transform.position.x, feet.z - transform.position.z).magnitude <= config.ArenaRadius
            && BossFogWall.InsideWalls(this, feet);

        void Awake() => body = GetComponent<CapsuleCollider>();

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Bosses.Add(this);
            if (!IsServer) return;
            brain = new BossBrain(config, transform.eulerAngles.y);
            Publish();
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            Bosses.Remove(this);
            GetComponent<BossView>().DetachParticles();
        }

        public override bool TakeDamage(float damage, string source)
        {
            if (!IsServer || brain == null || !brain.Alive) return false;
            int phase = brain.Phase;
            bool died = brain.TakeDamage(damage, Now);
            Debug.Log($"[Bonedead] Boss took {damage:0.#} from {source} -> HP {brain.Health:0.#}/{config.Health:0}, phase {brain.Phase}");
            if (brain.Phase != phase) { Debug.Log("[Bonedead] Boss phase 2"); FeelNetwork.Send(FeelCue.FireballBurst, HitPoint); }
            if (died) Die();
            Publish();
            return died;
        }

        // shortcut: test aid "-bossHits damage,seconds" hurts it on a timer (no input in automated runs); remove after the jam.
        static readonly Vector2 testHits = TestHitsArg();
        double nextTestHit = double.MaxValue;

        static Vector2 TestHitsArg()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-bossHits");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var parts = i >= 0 && i + 1 < args.Length ? args[i + 1].Split(',') : new string[0];
            return parts.Length == 2 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, inv, out float d)
                                     && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, inv, out float t) ? new Vector2(d, t) : Vector2.zero;
        }

        // Phase 1: swords glance off (clang and sparks, no damage), only fireballs hurt.
        public override bool ParriesSword(string source)
        {
            if (!IsServer || brain == null || !brain.Alive || brain.SwordHurts) return false;
            Debug.Log($"[Bonedead] Boss shrugs off {source} in phase {brain.Phase}: only fireballs hurt it now");
            return true;
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || brain == null || !brain.Alive) return;
            if (testHits.y > 0f)
            {
                if (nextTestHit == double.MaxValue) nextTestHit = Now + testHits.y;
                if (Now >= nextTestHit) { nextTestHit += testHits.y; if (TakeDamage(testHits.x, "test")) return; }
            }
            var chimera = SharedBody.Instance;
            bool hasTarget = chimera != null && chimera.IsSpawned && chimera.SessionActive && !(ChimeraHealth.Instance != null && ChimeraHealth.Instance.Dead);
            Vector3 feet = hasTarget ? chimera.transform.position : Vector3.zero;
            var state = brain.State;
            hits.Clear();
            brain.Tick(Now, hasTarget && InArena(feet), FloorUnder(feet), hits);
            if (brain.State != state && (brain.State == BossState.Cross || brain.State == BossState.Circles))
                FeelNetwork.Send(FeelCue.FireballCast, HitPoint);
            foreach (var hit in hits) Strike(hit, chimera, hasTarget, feet);
            Publish();
        }

        void Strike(BossBrain.Hit hit, SharedBody chimera, bool hasTarget, Vector3 feet)
        {
            bool cross = hit.Kind == BossBrain.HitKind.Cross;
            bool inside = hasTarget && (cross
                ? BossBrain.InCross(feet, transform.position, brain.CrossAngle, config.CrossWidth, config.CrossLength)
                : BossBrain.InCircle(feet, hit.At, config.CircleRadius));
            FeelNetwork.Send(FeelCue.FireballBurst, cross ? transform.position : hit.At);
            Debug.Log($"[Bonedead] Boss {(cross ? $"cross at {brain.CrossAngle:0} deg" : $"circle at {Fmt(hit.At)}")} strikes: chimera {(inside ? "inside" : "outside")}");
            if (inside && ChimeraHealth.Instance != null)
                ChimeraHealth.Instance.ApplyDamage(cross ? config.CrossDamage : config.CircleDamage, cross ? "boss cross" : "boss circle", chimera.Head.position);
        }

        // Circles lie on the floor under the chimera (its feet may be mid-step or mid-fall).
        Vector3 FloorUnder(Vector3 feet) =>
            Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, out var hit, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point : feet;

        void Die()
        {
            body.enabled = false;
            Debug.Log("[Bonedead] Boss died");
            FeelNetwork.Send(FeelCue.ZombieDeath, HitPoint);
            Invoke(nameof(Despawn), config.DeathDuration);
            // On the session, not on the boss: the boss despawns first.
            if (SessionController.Instance != null) SessionController.Instance.Invoke(nameof(SessionController.Victory), config.DeathDuration + 1f);
        }

        void Despawn()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        void Publish()
        {
            var state = new BossNetState
            {
                State = brain.State, StateStart = brain.StateStart, HurtUntil = brain.HurtUntil,
                Phase = (byte)brain.Phase, CrossAngle = brain.CrossAngle, Health = brain.Health,
            };
            if (!Net.Value.Equals(state))
            {
                if (state.State != Net.Value.State) Debug.Log($"[Bonedead] Boss: {Net.Value.State} -> {state.State}");
                Net.Value = state;
            }
            // The circle list changes a few times per attack: rewrite it only then.
            bool same = Circles.Count == brain.Circles.Count;
            for (int i = 0; same && i < Circles.Count; i++) same = Circles[i].Equals(brain.Circles[i]);
            if (same) return;
            Circles.Clear();
            foreach (var c in brain.Circles) Circles.Add(c);
        }
    }
}
