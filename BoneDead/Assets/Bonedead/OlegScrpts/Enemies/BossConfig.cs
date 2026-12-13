using UnityEngine;

namespace Bonedead
{
    public enum BossState : byte { Idle, Fight, Cross, Circles, Death }

    /// The final boss: stands still in the middle of its arena. When the chimera walks into the arena a long
    /// health bar appears at the top and the fight starts: it takes turns between two magic area attacks,
    /// each shown on the floor before it lands - a cross centred on the boss, then circles dropped one by one
    /// where the chimera stands (they stay put; get out). At half health it changes to its second look.
    [CreateAssetMenu(menuName = "Bonedead/Boss Config")]
    public class BossConfig : ScriptableObject
    {
        [Header("Health")]
        public float Health = 600f;
        [Tooltip("Share of health at which the second phase (second look) starts.")]
        [Range(0f, 1f)] public float Phase2At = 0.5f;
        [Tooltip("Swords hurt it from this phase on; before that only fireballs do and a sword just clangs off (1 = always).")]
        [Range(1, 2)] public int SwordFromPhase = 2;
        public string DisplayName = "BRATTY";

        [Header("Arena")]
        [Tooltip("The fight starts (and the boss health bar shows) while the chimera is this close (m).")]
        public float ArenaRadius = 16f;
        [Tooltip("Seconds after entering the arena before the first attack.")]
        public float FirstAttackDelay = 1.5f;
        [Tooltip("Rest between the end of one attack and the start of the next.")]
        public float AttackPause = 2.5f;

        [Header("Cross attack")]
        [Tooltip("Seconds the cross shows on the floor before it strikes.")]
        public float CrossWarnTime = 2.2f;
        [Tooltip("Width of each arm and how far each arm reaches from the boss (m).")]
        public float CrossWidth = 3f;
        public float CrossLength = 18f;
        [Tooltip("Each cross is turned this much from the previous one (45 = plus, then X).")]
        public float CrossTurn = 45f;
        public float CrossDamage = 30f;

        [Header("Circle attack")]
        [Tooltip("How many circles, dropped where the chimera stands, this many seconds apart.")]
        public int CircleCount = 3;
        public float CircleInterval = 2.2f;
        [Tooltip("Radius of a circle (m) and seconds from its appearing to bursting into flame.")]
        public float CircleRadius = 3.5f;
        public float CircleWarnTime = 2.8f;
        [Tooltip("How long the purple flames burn after the burst (damage is dealt once, at the burst).")]
        public float CircleBurnTime = 1.2f;
        public float CircleDamage = 25f;

        [Header("Look")]
        [Tooltip("Idle loop and the casting frames of each phase. Empty phase-2 lists: phase-1 frames tinted Phase2Tint.")]
        public Sprite[] Phase1Idle, Phase1Attack;
        public Sprite Phase1Arm;
        [Tooltip("Flinch frame on a hit and in the death throes; the black silhouette it darkens into when dying.")]
        public Sprite Phase1Hurt, Phase1Death;
        public Sprite[] Phase2Idle, Phase2Attack;
        public Sprite Phase2Arm, Phase2Hurt, Phase2Death;
        public Color Phase2Tint = new Color(1f, 0.62f, 0.75f);
        public float IdleFrameRate = 4f, AttackFrameRate = 3f;
        [Tooltip("Pixels of the frames per metre in the world, and an extra scale.")]
        public float PixelsPerMeter = 500f;
        public float PictureScale = 1.8f;
        [Tooltip("Extra scale of phase-2 frames of its own (drawn on a different canvas than phase 1).")]
        public float Phase2PictureScale = 0.7f;
        [Tooltip("On a hit: the flinch frame for HurtDuration s, squash springing back and a shake (m).")]
        public float HurtSquash = 0.08f;
        public float HurtDuration = 0.35f;
        public float HurtShake = 0.08f;
        [Tooltip("The casting arm glows in this colour, pulsing.")]
        public Color ArmGlow = new Color(0.8f, 0.45f, 1f);
        [Tooltip("Floor marks: outline, fill (alpha grows as the strike nears) and the flames / burst.")]
        public Color MarkLineColor = new Color(0.8f, 0.35f, 1f, 1f);
        public Color MarkFillColor = new Color(0.55f, 0.1f, 0.9f, 0.4f);
        public Color FlameColor = new Color(0.65f, 0.2f, 1f, 1f);
        public Color FlameGlowColor = new Color(0.95f, 0.75f, 1f, 1f);
        public float MarkLineWidth = 0.12f;

        [Header("Health bar")]
        public Font NameFont;
        public Color BarColor = new Color(0.62f, 0.05f, 0.08f);
        public Color BarLostColor = new Color(1f, 0.8f, 0.7f, 0.9f);

        [Header("Death")]
        [Tooltip("Death throes: the flinch frame shaking (m), darkening into the silhouette over DeathDarkenTime s; " +
                 "then, after FadeDelay s, it crumbles to ash over FadeDuration s. Gone from the server after DeathDuration s.")]
        public float DeathShake = 0.18f;
        public float DeathDarkenTime = 1.2f;
        public float FadeDelay = 1.6f;
        public float FadeDuration = 2f;
        public float DeathDuration = 4f;
        public Color ParticleColor = new Color(0.05f, 0.03f, 0.08f, 0.85f);
        public Color ParticleGlowColor = new Color(0.65f, 0.35f, 1f, 0.9f);

        [Header("Voice")]
        [Tooltip("Her voice, from the boss (3D, full volume within VoiceRange m): when the fight starts, at each attack " +
                 "(a random one), on a hit (not more often than HurtVoiceCooldown s), when phase 2 begins, at death. " +
                 "A new line cuts the one still playing. Empty: silent.")]
        public AudioClip FightStartVoice;
        public AudioClip[] AttackVoices = new AudioClip[0];
        public AudioClip HurtVoice, Phase2Voice, DeathVoice;
        public float HurtVoiceCooldown = 2f;
        [Range(0f, 1f)] public float VoiceVolume = 1f;
        public float VoiceRange = 15f;

        /// Frames for this phase (2 falls back to 1 when its art is missing).
        public Sprite[] Idle(int phase) => phase == 2 && Phase2Idle != null && Phase2Idle.Length > 0 ? Phase2Idle : Phase1Idle;
        public Sprite[] Attack(int phase) => phase == 2 && Phase2Attack != null && Phase2Attack.Length > 0 ? Phase2Attack : Phase1Attack;
        // Phase-2 art of its own has no separate arm unless given one: the phase-1 arm would not fit it.
        public Sprite Arm(int phase) => phase == 2 && (Phase2Arm != null || Phase2HasArt) ? Phase2Arm : Phase1Arm;
        public Sprite Hurt(int phase) => phase == 2 && Phase2Hurt != null ? Phase2Hurt : Phase1Hurt;
        public Sprite DeathFrame(int phase) => phase == 2 && Phase2Death != null ? Phase2Death : Phase1Death;
        public bool Phase2HasArt => Phase2Idle != null && Phase2Idle.Length > 0;
    }
}
