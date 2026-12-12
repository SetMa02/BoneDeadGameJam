using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Shared HP of the chimera and a minimal magic shield that soaks damage before HP. Lives on the
    /// shared body; only the server changes it, every instance reads it (HUD, hand speed).
    /// Test aids (host): "-magicShield 30" starts with that much magic, "-startHealth 0.2" with that share of HP,
    /// F2 heals to full, F3 adds MagicShieldTestAmount of magic.
    [RequireComponent(typeof(SharedBody))]
    public class ChimeraHealth : NetworkBehaviour
    {
        public static ChimeraHealth Instance { get; private set; }

        [SerializeField, Min(1f)] float maxHealth = 100f;
        [Tooltip("Magic shield at the start of a session (0 = none).")]
        [SerializeField, Min(0f)] float startMagicShield;
        [SerializeField, Min(0f)] float magicShieldTestAmount = 30f;

        public readonly NetworkVariable<float> Health = new NetworkVariable<float>();
        public readonly NetworkVariable<float> MagicShield = new NetworkVariable<float>();

        public float MaxHealth => maxHealth;
        public float HealthRatio => Mathf.Clamp01(Health.Value / maxHealth);

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) return;
            Health.Value = maxHealth * ArgFloat("-startHealth", 1f);
            MagicShield.Value = ArgFloat("-magicShield", startMagicShield);
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        /// Server: a hit that got past the physical shield. Magic soaks first, the rest is HP.
        public void ApplyDamage(float damage, string source)
        {
            if (!IsServer || damage <= 0f) return;
            float health = Health.Value, magic = MagicShield.Value;
            float absorbed = HealthPool.Apply(damage, ref health, ref magic);
            Health.Value = health;
            MagicShield.Value = magic;
            Debug.Log($"[Bonedead] Chimera hit by {source}: {damage:0.#} (magic took {absorbed:0.#}) -> HP {health:0.#}/{maxHealth:0}, magic {magic:0.#}");
        }

        public void Heal(float amount)
        {
            if (!IsServer) return;
            Health.Value = Mathf.Min(maxHealth, Health.Value + amount);
            Debug.Log($"[Bonedead] Chimera healed -> HP {Health.Value:0.#}");
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || UnityEngine.InputSystem.Keyboard.current == null || !Application.isFocused) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard.f2Key.wasPressedThisFrame) Heal(maxHealth);
            if (keyboard.f3Key.wasPressedThisFrame)
            {
                MagicShield.Value += magicShieldTestAmount;
                Debug.Log($"[Bonedead] Magic shield -> {MagicShield.Value:0.#}");
            }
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
