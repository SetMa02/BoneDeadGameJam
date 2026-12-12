using UnityEngine;

namespace Bonedead
{
    public enum ZombieState : byte { Idle, Chase, Windup, Attack, Recovery, Hurt, Death }
    public enum AttackHeight : byte { Upper, Middle, Lower }

    /// Zombie tuning and art. One asset shared by every zombie prefab instance.
    [CreateAssetMenu(menuName = "Bonedead/Zombie Config")]
    public class ZombieConfig : ScriptableObject
    {
        [Header("Health")]
        public float Health = 100f;

        [Header("Senses and movement")]
        public float DetectionRadius = 5f;
        [Tooltip("Farther than this the zombie gives up and goes Idle.")]
        public float LoseTargetRadius = 18f;
        public float MovementSpeed = 1.5f;
        [Tooltip("Starts a swing when the body is this close (horizontal distance, centre to centre).")]
        public float AttackRange = 1.8f;
        [Tooltip("Stops walking at this distance (keep it at or below AttackRange).")]
        public float StoppingDistance = 1.4f;
        [Tooltip("Look-ahead for walking around pillars and corners (m).")]
        public float AvoidanceProbe = 0.9f;
        [Tooltip("Gravity, step height and slope limit come from here (the players' movement config).")]
        public MovementConfig Physics;

        [Header("Silhouette")]
        [Tooltip("Until it notices the chimera (Idle) the zombie is drawn in this colour: a dark shape in the distance.")]
        public Color SilhouetteColor = new Color(0.02f, 0.02f, 0.03f, 1f);
        [Tooltip("Seconds from silhouette to fully visible once it aggroes (and back if it gives up).")]
        public float RevealTime = 0.6f;

        [Header("Attack")]
        public float AttackDamage = 15f;
        [Tooltip("The swing is visible this long before the hit.")]
        public float WindupDuration = 1.2f;
        [Tooltip("Strike pose held after the hit.")]
        public float AttackDuration = 0.25f;
        [Tooltip("Pause after a swing before anything else.")]
        public float RecoveryDuration = 2f;
        [Tooltip("Longest palm-to-head line that still hits (m). Walking out of it in time = a miss.")]
        public float AttackReach = 2.6f;
        [Tooltip("What stops a blow (walls, floors). The zombie and the chimera themselves are skipped.")]
        public LayerMask ObstacleLayers = UnityEngine.Physics.DefaultRaycastLayers;

        [Header("Hurt")]
        public float HurtDuration = 0.2f;
        [Tooltip("A hit during the windup cancels the swing.")]
        public bool HurtInterruptsWindup = true;
        [Tooltip("After an interrupt, further hits cannot interrupt for this long (no stun-lock).")]
        public float InterruptCooldown = 3f;

        [Header("Art (all frames the same canvas, feet on the same line)")]
        public Sprite[] IdleFrames = new Sprite[0];
        public float IdleFrameRate = 4f;
        public float WalkFrameRate = 6f;
        public Sprite AttackUpper, AttackMiddle, AttackLower, Hurt, Death;
        [Tooltip("Palm position in each attack picture, normalized, origin bottom-left (unflipped = palm on the screen's left).")]
        public Vector2 PalmUpper = new Vector2(0.162f, 0.927f);
        public Vector2 PalmMiddle = new Vector2(0.111f, 0.857f);
        public Vector2 PalmLower = new Vector2(0.125f, 0.785f);
        [Tooltip("Windup: the picture leans back this far (degrees) and sinks/shifts (m); the strike lunges forward.")]
        public float WindupLean = 8f;
        public Vector2 WindupShift = new Vector2(0.12f, -0.04f);
        public float StrikeLunge = 0.25f;
        [Tooltip("Picture size: 1 = as imported, 1.3 = 30% bigger (the body and hit box stay as they are).")]
        public float PictureScale = 1.3f;
        [Tooltip("Recoil when hit: the picture squashes this much (share of its size), springs back and settles. No red flash.")]
        public float HurtSquash = 0.2f;

        [Header("Death")]
        [Tooltip("Seconds from death until the network object is removed (after the fade).")]
        public float DeathDuration = 2f;
        public float FadeDelay = 0.25f;
        public float FadeDuration = 1.2f;
        public Color ParticleColor = new Color(0.05f, 0.03f, 0.06f, 0.85f);
        public Color ParticleGlowColor = new Color(0.55f, 0.2f, 0.9f, 0.9f);
        public Vector2 ParticleLifetime = new Vector2(0.8f, 1.6f);
        public Vector2 ParticleSize = new Vector2(0.04f, 0.12f);
        public float ParticleEmissionRate = 120f;
        [Tooltip("Upward drift speed range (m/s).")]
        public Vector2 ParticleVelocity = new Vector2(0.3f, 0.9f);
        [Tooltip("Random sideways spread (m/s).")]
        public float ParticleSpread = 0.35f;

        public Sprite AttackSprite(AttackHeight h) => h == AttackHeight.Upper ? AttackUpper : h == AttackHeight.Middle ? AttackMiddle : AttackLower;
        public Vector2 Palm(AttackHeight h) => h == AttackHeight.Upper ? PalmUpper : h == AttackHeight.Middle ? PalmMiddle : PalmLower;
    }
}
