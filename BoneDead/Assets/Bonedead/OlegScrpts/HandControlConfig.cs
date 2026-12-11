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
        [Tooltip("Screen offset at pose = 1 on each axis.")]
        public Vector2 MaxOffset = new Vector2(420f, 260f);
        [Tooltip("Hand tilt in degrees at the horizontal limit.")]
        public float MaxTilt = 12f;
        [Tooltip("Part of the image that always stays on screen.")]
        [Range(0.1f, 1f)] public float MinVisibleFraction = 0.5f;
    }
}
