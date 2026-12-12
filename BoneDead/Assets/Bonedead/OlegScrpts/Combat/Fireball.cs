using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Fireball projectile. The server flies it (sphere sweep each frame), bursts it on the first wall,
    /// floor or zombie in the way (or at ProjectileRange) and damages every live zombie in BlastRadius
    /// with a clear line to the blast. Clients follow the NetworkTransform and play the burst locally
    /// when Exploded turns true; the object is removed a moment later, its particles finish on their own.
    public class Fireball : NetworkBehaviour
    {
        [SerializeField] SpriteRenderer orb;
        [SerializeField] ParticleSystem trail;
        [SerializeField] ParticleSystem burst;
        [Tooltip("Seconds the burst is shown before the network object goes away.")]
        [SerializeField] float burstLinger = 0.6f;

        public readonly NetworkVariable<bool> Exploded = new NetworkVariable<bool>();

        static readonly RaycastHit[] hits = new RaycastHit[16];
        SpellConfig spell;
        Vector3 direction;
        float travelled;
        Collider caster;
        int mask;
        string source;

        /// Server, before Spawn.
        public void Launch(SpellConfig config, Vector3 dir, Collider casterBody, int obstacleMask, string who)
        {
            spell = config;
            direction = dir.normalized;
            caster = casterBody;
            mask = obstacleMask;
            source = who;
        }

        public override void OnNetworkSpawn()
        {
            Exploded.OnValueChanged += OnExploded;
            if (Exploded.Value) OnExploded(false, true); // joined after the burst
        }

        public override void OnNetworkDespawn()
        {
            Exploded.OnValueChanged -= OnExploded;
            Detach(trail);
            Detach(burst);
        }

        void Update()
        {
            if (IsServer && IsSpawned && !Exploded.Value && spell != null) Fly(Time.deltaTime);
        }

        void LateUpdate()
        {
            var body = SharedBody.Instance;
            if (body != null && orb.enabled) orb.transform.rotation = Quaternion.LookRotation(orb.transform.position - body.Head.position);
        }

        void Fly(float dt)
        {
            float step = spell.ProjectileSpeed * dt;
            if (Sweep(transform.position, direction, step, spell.ProjectileRadius, mask, caster, out float hitDistance))
            {
                transform.position += direction * hitDistance; // stops just short of what it hit
                Explode();
                return;
            }
            transform.position += direction * step;
            travelled += step;
            if (travelled >= spell.ProjectileRange) Explode();
        }

        void Explode()
        {
            Exploded.Value = true;
            Vector3 center = transform.position;
            int hitCount = 0;
            foreach (var zombie in ZombieAI.All)
            {
                if (!zombie.Alive || (zombie.HitPoint - center).magnitude > spell.BlastRadius) continue;
                if (ZombieAttack.Reach(center, zombie.HitPoint, spell.BlastRadius, mask, null, zombie.Body) != null) continue; // behind a wall
                zombie.TakeDamage(spell.BlastDamage, source);
                hitCount++;
            }
            Debug.Log($"[Bonedead] Fireball burst at {center.ToString("F2")} after {travelled:0.0} m, hit {hitCount} zombie(s)");
            Invoke(nameof(Remove), burstLinger);
        }

        void Remove()
        {
            if (IsSpawned) NetworkObject.Despawn(true);
        }

        void OnExploded(bool before, bool now)
        {
            if (!now) return;
            orb.enabled = false;
            if (trail != null) trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (burst != null) burst.Play();
        }

        static void Detach(ParticleSystem ps)
        {
            if (ps == null || ps.particleCount == 0) return;
            ps.transform.SetParent(null, true);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var main = ps.main;
            main.stopAction = ParticleSystemStopAction.Destroy;
        }

        /// True if a ball of `radius` moving `distance` along `dir` hits something other than `ignore`;
        /// `hitDistance` is how far it gets before touching it.
        public static bool Sweep(Vector3 from, Vector3 dir, float distance, float radius, int mask, Collider ignore, out float hitDistance)
        {
            hitDistance = distance;
            bool hit = false;
            int n = Physics.SphereCastNonAlloc(from, radius, dir, hits, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider == ignore || hits[i].distance >= hitDistance) continue;
                hitDistance = hits[i].distance;
                hit = true;
            }
            return hit;
        }
    }
}
