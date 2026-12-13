using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// A fog wall across one way into a boss arena (Dark Souls style). Put one in every doorway: its box
    /// (Size, local X = width, Y = height, Z = thickness) should close the opening; the side the boss stands
    /// on is the arena. While the boss fights it is solid fog - the chimera cannot walk out (swords,
    /// fireballs and sight pass through). It opens when the boss dies, or when the chimera dies.
    /// The boss counts the chimera as "in the arena" only on its side of every one of its walls, so the
    /// fight does not start from a corridor behind the fog. Every instance (host and client) runs it alike.
    [ExecuteAlways]
    [RequireComponent(typeof(BoxCollider))]
    public class BossFogWall : MonoBehaviour
    {
        [Tooltip("Width, height and thickness of the wall (m), local axes X, Y, Z.")]
        public Vector3 Size = new Vector3(4f, 3.5f, 0.6f);
        [Tooltip("Which boss this wall belongs to: its spawn point (or the arena centre). Empty: the nearest boss.")]
        public Transform Arena;
        [Tooltip("Fog looks: colours, particles per second per square metre, particle size range (m), drift speed (m/s).")]
        public Color FogColor = new Color(0.85f, 0.85f, 0.92f, 0.35f);
        public Color FogGlowColor = new Color(1f, 1f, 1f, 0.55f);
        public float Density = 9f;
        public Vector2 ParticleSize = new Vector2(0.7f, 1.6f);
        public float Drift = 0.35f;

        public static readonly List<BossFogWall> All = new List<BossFogWall>();

        [SerializeField] ParticleSystem fog;
        BoxCollider box;
        BossAI boss;
        bool closed, solid;

        public bool Closed => closed;

        void OnEnable()
        {
            box = GetComponent<BoxCollider>();
            if (!All.Contains(this)) All.Add(this);
            Apply();
            if (Application.isPlaying) SetClosed(false, true);
        }

        void OnDisable() => All.Remove(this);
        void OnValidate() { box = GetComponent<BoxCollider>(); Apply(); }

        // Size drives the collider and the fog's emitting box, so resizing it in the scene resizes everything.
        void Apply()
        {
            if (box == null) return;
            box.size = Size;
            box.center = new Vector3(0f, Size.y * 0.5f, 0f);
            if (fog == null) return;
            var shape = fog.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = box.center;
            shape.scale = new Vector3(Size.x, Size.y, Mathf.Max(0.05f, Size.z));
            var main = fog.main;
            main.startSize = new ParticleSystem.MinMaxCurve(ParticleSize.x, ParticleSize.y);
            main.startColor = new ParticleSystem.MinMaxGradient(FogColor, FogGlowColor);
            main.maxParticles = 2000;
            var emission = fog.emission;
            emission.rateOverTime = Density * Size.x * Size.y;
            var drift = fog.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.Local;
            drift.x = new ParticleSystem.MinMaxCurve(-Drift, Drift);
            drift.y = new ParticleSystem.MinMaxCurve(-Drift * 0.3f, Drift);
            drift.z = new ParticleSystem.MinMaxCurve(-Drift * 0.2f, Drift * 0.2f);
        }

        /// The boss this wall belongs to: the one nearest to Arena (or to the wall), among those spawned.
        public BossAI Boss
        {
            get
            {
                if (boss != null && boss.IsSpawned) return boss;
                boss = null;
                Vector3 from = Arena != null ? Arena.position : transform.position;
                float best = float.MaxValue;
                foreach (var b in BossAI.Bosses)
                {
                    if (b == null || !b.IsSpawned) continue;
                    float d = (b.transform.position - from).sqrMagnitude;
                    if (d < best) { best = d; boss = b; }
                }
                return boss;
            }
        }

        /// Is `point` on the same side of this wall's plane as `boss`?
        public bool OnBossSide(Vector3 point, Vector3 boss) => SameSide(transform.position, transform.forward, point, boss);

        public static bool SameSide(Vector3 wall, Vector3 normal, Vector3 a, Vector3 b) =>
            Vector3.Dot(a - wall, normal) * Vector3.Dot(b - wall, normal) >= 0f;

        /// Inside the arena as far as the walls go: on the boss's side of every wall of this boss.
        public static bool InsideWalls(BossAI boss, Vector3 point)
        {
            foreach (var w in All)
                if (w.Boss == boss && !w.OnBossSide(point, boss.transform.position)) return false;
            return true;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            var b = Boss;
            var s = b != null ? b.Net.Value.State : BossState.Idle;
            bool fighting = s == BossState.Fight || s == BossState.Cross || s == BossState.Circles;
            if (fighting != closed) SetClosed(fighting, false);
            // Solid only once the chimera is clear of the fog, so it is never shut inside the collider.
            if (closed && !solid && !ChimeraInside()) { solid = box.enabled = true; Debug.Log($"[Bonedead] Fog wall {name} solid"); }
        }

        void SetClosed(bool value, bool quiet)
        {
            closed = value;
            solid = box.enabled = false;
            if (fog != null)
            {
                if (value) fog.Play();
                else fog.Stop(true, quiet ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
            }
            if (!quiet) Debug.Log($"[Bonedead] Fog wall {name} {(value ? "closed" : "opened")}");
        }

        bool ChimeraInside()
        {
            var body = SharedBody.Instance;
            if (body == null) return false;
            var bounds = box.bounds;
            bounds.Expand(1.2f); // the body's capsule radius, with room to spare
            return bounds.Contains(body.transform.position) || bounds.Contains(body.Head.position);
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.8f, 0.8f, 1f, 0.25f);
            Gizmos.DrawCube(new Vector3(0f, Size.y * 0.5f, 0f), Size);
            Gizmos.color = new Color(0.8f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireCube(new Vector3(0f, Size.y * 0.5f, 0f), Size);
        }
    }
}
