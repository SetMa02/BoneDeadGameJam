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

        [Header("Gravity and ground")]
        [Tooltip("Downward acceleration, m/s^2. Applied on the server every frame, steps or not.")]
        public float Gravity = 20f;
        public float MaxFallSpeed = 25f;
        [Tooltip("Small downward speed while standing, so the controller keeps touching the floor.")]
        public float GroundStickSpeed = 2f;
        [Tooltip("While standing, the body is pulled down onto ground this close below it (walking down steps without hopping). Farther = falling.")]
        public float GroundSnapDistance = 0.35f;
        [Tooltip("Contact may drop out this long (stair lips, edges) before the body counts as falling and its step is cancelled.")]
        public float GroundedGraceTime = 0.1f;
        [Tooltip("Highest stair step the body walks up (CharacterController.stepOffset).")]
        public float StepOffset = 0.35f;
        [Tooltip("Steepest walkable slope in degrees (CharacterController.slopeLimit).")]
        [Range(0f, 89f)] public float SlopeLimit = 45f;
        [Tooltip("Layers that count as ground for the snap probe.")]
        public LayerMask GroundLayers = Physics.DefaultRaycastLayers;

        [Header("View")]
        public float CameraHeight = 1.65f;
        public float CameraFOV = 75f;
    }
}
