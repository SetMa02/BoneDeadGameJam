using UnityEngine;

namespace Bonedead
{
    public enum WitchState : byte { Idle, Aim, Cooldown, Hurt, Death }

    /// Witch tuning and art: stands where she was placed and, while she sees the chimera, aims (a purple
    /// glow players can read) and shoots a slow purple fireball that homes on the head. The physical shield
    /// does not stop it; only the magic shield (Arcane Barrier) soaks it.
    [CreateAssetMenu(menuName = "Bonedead/Witch Config")]
    public class WitchConfig : ScriptableObject
    {
        [Header("Health")]
        public float Health = 70f;

        [Header("Senses")]
        [Tooltip("Notices the chimera this close (m), only with a clear line of sight.")]
        public float DetectionRadius = 14f;
        [Tooltip("Farther than this she stops shooting and waits.")]
        public float LoseTargetRadius = 20f;
        [Tooltip("What blocks her sight and her fireballs (walls, floors).")]
        public LayerMask ObstacleLayers = Physics.DefaultRaycastLayers;

        [Header("Shooting")]
        [Tooltip("The purple fireball: speed, range, size, blast radius and damage (Blast Damage).")]
        public SpellConfig Bolt;
        [Tooltip("Wait after first noticing the chimera before the first shot.")]
        public float FirstShotDelay = 1f;
        [Tooltip("Seconds of aiming (glowing) before the fireball leaves: the warning.")]
        public float AimDuration = 0.9f;
        [Tooltip("Seconds between a shot and the next aim.")]
        public float ShotCooldown = 2.5f;
        [Tooltip("A hit while aiming stops the shot; she is stunned this long.")]
        public float HurtDuration = 0.35f;

        [Header("Look")]
        public Sprite Picture;
        public Color HurtTint = new Color(1f, 0.55f, 0.55f);
        [Tooltip("Flicker while aiming.")]
        public Color AimTint = new Color(0.85f, 0.5f, 1f);
        [Tooltip("Until she notices the chimera she is drawn in this colour, like the zombies.")]
        public Color SilhouetteColor = new Color(0.02f, 0.02f, 0.03f, 1f);
        public float RevealTime = 0.6f;
        [Tooltip("Slow sway of the picture (deg) and its rate.")]
        public float SwayAngle = 2f;
        public float SwayRate = 0.5f;

        [Header("Death")]
        public float DeathDuration = 2f;
        public float FadeDelay = 0.25f;
        public float FadeDuration = 1.2f;
    }
}
