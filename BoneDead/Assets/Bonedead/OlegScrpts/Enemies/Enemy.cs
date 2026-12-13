using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// What swords, fireballs and spawn points need from any enemy (zombie, harpy). The server decides all of it.
    public abstract class Enemy : NetworkBehaviour
    {
        public static readonly List<Enemy> All = new List<Enemy>();

        [Tooltip("Where swords and fireballs aim at (chest height).")]
        [SerializeField] protected Transform hitPoint;

        public Vector3 HitPoint => hitPoint.position;
        /// Where a sword swung from `from` is measured to (reach, cone, line): the hit point; big enemies override it.
        public virtual Vector3 AimPoint(Vector3 from) => HitPoint;
        public abstract bool Alive { get; }
        /// The collider that blocks sight lines to this enemy and that fireballs hit.
        public abstract Collider Body { get; }
        /// Server: a hit. Returns true if it killed the enemy.
        public abstract bool TakeDamage(float damage, string source);
        /// Server: a sword is about to land. True if it bounces off (no damage) - the witch shields herself.
        public virtual bool ParriesSword(string source) => false;

        public override void OnNetworkSpawn() => All.Add(this);
        public override void OnNetworkDespawn() => All.Remove(this);

        protected static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        protected static string Fmt(Vector3 v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2})", v.x, v.y, v.z);
    }
}
