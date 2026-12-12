using UnityEngine;

namespace Bonedead
{
    /// Everything that is felt but not simulated: camera shake and step sway, the sword trail, sparks,
    /// and which sound plays for which event. Each cue is also a hook for future SFX (fill Sounds).
    public enum FeelCue : byte
    {
        Footstep, SwordSwing, SwordHit, ShieldBlock, PlayerHurt, BarrierHit,
        SpellCast, FireballBurst, ComboKey, ComboFail, ZombieWindup, ZombieDeath, Pickup,
        // Appended only (the numbers are stored in FeelConfig.asset).
        FireballCast, BarrierCast, HealCast, PotionDrink, ComboDone,
    }

    [System.Serializable]
    public class SfxEntry
    {
        public FeelCue Cue;
        [Tooltip("One is picked at random each time. Empty: silent.")]
        public AudioClip[] Clips = new AudioClip[0];
        [Range(0f, 1f)] public float Volume = 1f;
        [Tooltip("Random pitch +- this, so repeats do not sound identical.")]
        [Range(0f, 0.5f)] public float PitchJitter = 0.08f;
        [Tooltip("Played at the listener (UI-like) instead of where it happened.")]
        public bool AtListener;
    }

    /// Asset: Assets/Bonedead/FeelConfig.asset (referenced by FeelNetwork on the SharedBody prefab).
    [CreateAssetMenu(menuName = "Bonedead/Feel Config")]
    public class FeelConfig : ScriptableObject
    {
        [Header("Camera shake (trauma 0..1, shake grows with its square)")]
        public float MaxShakeAngle = 2.5f;
        [Tooltip("Metres the camera moves at full trauma.")]
        public float MaxShakeOffset = 0.04f;
        public float ShakeFrequency = 18f;
        [Tooltip("Trauma lost per second.")]
        public float TraumaDecay = 1.6f;
        [Tooltip("The hands picture shakes along by this many reference pixels at full trauma.")]
        public float HandsShakePixels = 22f;

        [Header("Trauma per event")]
        public float SwordHitTrauma = 0.3f;
        public float ShieldBlockTrauma = 0.5f;
        [Tooltip("At 15 damage; scales with the blow.")]
        public float PlayerHurtTrauma = 0.55f;
        public float BarrierHitTrauma = 0.25f;
        [Tooltip("Right next to the camera; fades out to FireballShakeRange metres.")]
        public float FireballBurstTrauma = 0.55f;
        public float FireballShakeRange = 10f;
        public float FootstepTrauma = 0.06f;

        [Header("Heavy steps")]
        [Tooltip("The camera rises this much (m) mid-step.")]
        public float StepLift = 0.03f;
        [Tooltip("Sway to the side of the stepping leg (degrees), alternating.")]
        public float StepRoll = 1.4f;
        [Tooltip("Drop (m) when the foot lands, springing back.")]
        public float FootfallDrop = 0.07f;
        [Tooltip("Nod down (degrees) when the foot lands.")]
        public float FootfallPitch = 1.8f;
        public float KickStiffness = 90f;
        [Tooltip("Below 2*sqrt(stiffness) it bounces a little; above it settles slowly.")]
        public float KickDamping = 13f;
        [Tooltip("Hands dip by this many reference pixels per metre of the camera drop.")]
        public float HandsDropPixelsPerMeter = 500f;

        [Header("Sword trail (only while striking)")]
        public float TrailLifetime = 0.16f;
        public Color TrailColor = new Color(1f, 1f, 1f, 0.75f);
        [Tooltip("Where the trail starts along the blade (0 = hilt, 1 = tip).")]
        [Range(0f, 1f)] public float TrailInner = 0.45f;

        [Header("Sparks (reference pixels)")]
        public int ShieldSparkCount = 40;
        public Color ShieldSparkColor = new Color(1f, 0.8f, 0.35f);
        public int SwordSparkCount = 16;
        public Color SwordSparkColor = new Color(1f, 0.95f, 0.8f);
        public float SparkSpeed = 1100f;
        public float SparkLifetime = 0.45f;
        public float SparkSize = 10f;
        public float SparkGravity = 2500f;

        [Header("Sounds (empty = silent; hooks for future SFX)")]
        public SfxEntry[] Sounds = new SfxEntry[0];

        [Header("Low health")]
        [Tooltip("Shared HP share (0..1) -> sword damage multiplier (hands also slow down: HandControlConfig.HealthSpeedCurve).")]
        public AnimationCurve HealthDamageCurve = new AnimationCurve(
            new Keyframe(0f, 0.5f), new Keyframe(0.25f, 0.6f), new Keyframe(0.5f, 0.85f), new Keyframe(0.75f, 1f), new Keyframe(1f, 1f));
    }
}
