using UnityEngine;

namespace Bonedead
{
    public enum StepMode
    {
        Alternating, // players take turns: P1, P2, P1... (GDD)
        Together,    // simplified: walk while both HOLD the same W or S; one alone or nobody = stand still
    }

    /// Tuning for shared-body locomotion. Starting values from the task, not final balance.
    [CreateAssetMenu(menuName = "Bonedead/Movement Config")]
    public class MovementConfig : ScriptableObject
    {
        [Header("Steps")]
        [Tooltip("Start value of the host's Walk mode switch. Alternating = take turns (GDD). Together = simple: walk while both hold the same W/S.")]
        public StepMode Mode = StepMode.Alternating;
        public float StepDistance = 0.55f;
        public float BaseStepDuration = 0.32f;
        [Tooltip("Partner's next step within this many seconds (<=) keeps the chain.")]
        public float CadenceWindow = 0.5f;
        public float SpeedIncreasePerChainedStep = 0.15f;
        public float MaxSpeedMultiplier = 1.75f;
        [Tooltip("Opposite W/S from different players within this window (server receive time) = Stall.")]
        public float ConflictWindow = 0.05f;
        [Tooltip("Future steps allowed beyond the one being executed.")]
        public int MaxPendingSteps = 1;
        [Tooltip("A step frame that moves less than this fraction of the requested distance counts as blocked.")]
        public float BlockedFraction = 0.5f;
        public float StallDisplayTime = 0.6f;

        [Header("Turning")]
        public float TurnSpeed = 90f;
        public float TurnAccelerationTime = 0.1f;

        [Header("View")]
        public float CameraHeight = 1.65f;
        public float CameraFOV = 75f;
    }
}
