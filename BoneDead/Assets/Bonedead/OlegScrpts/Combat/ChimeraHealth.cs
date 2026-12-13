using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Shared HP of the chimera and a minimal magic shield that soaks damage before HP. Lives on the
    /// shared body; only the server changes it, every instance reads it (HUD, hand speed).
    /// Test aids (host): "-magicShield 30" starts with that much magic, "-startHealth 0.2" with that share of HP,
    /// F2 heals to full, F3 adds MagicShieldTestAmount of magic, F4 spends ManaTestCost of mana, F5 kills.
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

        [Header("Death and checkpoints")]
        [Tooltip("Share of max HP after a respawn.")]
        [SerializeField, Range(0.05f, 1f)] float respawnHealthShare = 0.5f;
        [Tooltip("Server, read-only: the checkpoint the chimera respawns at (none yet = where the session started).")]
        [SerializeField] Checkpoint currentCheckpoint;

        public readonly NetworkVariable<float> Health = new NetworkVariable<float>();
        public readonly NetworkVariable<float> MagicShield = new NetworkVariable<float>();
        public readonly NetworkVariable<float> Mana = new NetworkVariable<float>();
        /// How many new checkpoints were reached this session (the HUD says "Checkpoint" when it grows).
        public readonly NetworkVariable<int> CheckpointsReached = new NetworkVariable<int>();
        /// Server time the Arcane Barrier ward fades (0 = no ward); drawn as the MagicSheild frame on both screens (BarrierVignette).
        public readonly NetworkVariable<double> BarrierUntil = new NetworkVariable<double>();

        /// Server: when HP last went down (Heal channels stop on it).
        public double LastHealthDamageTime { get; private set; } = double.NegativeInfinity;
        public bool BarrierActive => BarrierUntil.Value > NetworkManager.ServerTime.Time && MagicShield.Value > 0f;

        /// HP at zero: the body stops, both screens bleed out, either player can respawn (RequestRespawn).
        public bool Dead => IsSpawned && Health.Value <= 0f;
        public Checkpoint CurrentCheckpoint => currentCheckpoint;
        public float MaxHealth => maxHealth;
        public float HealthRatio => Mathf.Clamp01(Health.Value / maxHealth);
        public float MaxMana => maxMana;
        public float ManaRatio => Mathf.Clamp01(Mana.Value / maxMana);

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) return;
            body = GetComponent<SharedBody>();
            startPosition = transform.position;
            startYaw = transform.eulerAngles.y;
            Checkpoint.CreateFromArgs();
            KillZone.CreateFromArgs();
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
            if (!IsServer || damage <= 0f || Dead) return;
            float health = Health.Value, magic = MagicShield.Value;
            float absorbed = HealthPool.Apply(damage, ref health, ref magic);
            if (health < Health.Value) LastHealthDamageTime = NetworkManager.ServerTime.Time;
            if (absorbed > 0f) FeelNetwork.Send(FeelCue.BarrierHit, transform.position, Side.None, absorbed);
            if (health < Health.Value)
                FeelNetwork.Send(magicAt.HasValue ? FeelCue.MagicWound : FeelCue.PlayerHurt, magicAt ?? transform.position, Side.None, Health.Value - health);
            Health.Value = health;
            MagicShield.Value = magic;
            Debug.Log($"[Bonedead] Chimera hit by {source}: {damage:0.#} (magic took {absorbed:0.#}) -> HP {health:0.#}/{maxHealth:0}, magic {magic:0.#}");
            if (Dead) Debug.Log($"[Bonedead] Chimera died at {transform.position.ToString("F2")}, respawn at {(currentCheckpoint != null ? currentCheckpoint.name : "the start")}");
        }

        /// Either player, while dead: back to the current checkpoint with part of the HP. Enemies stay as they are.
        public void RequestRespawn() => RespawnRpc();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void RespawnRpc(RpcParams rpcParams = default)
        {
            if (!Dead) return; // the partner already pressed it
            Vector3 at = currentCheckpoint != null ? currentCheckpoint.SpawnPosition(body.Collider) : startPosition;
            float yaw = currentCheckpoint != null ? currentCheckpoint.Yaw : startYaw;
            body.Teleport(at, yaw);
            MagicShield.Value = 0f;
            BarrierUntil.Value = 0;
            Health.Value = maxHealth * respawnHealthShare;
            Debug.Log($"[Bonedead] Chimera respawned by client {rpcParams.Receive.SenderClientId} at {(currentCheckpoint != null ? currentCheckpoint.name : "the start")} {at.ToString("F2")}, HP {Health.Value:0}");
        }

        SharedBody body;
        Vector3 startPosition;
        float startYaw;
        readonly System.Collections.Generic.HashSet<Checkpoint> visited = new System.Collections.Generic.HashSet<Checkpoint>();

        // Server: a checkpoint never touched before becomes the respawn point when the body walks into it.
        void TrackCheckpoints()
        {
            Vector3 middle = transform.position + Vector3.up; // the body's middle, not the feet on the floor below
            foreach (var checkpoint in Checkpoint.All)
            {
                if (!checkpoint.Contains(middle) || !Checkpoint.Reach(ref currentCheckpoint, visited, checkpoint)) continue;
                CheckpointsReached.Value++;
                Debug.Log($"[Bonedead] Checkpoint {checkpoint.name} reached ({CheckpointsReached.Value} so far)");
            }
        }

        public void RestoreMana(float amount)
        {
            if (!IsServer) return;
            Mana.Value = Mathf.Min(maxMana, Mana.Value + amount);
        }

        public void Heal(float amount, bool log = true)
        {
            if (!IsServer || Dead) return; // only Respawn brings the chimera back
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
            if (!Dead) TrackCheckpoints();
            if (!Dead && KillZone.Touched(transform.position + Vector3.up) is KillZone zone)
                ApplyDamage(Health.Value + MagicShield.Value, $"falling into {zone.name}");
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
            if (keyboard.f5Key.wasPressedThisFrame) ApplyDamage(Health.Value + MagicShield.Value, "F5 (test: die)");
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
