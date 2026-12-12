using UnityEngine;

namespace Bonedead
{
    /// Tuning for mouse-driven hands and their network sync.
    /// The networked pose is normalized (-1..1 per axis); pixels only matter for drawing.
    [CreateAssetMenu(menuName = "Bonedead/Hand Control Config")]
    public class HandControlConfig : ScriptableObject
    {
        [Header("Input")]
        [Tooltip("Normalized pose units per mouse count. 0.004 = 250 counts to cross from center to the limit.")]
        public float MouseSensitivity = 0.004f;
        public bool InvertY;

        [Header("Health")]
        [Tooltip("Shared HP share (0..1) -> how fast the hands follow the mouse (1 = normal).")]
        public AnimationCurve HealthSpeedCurve = new AnimationCurve(
            new Keyframe(0f, 0.45f), new Keyframe(0.1f, 0.45f), new Keyframe(0.25f, 0.6f),
            new Keyframe(0.5f, 0.8f), new Keyframe(0.75f, 0.95f), new Keyframe(1f, 1f));
        [Tooltip("Hands never get slower than this while alive (low HP and shield recoil together).")]
        [Range(0.05f, 1f)] public float MinControlMultiplier = 0.2f;

        [Header("Hitstop (after your sword lands a hit)")]
        [Tooltip("Seconds the sword handles badly after a hit, easing back to normal by the end.")]
        [Min(0f)] public float HitHeavyTime = 1f;
        [Tooltip("First part of that time the hand does not move at all: the impact freeze.")]
        [Min(0f)] public float HitFreezeTime = 0.1f;
        [Tooltip("How fast the hand follows the mouse right after the freeze (1 = normal).")]
        [Range(0.05f, 1f)] public float HitControl = 0.2f;

        /// Hand speed factor this long after a sword hit: 0 while frozen, then HitControl rising back to 1.
        public float Hitstop(float sinceHit)
        {
            if (sinceHit < 0f || sinceHit >= HitHeavyTime) return 1f;
            if (sinceHit < HitFreezeTime) return 0f;
            return Mathf.Lerp(HitControl, 1f, (sinceHit - HitFreezeTime) / Mathf.Max(0.001f, HitHeavyTime - HitFreezeTime));
        }

        [Header("Shield block area (server)")]
        [Tooltip("Screen aspect the server assumes when it turns the shield picture into a blocking area.")]
        public float ReferenceAspect = 16f / 9f;

        [Header("Network")]
        [Tooltip("Max pose messages per second from one player.")]
        public float SendRate = 20f;
        [Tooltip("Smallest pose change worth sending.")]
        public float SendThreshold = 0.002f;
        [Tooltip("Resend the latest pose if the server has not confirmed it after this many seconds (covers lost packets).")]
        public float ResendAfter = 0.25f;
        [Tooltip("Remote hands are drawn this far in the past, so there are always two samples to blend.")]
        public float InterpolationDelay = 0.1f;

        [Header("Drawing (reference pixels, 1920x1080)")]
        [Tooltip("Hand tilt in degrees at the horizontal limit.")]
        public float MaxTilt = 12f;
        [Tooltip("Part of the image that always stays on screen.")]
        [Range(0.1f, 1f)] public float MinVisibleFraction = 0.5f;
    }
}
