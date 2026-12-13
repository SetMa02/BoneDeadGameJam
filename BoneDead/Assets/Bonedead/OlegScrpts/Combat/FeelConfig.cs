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
        FireballCast, BarrierCast, HealCast, PotionDrink, ComboDone, HarpyIdle, HarpyDive, MagicWound,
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
        [Tooltip("A new sound of this cue cuts the one still playing, so they never pile up.")]
        public bool CutPrevious = true;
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

        [Header("Heavy weapon sway (the view is dragged by the swing and springs back)")]
        [Tooltip("Strike: the view is pulled this far (degrees) toward the swing, at full power.")]
        public float SwingYaw = 3f;
        public float SwingRoll = 2.5f;
        [Tooltip("Windup: a small pull the other way, before the strike.")]
        public float WindupYaw = 1.2f;
        [Tooltip("Block: the blow knocks the view up (degrees) and rolls it away from the shield.")]
        public float BlockPitch = 2.5f;
        public float BlockRoll = 1.5f;
        [Tooltip("Soft and under-damped (damping < 2*sqrt(stiffness)): it overshoots a little, like a heavy weight.")]
        public float SwayStiffness = 45f;
        public float SwayDamping = 8f;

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

        [Header("Claw marks when a zombie hurts the chimera (reference pixels)")]
        public float ClawLength = 420f;
        public float ClawWidth = 26f;
        public float ClawSpacing = 58f;
        [Tooltip("How much each slash bows sideways.")]
        public float ClawCurve = 28f;
        [Tooltip("Random shift from the exact screen centre.")]
        public float ClawJitter = 60f;
        public float ClawDrawTime = 0.08f;
        public float ClawHoldTime = 0.5f;
        public float ClawFadeTime = 0.8f;
        public Color ClawColor = new Color(0.35f, 0.01f, 0.03f, 0.85f);
        public Color ClawWoundColor = new Color(0.85f, 0.08f, 0.06f, 0.9f);
        [Tooltip("Drops running down from the cuts.")]
        public int BloodDrops = 9;
        [Tooltip("Small spray when the cut lands.")]
        public int BloodSplatter = 10;
        public Color BloodColor = new Color(0.6f, 0.02f, 0.04f, 0.9f);

        [Header("Magic wound: the witch's bolt burns a hole of blue fire where it hit (reference pixels)")]
        [Tooltip("Seconds until it is gone: full for the first half, then it fades.")]
        public float MagicWoundTime = 10f;
        public float MagicWoundRadius = 240f;
        [Tooltip("The burnt middle that blocks the view.")]
        public Color MagicWoundCore = new Color(0.02f, 0.03f, 0.12f, 0.93f);
        public Color MagicWoundEdge = new Color(0.08f, 0.25f, 0.75f, 0.9f);
        public Color MagicWoundFlame = new Color(0.55f, 0.85f, 1f, 0.95f);
        [Tooltip("How far the flame tongues reach beyond the edge, as a share of the radius.")]
        public float MagicWoundFlameLength = 0.35f;

        [Header("Death screen")]
        [Tooltip("Seconds for the blood running down from the top to cover the whole screen.")]
        public float DeathCoverTime = 1.6f;
        [Tooltip("The colour the screen ends up (burgundy).")]
        public Color DeathColor = new Color(0.3f, 0.01f, 0.04f, 1f);
        [Tooltip("Streaks of blood running down (lighter and darker are mixed).")]
        public Color DeathDripColor = new Color(0.5f, 0.02f, 0.07f, 1f);
        public int DeathDrips = 46;
        [Tooltip("Seconds after the screen is covered before the buttons show.")]
        public float DeathButtonsDelay = 0.4f;
        [Tooltip("Seconds the blood takes to clear after a respawn.")]
        public float RespawnClearTime = 0.6f;
        [Tooltip("Font of \"YOU HAVE FALLEN\" and of the line under it (empty = the default font). The buttons use UiStyle's font.")]
        public Font DeathTitleFont, DeathTextFont;
        [Tooltip("Size of the title and of the line under it (px at 1080).")]
        public float DeathTitleSize = 56f, DeathTextSize = 20f;

        [Header("Health ring HUD (bottom centre)")]
        [Tooltip("Height of the ring on a 1080 px tall screen.")]
        public float RingHeight = 250f;
        [Tooltip("Gap from the bottom of the screen (px at 1080).")]
        public float RingBottomOffset = 4f;
        public Color RingHealthColor = new Color(0.8f, 0.06f, 0.1f, 1f);
        [Tooltip("The part just lost, fading down after a hit.")]
        public Color RingHealthLostColor = new Color(1f, 0.8f, 0.7f, 0.9f);
        public Color RingManaColor = new Color(0.15f, 0.42f, 1f, 1f);
        [Tooltip("Magic shield, stacked above the HP on the right half.")]
        public Color RingShieldColor = new Color(0.72f, 0.42f, 1f, 1f);
        [Tooltip("The empty vessels.")]
        public Color RingEmptyColor = new Color(0.05f, 0.03f, 0.04f, 0.85f);
        [Tooltip("Behind the face.")]
        public Color RingFaceBackColor = new Color(0.07f, 0.05f, 0.06f, 1f);
        [Tooltip("HP share at or below which the face changes: half, then low.")]
        public float FaceHalfBelow = 0.5f;
        public float FaceLowBelow = 0.2f;
        [Tooltip("Seconds the hurt face shows after HP goes down, and how hard it shakes (px at 1080).")]
        public float HitFaceTime = 0.5f;
        public float HitFaceShake = 7f;
        [Tooltip("Face size inside the circle (1 = fits the circle) and its shift (share of the circle, + = up).")]
        public float FaceZoom = 1.2f;
        public Vector2 FaceOffset = new Vector2(0f, -0.06f);
        [Tooltip("The ring PNG: centre of its vessels, measured in texture pixels from the bottom-left corner.")]
        public Vector2 RingCenterPx = new Vector2(616f, 704f);
        [Tooltip("Inner and outer radius of the vessels (texture px), and of the opening the face shows through.")]
        public float RingInnerPx = 426f;
        public float RingOuterPx = 476f;
        public float RingFacePx = 414f;

        [Header("Sounds (empty = silent; hooks for future SFX)")]
        public SfxEntry[] Sounds = new SfxEntry[0];

        [Header("Low health")]
        [Tooltip("Shared HP share (0..1) -> sword damage multiplier (hands also slow down: HandControlConfig.HealthSpeedCurve).")]
        public AnimationCurve HealthDamageCurve = new AnimationCurve(
            new Keyframe(0f, 0.5f), new Keyframe(0.25f, 0.6f), new Keyframe(0.5f, 0.85f), new Keyframe(0.75f, 1f), new Keyframe(1f, 1f));
    }
}
