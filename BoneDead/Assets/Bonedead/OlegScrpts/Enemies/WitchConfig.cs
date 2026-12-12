using UnityEngine;

namespace Bonedead
{
    public enum WitchState : byte { Idle, Aim, Cooldown, Hurt, Death, Shield }

    /// Witch tuning and art: stands where she was placed and, while she sees the chimera, aims (a purple
    /// glow players can read) and shoots a slow purple fireball that homes on the head. The physical shield
    /// does not stop it; only the magic shield (Arcane Barrier) soaks it. Swords never hurt her: a sword blow
    /// makes her raise her own shield for a few seconds. Only fireballs kill her.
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

        [Header("Shield (against swords)")]
        [Tooltip("A sword blow does no damage: she holds her shield this long (s) and does not shoot meanwhile. Each new blow restarts it.")]
        public float ShieldDuration = 3f;

        [Header("Look")]
        [Tooltip("Shown when there is no animator controller.")]
        public Sprite Picture;
        [Tooltip("Animator controller with the states named below (Assets/Animation/Whitch/Wiich.controller).")]
        public RuntimeAnimatorController Animations;
        public string IdleAnimation = "Idle";
        public string AttackAnimation = "Attack";
        public string HurtAnimation = "Damaged";
        public string ShieldAnimation = "Shield";
        public string DeathAnimation = "death";
        [Tooltip("Pixels of the frames per metre in the world (the 1080x1920 canvas is ~1.9 m at 1000).")]
        public float PixelsPerMeter = 1000f;
        [Tooltip("Size of the picture (1 = as drawn); the body and hit area stay the same.")]
        public float PictureScale = 1.3f;
        [Tooltip("Squash on a fireball hit, springing back (instead of a red flash).")]
        public float HurtSquash = 0.2f;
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
        [Tooltip("She dissolves where she stands into ash, like a zombie.")]
        public Color ParticleColor = new Color(0.05f, 0.03f, 0.08f, 0.85f);
        public Color ParticleGlowColor = new Color(0.45f, 0.35f, 1f, 0.9f);
        public Vector2 ParticleLifetime = new Vector2(0.8f, 1.6f);
        public Vector2 ParticleSize = new Vector2(0.04f, 0.12f);
        public float ParticleEmissionRate = 160f;
        [Tooltip("Upward drift speed range (m/s).")]
        public Vector2 ParticleVelocity = new Vector2(0.3f, 0.9f);
        [Tooltip("Random sideways spread (m/s).")]
        public float ParticleSpread = 0.45f;
    }
}
