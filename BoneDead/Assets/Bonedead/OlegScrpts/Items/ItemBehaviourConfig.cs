using UnityEngine;

namespace Bonedead
{
    /// What a hand does with an item. Sword: a mouse gesture (hold LMB, swing, release) = attack
    /// Windup -> Strike (hitbox live) -> Recovery. Shield: hold LMB = Block; release -> Recovery.
    [CreateAssetMenu(menuName = "Bonedead/Item Behaviour")]
    public class ItemBehaviourConfig : ScriptableObject
    {
        public float WindupTime = 0.15f;
        [Tooltip("Hitbox is active only during this phase.")]
        public float StrikeTime = 0.15f;
        [Tooltip("After an attack, or after lowering the shield. The item cannot be swapped until Idle.")]
        public float RecoveryTime = 0.4f;
        [Tooltip("Sword: hand travel (pose units, the screen is 2 wide) the LMB gesture needs to count as a swing.")]
        public float GestureTravel = 0.5f;
    }
}
