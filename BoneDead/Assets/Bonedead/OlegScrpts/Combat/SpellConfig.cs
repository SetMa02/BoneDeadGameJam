using UnityEngine;

namespace Bonedead
{
    public enum SpellKind : byte { Fireball, ArcaneBarrier, Heal }

    /// One spell of the spellbook (GDD: expensive, committed casts). Assets: Assets/Bonedead/Items/Spells.
    /// Cast = the hand is busy for CastTime (the windup players see), then the effect fires once
    /// (Heal: channels for HealDuration), then the book's RecoveryTime. Mana is paid when the cast starts.
    [CreateAssetMenu(menuName = "Bonedead/Spell")]
    public class SpellConfig : ScriptableObject
    {
        public SpellKind Kind;
        public string DisplayName = "Spell";
        public float ManaCost = 40f;
        [Tooltip("Seconds of casting before the effect: the hand cannot do anything else.")]
        public float CastTime = 0.6f;
        [Tooltip("Tint of the book while this spell is cast (and its HUD name).")]
        public Color Color = Color.white;

        [Header("Fireball")]
        public float ProjectileSpeed = 9f;
        [Tooltip("Flies this far (m) at most, then bursts.")]
        public float ProjectileRange = 25f;
        [Tooltip("Collision size of the flying ball (m).")]
        public float ProjectileRadius = 0.15f;
        public float BlastRadius = 2.5f;
        public float BlastDamage = 60f;

        [Header("Arcane Barrier")]
        [Tooltip("Damage the ward soaks (it fills the magic shield up to this).")]
        public float BarrierAmount = 60f;
        [Tooltip("Seconds until the ward fades, whatever is left of it.")]
        public float BarrierDuration = 12f;

        [Header("Heal")]
        [Tooltip("HP restored over the whole channel.")]
        public float HealAmount = 40f;
        public float HealDuration = 3f;
        [Tooltip("Taking HP damage while channelling stops the heal (the mana is gone).")]
        public bool HealInterruptedByDamage = true;

        /// How long the effect phase holds the hand: the channel for Heal, an instant for the rest.
        public float EffectTime(float instant) => Kind == SpellKind.Heal ? HealDuration : instant;
    }
}
