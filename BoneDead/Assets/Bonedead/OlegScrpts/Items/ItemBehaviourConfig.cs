using UnityEngine;

namespace Bonedead
{
    /// What a hand does with an item. Sword: a mouse gesture (hold LMB, swing, release) = attack
    /// Windup -> Strike (hit resolved once) -> Recovery; damage follows the swing speed.
    /// Shield: hold LMB = Block; a blocked hit throws the hand back (recoil). Release -> Recovery.
    /// Spellbook: LMB casts the selected spell (RMB = next), see Spells; RecoveryTime follows every cast.
    /// Swing speeds are in hand-pose units per second (the screen is 2 units wide), so they do not depend
    /// on the resolution, the mouse DPI setting or the frame rate.
    [CreateAssetMenu(menuName = "Bonedead/Item Behaviour")]
    public class ItemBehaviourConfig : ScriptableObject
    {
        public float WindupTime = 0.15f;
        [Tooltip("The hit is resolved once, when this phase starts.")]
        public float StrikeTime = 0.15f;
        [Tooltip("After an attack (Attack Recovery), or after lowering the shield. The item cannot be swapped until Idle.")]
        public float RecoveryTime = 0.4f;

        [Header("Potion (drunk by itself once it is in a hand)")]
        [Tooltip("HP (health potion) or mana (mana potion) restored.")]
        public float RestoreAmount = 50f;
        [Tooltip("Seconds of drinking (the hand is busy) before it takes effect.")]
        public float DrinkTime = 0.9f;

        [Header("Sword: swipe")]
        [Tooltip("Hand travel (pose units) a swing needs; less is mouse jitter, not an attack.")]
        public float MinSwipeDistance = 0.35f;
        [Tooltip("Speed is measured over this window (seconds), so one mouse spike or a slow frame cannot max it out.")]
        public float SwipeSampleWindow = 0.08f;
        [Tooltip("Slower than this = no attack.")]
        public float MinSwipeSpeed = 1.5f;
        [Tooltip("At or above this the swing deals MaxDamage.")]
        public float MaxSwipeSpeed = 9f;
        public float MinDamage = 5f;
        public float MaxDamage = 35f;
        [Tooltip("Normalized speed (0..1 between Min and Max swipe speed) -> share of the damage range.")]
        public AnimationCurve DamageCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        [Tooltip("Server accepts the client's measured speed only up to this many times its own measurement from the received hand poses.")]
        public float ServerSpeedTolerance = 1.6f;
        [Tooltip("How far (m) from the head the blade reaches, and the half-angle (deg) around the view it covers.")]
        public float Reach = 2.2f;
        public float ConeAngle = 35f;

        [Header("Spellbook")]
        [Tooltip("The spells this book holds, in RMB order.")]
        public SpellConfig[] Spells = new SpellConfig[0];

        [Header("Shield: block area and recoil")]
        [Tooltip("Blocking area = the shield picture on screen times this (1 = exactly the picture).")]
        public float BlockAreaScale = 0.9f;
        [Tooltip("How far the hand is thrown (pose units, the screen is 2 wide).")]
        public float RecoilStrength = 0.9f;
        [Tooltip("Weights of the push: x = sideways, y = up/down. The push goes away from where the blow came from.")]
        public Vector2 RecoilDirection = new Vector2(1f, 0.8f);
        [Tooltip("Seconds the hand takes to fly out.")]
        public float RecoilDuration = 0.2f;
        [Tooltip("Seconds until the hand is back to normal (offset gone, full control).")]
        public float RecoilRecoveryTime = 2f;
        [Tooltip("Mouse control right after the hit (1 = normal).")]
        [Range(0.05f, 1f)] public float MinimumControlMultiplier = 0.35f;
        [Tooltip("Recovery progress over time (0..1 -> 0..1): how fast the offset fades and control comes back.")]
        public AnimationCurve RecoveryCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        /// 0..1 strength of a swing; below MinSwipeSpeed it is not an attack (negative).
        public float SwingPower(float speed) =>
            speed < MinSwipeSpeed ? -1f : Mathf.InverseLerp(MinSwipeSpeed, MaxSwipeSpeed, speed);

        public float DamageFor(float power) =>
            power < 0f ? 0f : Mathf.Clamp(Mathf.Lerp(MinDamage, MaxDamage, DamageCurve.Evaluate(power)), MinDamage, MaxDamage);
    }
}
