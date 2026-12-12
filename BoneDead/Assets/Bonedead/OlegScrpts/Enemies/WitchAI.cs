using System;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// What every instance needs to draw a witch.
    public struct WitchNetState : INetworkSerializable, IEquatable<WitchNetState>
    {
        public WitchState State;
        public double StateStart; // server time
        public double HurtUntil;  // server time

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref StateStart);
            serializer.SerializeValue(ref HurtUntil);
        }

        public bool Equals(WitchNetState o) => State == o.State && StateStart == o.StateStart && HurtUntil == o.HurtUntil;
    }

    /// Server-run witch: never moves. WitchBrain decides when; this aims at the shared head and launches
    /// a hostile Fireball (purple) from her hands. Clients only draw (WitchView).
    [RequireComponent(typeof(CapsuleCollider))]
    public class WitchAI : Enemy
    {
        [SerializeField] WitchConfig config;
        [SerializeField] Fireball boltPrefab;

        public readonly NetworkVariable<WitchNetState> Net = new NetworkVariable<WitchNetState>();

        CapsuleCollider body;
        WitchBrain brain;

        public WitchConfig Config => config;
        public override bool Alive => Net.Value.State != WitchState.Death;
        public override Collider Body => body;
        double Now => NetworkManager.ServerTime.Time;

        void Awake() => body = GetComponent<CapsuleCollider>();

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!IsServer) return;
            brain = new WitchBrain(config);
            Publish();
        }

        public override bool TakeDamage(float damage, string source)
        {
            if (!IsServer || brain == null || !brain.Alive) return false;
            bool died = brain.TakeDamage(damage, Now);
            Debug.Log($"[Bonedead] Witch {NetworkObjectId} took {damage:0.#} from {source} -> HP {brain.Health:0.#}, {brain.State}");
            if (died) Die();
            Publish();
            return died;
        }

        public override bool ParriesSword(string source)
        {
            if (!IsServer || brain == null || !brain.Alive) return false;
            brain.SwordBlocked(Now);
            Debug.Log($"[Bonedead] Witch {NetworkObjectId} shielded from {source}: no damage, HP {brain.Health:0.#}");
            Publish();
            return true;
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            GetComponent<WitchView>().DetachParticles();
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || brain == null || !brain.Alive) return;
            var chimera = SharedBody.Instance;
            bool hasTarget = chimera != null && chimera.IsSpawned && chimera.SessionActive;
            Vector3 head = hasTarget ? chimera.Head.position : Vector3.zero;
            float distance = hasTarget ? (head - HitPoint).magnitude : float.PositiveInfinity;
            bool sight = hasTarget && distance <= config.LoseTargetRadius &&
                         ZombieAttack.Reach(HitPoint, head, distance + 0.01f, config.ObstacleLayers, body, chimera.Collider) == null;
            if (brain.Tick(Now, distance, sight)) Shoot(head);
            Publish();
        }

        void Shoot(Vector3 head)
        {
            Vector3 dir = (head - HitPoint).normalized;
            var bolt = Instantiate(boltPrefab, HitPoint + dir * (body.radius + 0.3f), Quaternion.identity);
            bolt.Launch(config.Bolt, dir, body, config.ObstacleLayers, $"witch {NetworkObjectId}", hostile: true);
            bolt.NetworkObject.Spawn(true);
            Debug.Log($"[Bonedead] Witch {NetworkObjectId} shoots from {(head - HitPoint).magnitude:0.0} m");
            FeelNetwork.Send(FeelCue.FireballCast, HitPoint);
        }

        void Die()
        {
            body.enabled = false; // no more blocking sight or being hit
            Debug.Log($"[Bonedead] Witch {NetworkObjectId} died");
            FeelNetwork.Send(FeelCue.ZombieDeath, HitPoint);
            Invoke(nameof(Despawn), config.DeathDuration);
        }

        void Despawn()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        void Publish()
        {
            var state = new WitchNetState { State = brain.State, StateStart = brain.StateStart, HurtUntil = brain.HurtUntil };
            if (Net.Value.Equals(state)) return;
            if (state.State != Net.Value.State)
                Debug.Log($"[Bonedead] Witch {NetworkObjectId}: {Net.Value.State} -> {state.State} at {Fmt(transform.position)}");
            Net.Value = state;
        }
    }
}
