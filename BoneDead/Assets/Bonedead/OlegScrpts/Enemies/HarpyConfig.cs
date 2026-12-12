using UnityEngine;

namespace Bonedead
{
    public enum HarpyState : byte { Idle, Hover, Windup, Dive, Recovery, Hurt, Death, Stunned }

    /// Harpy tuning and art: a flyer for big rooms. Keeps its distance in the air, flies round into the
    /// chimera's view, screeches (windup) and dives at the head. Faster than the chimera: it cannot be walked up to.
    /// A dive blocked by the shield stuns it in front of the chimera - the time to hit it with the sword.
    /// Two fireballs kill it, one if it is attacking.
    [CreateAssetMenu(menuName = "Bonedead/Harpy Config")]
    public class HarpyConfig : ScriptableObject
    {
        [Header("Health")]
        public float Health = 90f;
        [Tooltip("Damage taken is multiplied by this during the screech and the dive (fireball 60 x 2 kills it at once).")]
        public float DamageTakenWhileAttacking = 2f;
        [Tooltip("Damage taken is multiplied by this while stunned (two full sword swings kill it).")]
        public float DamageTakenWhileStunned = 1.5f;

        [Header("Senses")]
        [Tooltip("Notices the chimera this close (m, head to head), only with a clear line of sight.")]
        public float DetectionRadius = 12f;
        [Tooltip("Farther than this it gives up and goes back to its perch.")]
        public float LoseTargetRadius = 18f;
        [Tooltip("Only attacks from inside this half-angle (deg) of the chimera's view: it never dives from behind.")]
        public float ViewAngle = 35f;
        [Tooltip("What blocks sight and flight (walls, floors).")]
        public LayerMask ObstacleLayers = Physics.DefaultRaycastLayers;

        [Header("Flight")]
        [Tooltip("Height of its feet above the floor it was spawned on.")]
        public float HoverHeight = 1f;
        [Tooltip("Distance it keeps from the chimera while circling.")]
        public float PreferredDistance = 6f;
        [Tooltip("Faster than the chimera's sprint (about 3 m/s): walking up to it, it flies away.")]
        public float FlySpeed = 5f;
        [Tooltip("How fast it circles round to the front of the chimera's view (deg/s).")]
        public float OrbitSpeed = 50f;
        [Tooltip("Up-and-down bob while flying (m).")]
        public float BobHeight = 0.25f;
        public float BobRate = 1.6f;

        [Header("Attack")]
        public float AttackDamage = 12f;
        [Tooltip("Starts a dive from no farther than this (m).")]
        public float DiveRange = 10f;
        [Tooltip("The screech before the dive: hangs still, shaking - the time to shoot it.")]
        public float WindupDuration = 0.9f;
        public float DiveSpeed = 11f;
        [Tooltip("A dive ends after this long even if it got nowhere.")]
        public float DiveMaxTime = 1.5f;
        [Tooltip("Hits if the head is this close at the end of the dive (and nothing is in between).")]
        public float AttackReach = 1.4f;
        [Tooltip("Flying back up after a dive.")]
        public float RecoveryDuration = 1.5f;
        [Tooltip("Extra wait after recovering before the next screech.")]
        public float AttackCooldown = 2f;
        [Tooltip("Wait after first noticing the chimera before it may attack.")]
        public float FirstAttackDelay = 1.5f;
        public float HurtDuration = 0.35f;
        [Tooltip("A dive blocked by the shield stuns it this long, hanging where the dive ended.")]
        public float StunDuration = 2f;

        [Header("Sounds")]
        [Tooltip("Seconds between wing-flap sounds while it is not attacking (random in this range; about one clip long, so they follow each other).")]
        public Vector2 IdleCryInterval = new Vector2(0.8f, 1.1f);

        [Header("Look")]
        [Tooltip("Picture when there are no animations.")]
        public Sprite Picture;
        [Tooltip("Animator controller with the states named below (Assets/Animation/Harpy/harpy.controller).")]
        public RuntimeAnimatorController Animations;
        public string IdleAnimation = "New Animation";
        public string AttackAnimation = "Attack";
        public string HurtAnimation = "Hurt";
        public string DeathAnimation = "Death";
        [Tooltip("Source pixels per metre: every frame is drawn at this scale whatever its import settings.")]
        public float PixelsPerMeter = 1400f / 1.7f;
        [Tooltip("Picture size: 1 = as imported, 1.3 = 30% bigger (the body and hit box stay as they are).")]
        public float PictureScale = 1.3f;
        [Tooltip("Recoil when hit: the picture squashes this much (share of its size), springs back and settles. No red flash.")]
        public float HurtSquash = 0.2f;
        [Tooltip("Until it notices the chimera it is drawn in this colour, like the zombies.")]
        public Color SilhouetteColor = new Color(0.02f, 0.02f, 0.03f, 1f);
        public float RevealTime = 0.6f;
        [Tooltip("Wing flap: how much the picture stretches and how often.")]
        public float FlapAmount = 0.06f;
        public float FlapRate = 5f;
        [Tooltip("Lean of the picture during the dive (deg).")]
        public float DiveLean = 18f;
        public float WindupShake = 0.05f;

        [Header("Death")]
        [Tooltip("Seconds from death until the network object is removed (after the fade).")]
        public float DeathDuration = 2f;
        [Tooltip("Dies where it was hit and dissolves in ash, like a zombie.")]
        public float FadeDelay = 0.25f;
        public float FadeDuration = 1.2f;
        public Color ParticleColor = new Color(0.05f, 0.03f, 0.06f, 0.85f);
        public Color ParticleGlowColor = new Color(0.55f, 0.2f, 0.9f, 0.9f);
        public Vector2 ParticleLifetime = new Vector2(0.8f, 1.6f);
        public Vector2 ParticleSize = new Vector2(0.04f, 0.12f);
        public float ParticleEmissionRate = 140f;
        [Tooltip("Upward drift speed range (m/s).")]
        public Vector2 ParticleVelocity = new Vector2(0.3f, 0.9f);
        [Tooltip("Random sideways spread (m/s).")]
        public float ParticleSpread = 0.45f;
    }
}
