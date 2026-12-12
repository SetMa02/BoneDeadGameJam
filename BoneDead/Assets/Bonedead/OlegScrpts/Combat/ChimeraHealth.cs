using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Shared HP of the chimera and a minimal magic shield that soaks damage before HP. Lives on the
    /// shared body; only the server changes it, every instance reads it (HUD, hand speed).
    /// Test aids (host): "-magicShield 30" starts with that much magic, "-startHealth 0.2" with that share of HP,
    /// F2 heals to full, F3 adds MagicShieldTestAmount of magic, F4 spends ManaTestCost of mana.
    /// Mana is the shared pool for spells (spells themselves are not in yet); it slowly regenerates.
    [RequireComponent(typeof(SharedBody))]
    public class ChimeraHealth : NetworkBehaviour
    {
        public static ChimeraHealth Instance { get; private set; }

        [SerializeField, Min(1f)] float maxHealth = 100f;
        [Tooltip("Magic shield at the start of a session (0 = none).")]
        [SerializeField, Min(0f)] float startMagicShield;
        [SerializeField, Min(0f)] float magicShieldTestAmount = 30f;
        [SerializeField, Min(1f)] float maxMana = 100f;
        [Tooltip("Mana per second. Low on purpose: spells are expensive.")]
        [SerializeField, Min(0f)] float manaRegenPerSecond = 2f;
        [SerializeField, Min(0f)] float manaTestCost = 30f;

        public readonly NetworkVariable<float> Health = new NetworkVariable<float>();
        public readonly NetworkVariable<float> MagicShield = new NetworkVariable<float>();
        public readonly NetworkVariable<float> Mana = new NetworkVariable<float>();
        /// Server time the Arcane Barrier ward fades (0 = no ward); drawn as the MagicSheild frame on both screens (BarrierVignette).
        public readonly NetworkVariable<double> BarrierUntil = new NetworkVariable<double>();

        /// Server: when HP last went down (Heal channels stop on it).
        public double LastHealthDamageTime { get; private set; } = double.NegativeInfinity;
        public bool BarrierActive => BarrierUntil.Value > NetworkManager.ServerTime.Time && MagicShield.Value > 0f;

        public float MaxHealth => maxHealth;
        public float HealthRatio => Mathf.Clamp01(Health.Value / maxHealth);
        public float MaxMana => maxMana;
        public float ManaRatio => Mathf.Clamp01(Mana.Value / maxMana);

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) return;
            Health.Value = maxHealth * ArgFloat("-startHealth", 1f);
            MagicShield.Value = ArgFloat("-magicShield", startMagicShield);
            Mana.Value = maxMana * ArgFloat("-startMana", 1f);
        }

        /// Server: pay for a spell. False (nothing spent) if there is not enough mana.
        public bool TrySpendMana(float cost)
        {
            if (!IsServer || Mana.Value < cost) return false;
            Mana.Value -= cost;
            return true;
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        /// Server: a hit that got past the physical shield. Magic soaks first, the rest is HP.
        /// `magicAt`: a magic blow (the witch's bolt) - wounds the screen where it hit instead of claw marks.
        public void ApplyDamage(float damage, string source, Vector3? magicAt = null)
        {
            if (!IsServer || damage <= 0f) return;
            float health = Health.Value, magic = MagicShield.Value;
            float absorbed = HealthPool.Apply(damage, ref health, ref magic);
            if (health < Health.Value) LastHealthDamageTime = NetworkManager.ServerTime.Time;
            if (absorbed > 0f) FeelNetwork.Send(FeelCue.BarrierHit, transform.position, Side.None, absorbed);
            if (health < Health.Value)
                FeelNetwork.Send(magicAt.HasValue ? FeelCue.MagicWound : FeelCue.PlayerHurt, magicAt ?? transform.position, Side.None, Health.Value - health);
            Health.Value = health;
            MagicShield.Value = magic;
            Debug.Log($"[Bonedead] Chimera hit by {source}: {damage:0.#} (magic took {absorbed:0.#}) -> HP {health:0.#}/{maxHealth:0}, magic {magic:0.#}");
        }

        public void RestoreMana(float amount)
        {
            if (!IsServer) return;
            Mana.Value = Mathf.Min(maxMana, Mana.Value + amount);
        }

        public void Heal(float amount, bool log = true)
        {
            if (!IsServer) return;
            Health.Value = Mathf.Min(maxHealth, Health.Value + amount);
            if (log) Debug.Log($"[Bonedead] Chimera healed -> HP {Health.Value:0.#}");
        }

        /// Server: Arcane Barrier. The magic shield is topped up to `amount` and vanishes after `duration`.
        public void RaiseBarrier(float amount, float duration)
        {
            if (!IsServer) return;
            MagicShield.Value = Mathf.Max(MagicShield.Value, amount);
            BarrierUntil.Value = NetworkManager.ServerTime.Time + duration;
            Debug.Log($"[Bonedead] Arcane Barrier up: {MagicShield.Value:0} for {duration:0.#} s");
        }

        void Update()
        {
            if (!IsServer || !IsSpawned) return;
            if (Mana.Value < maxMana) Mana.Value = Mathf.Min(maxMana, Mana.Value + manaRegenPerSecond * Time.deltaTime);
            if (BarrierUntil.Value > 0 && NetworkManager.ServerTime.Time >= BarrierUntil.Value)
            {
                BarrierUntil.Value = 0;
                MagicShield.Value = 0f; // the ward fades with whatever it had left
                Debug.Log("[Bonedead] Arcane Barrier faded");
            }
            if (UnityEngine.InputSystem.Keyboard.current == null || !Application.isFocused) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard.f2Key.wasPressedThisFrame) Heal(maxHealth);
            if (keyboard.f3Key.wasPressedThisFrame)
            {
                MagicShield.Value += magicShieldTestAmount;
                Debug.Log($"[Bonedead] Magic shield -> {MagicShield.Value:0.#}");
            }
            if (keyboard.f4Key.wasPressedThisFrame)
                Debug.Log(TrySpendMana(manaTestCost) ? $"[Bonedead] Spent {manaTestCost:0} mana -> {Mana.Value:0.#}" : "[Bonedead] Not enough mana");
        }

        static float ArgFloat(string name, float fallback)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }
    }
}
