using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Sends server-side feel cues (hits, blocks, bursts...) to both players. On the SharedBody prefab;
    /// also hands its FeelConfig to GameFeel, so every scene that spawns the body uses the same feel.
    public class FeelNetwork : NetworkBehaviour
    {
        [SerializeField] FeelConfig config;
        public static FeelNetwork Instance { get; private set; }

        void Awake()
        {
            if (config != null) GameFeel.Config = config;
        }

        public override void OnNetworkSpawn() => Instance = this;

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        /// Server: everyone (host included) feels this.
        public static void Send(FeelCue cue, Vector3 position, Side side = Side.None, float strength = 1f)
        {
            if (Instance != null && Instance.IsServer && Instance.IsSpawned) Instance.FeelRpc(cue, position, side, strength);
        }

        [Rpc(SendTo.Everyone)]
        void FeelRpc(FeelCue cue, Vector3 position, Side side, float strength) => GameFeel.Play(cue, position, side, strength);
    }
}
