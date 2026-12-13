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
        [Tooltip("Shown over the book while it is held (the selected spell bright and bigger).")]
        public Sprite Icon;
        [Tooltip("Keys to type while holding LMB: U D L R (W S A D or arrows). Empty: LMB casts at once.")]
        public string Combo = "";

        [Header("Fireball")]
        public float ProjectileSpeed = 9f;
        [Tooltip("Flies this far (m) at most, then bursts.")]
        public float ProjectileRange = 25f;
        [Tooltip("Collision size of the flying ball (m).")]
        public float ProjectileRadius = 0.15f;
        public float BlastRadius = 2.5f;
        public float BlastDamage = 60f;
        [Tooltip("Degrees per second the ball turns toward its target (0 = flies straight).")]
        public float HomingTurnRate = 150f;
        [Tooltip("Targets: live zombies this close (m) in sight, within HomingConeAngle of the flight.")]
        public float HomingRange = 14f;
        public float HomingConeAngle = 75f;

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

    /// Stratagem-style spell input: type the spell's combo key by key; a wrong key starts it over.
    public class SpellCombo
    {
        public string Combo { get; private set; } = "";
        public int Progress { get; private set; }
        /// When the last wrong key was typed (for the red flash).
        public double FailTime { get; private set; } = double.NegativeInfinity;

        public void Start(string combo)
        {
            Combo = combo ?? "";
            Progress = 0;
        }

        /// True once the last key of the combo is typed; the combo is then ready to be typed again.
        public bool Feed(char key, double now)
        {
            if (Combo.Length == 0) return false;
            if (char.ToUpperInvariant(key) != char.ToUpperInvariant(Combo[Progress]))
            {
                Progress = 0;
                FailTime = now;
                return false;
            }
            if (++Progress < Combo.Length) return false;
            Progress = 0;
            return true;
        }

        public static string Arrows(string combo) =>
            combo.Replace('U', '\u2191').Replace('D', '\u2193').Replace('L', '\u2190').Replace('R', '\u2192');
    }
}
