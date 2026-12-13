using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Fireball projectile. The server flies it (sphere sweep each frame), bursts it on the first wall,
    /// floor or zombie in the way (or at ProjectileRange) and damages every live zombie in BlastRadius
    /// with a clear line to the blast. Clients follow the NetworkTransform and play the burst locally
    /// when Exploded turns true; the object is removed a moment later, its particles finish on their own.
    /// A hostile ball (a witch's) homes on the chimera's head and hurts it instead: in BlastRadius of its body.
    /// The physical shield does not stop it, only the magic shield (Arcane Barrier) soaks it; enemies are not hurt.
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
        Enemy target;
        Vector3 launchDirection;
        bool hostile;

        /// Server, before Spawn.
        public void Launch(SpellConfig config, Vector3 dir, Collider casterBody, int obstacleMask, string who, bool hostile = false)
        {
            this.hostile = hostile;
            spell = config;
            direction = launchDirection = dir.normalized;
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
            Home(dt);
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
            if (hostile)
            {
                HurtChimera(center);
                Invoke(nameof(Remove), burstLinger);
                return;
            }
            foreach (var enemy in new System.Collections.Generic.List<Enemy>(Enemy.All)) // a kill may despawn one
            {
                if (!enemy.Alive) continue;
                Vector3 aim = enemy.AimPoint(center); // the boss: nearest point of its body, not its high centre
                if ((aim - center).magnitude > spell.BlastRadius) continue;
                if (ZombieAttack.Reach(center, aim, spell.BlastRadius, mask, null, enemy.Body) != null) continue; // behind a wall
                enemy.TakeDamage(spell.BlastDamage, source);
                hitCount++;
            }
            Debug.Log($"[Bonedead] Fireball burst at {center.ToString("F2")} after {travelled:0.0} m (turned {Vector3.Angle(launchDirection, direction):0}°), hit {hitCount} enemy(ies)");
            FeelNetwork.Send(FeelCue.FireballBurst, center, Side.None, hitCount);
            Invoke(nameof(Remove), burstLinger);
        }

        void HurtChimera(Vector3 center)
        {
            var body = SharedBody.Instance;
            string result = "missed";
            if (body != null && body.IsSpawned && (body.Collider.ClosestPoint(center) - center).magnitude <= spell.BlastRadius)
            {
                ChimeraHealth.Instance.ApplyDamage(spell.BlastDamage, source, center); // magic shield first, then HP; burns the screen
                result = "hit the chimera";
            }
            Debug.Log($"[Bonedead] {source} fireball burst at {center.ToString("F2")} after {travelled:0.0} m (turned {Vector3.Angle(launchDirection, direction):0}°): {result}");
            FeelNetwork.Send(FeelCue.FireballBurst, center, Side.None, 0f);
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

        // Locks on the nearest live enemy in sight ahead and turns toward it; a dead or hidden target is dropped.
        void Home(float dt)
        {
            if (spell.HomingTurnRate <= 0f) return;
            Vector3 at = transform.position;
            if (hostile)
            {
                var body = SharedBody.Instance;
                if (body != null && body.IsSpawned) direction = Steer(direction, body.Head.position - at, spell.HomingTurnRate, dt);
                return;
            }
            if (target != null && (!target.Alive || !InSight(target, at))) target = null;
            if (target == null)
            {
                float best = float.MaxValue;
                foreach (var enemy in Enemy.All)
                {
                    if (!enemy.Alive || !InSight(enemy, at)) continue;
                    float score = HomingScore(at, direction, enemy.HitPoint, spell.HomingRange, spell.HomingConeAngle);
                    if (score < best) { best = score; target = enemy; }
                }
                if (target != null) Debug.Log($"[Bonedead] {source} homing on {target.name} {target.NetworkObjectId}");
            }
            if (target != null) direction = Steer(direction, target.HitPoint - at, spell.HomingTurnRate, dt);
        }

        bool InSight(Enemy enemy, Vector3 at) =>
            ZombieAttack.Reach(at, enemy.HitPoint, spell.HomingRange, mask, caster, enemy.Body) == null;

        /// Distance to a target the ball may chase (lower is better); +inf if out of range or outside the cone.
        public static float HomingScore(Vector3 from, Vector3 flight, Vector3 target, float range, float cone)
        {
            Vector3 to = target - from;
            float distance = to.magnitude;
            return distance > range || Vector3.Angle(flight, to) > cone ? float.PositiveInfinity : distance;
        }

        /// Flight direction turned toward `toTarget` by at most turnRate * dt degrees.
        public static Vector3 Steer(Vector3 flight, Vector3 toTarget, float turnRate, float dt) =>
            Vector3.RotateTowards(flight, toTarget.normalized, turnRate * Mathf.Deg2Rad * dt, 0f).normalized;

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
