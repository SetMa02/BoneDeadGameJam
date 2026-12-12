using UnityEngine;

namespace Bonedead
{
    public enum HarpyState : byte { Idle, Hover, Windup, Dive, Recovery, Hurt, Death }

    /// Harpy tuning and art: a flyer for big rooms. Keeps its distance in the air, flies round into the
    /// chimera's view, screeches (windup) and dives at the head. Two fireballs kill it, one if it is attacking.
    [CreateAssetMenu(menuName = "Bonedead/Harpy Config")]
    public class HarpyConfig : ScriptableObject
    {
        [Header("Health")]
        public float Health = 90f;
        [Tooltip("Damage taken is multiplied by this during the screech and the dive (fireball 60 x 2 kills it at once).")]
        public float DamageTakenWhileAttacking = 2f;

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
        public float FlySpeed = 3.5f;
        [Tooltip("How fast it circles round to the front of the chimera's view (deg/s).")]
        public float OrbitSpeed = 50f;
        [Tooltip("Up-and-down bob while flying (m).")]
        public float BobHeight = 0.25f;
        public float BobRate = 1.6f;
        [Tooltip("Speed of the fall when it dies (m/s).")]
        public float FallSpeed = 5f;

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

        [Header("Sounds")]
        [Tooltip("Seconds between idle cries (random in this range).")]
        public Vector2 IdleCryInterval = new Vector2(4f, 9f);

        [Header("Look")]
        public Sprite Picture;
        public Color HurtTint = new Color(1f, 0.55f, 0.55f);
        [Tooltip("Red flash while screeching.")]
        public Color WindupTint = new Color(1f, 0.7f, 0.7f);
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
        public float DeathDuration = 2f;
        public float FadeDelay = 0.6f;
        public float FadeDuration = 1.2f;
    }
}
