using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Server-authoritative hand poses, on the shared body. Each player may move only the hand of
    /// their own side (decided from the real RPC sender). The server clamps the pose, stamps it with
    /// server time and publishes it; every instance draws both hands from these states.
    [RequireComponent(typeof(SharedBody))]
    public class HandsNetwork : NetworkBehaviour
    {
        public static HandsNetwork Instance { get; private set; }

        public readonly NetworkVariable<HandPoseState> LeftPose = new NetworkVariable<HandPoseState>();
        public readonly NetworkVariable<HandPoseState> RightPose = new NetworkVariable<HandPoseState>();

        SharedBody body;

        /// Raised on every instance when a side's confirmed pose changes (used for interpolation).
        public event System.Action<Side, HandPoseState> PoseChanged;

        void Awake() => body = GetComponent<SharedBody>();

        public override void OnNetworkSpawn()
        {
            Instance = this;
            LeftPose.OnValueChanged += OnLeftChanged;
            RightPose.OnValueChanged += OnRightChanged;
        }

        public override void OnNetworkDespawn()
        {
            LeftPose.OnValueChanged -= OnLeftChanged;
            RightPose.OnValueChanged -= OnRightChanged;
            if (Instance == this) Instance = null;
        }

        public HandPoseState StateOf(Side side) => side == Side.Left ? LeftPose.Value : RightPose.Value;

        void OnLeftChanged(HandPoseState _, HandPoseState now) => PoseChanged?.Invoke(Side.Left, now);
        void OnRightChanged(HandPoseState _, HandPoseState now) => PoseChanged?.Invoke(Side.Right, now);

        // ---- Client -> server ----

        public void SubmitPose(Vector2 pose, int seq) => PoseRpc(pose, seq);

        // Unreliable is fine: newer poses supersede older ones, stale ones are dropped by seq,
        // and the sender re-sends until the published Seq confirms it.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
        void PoseRpc(Vector2 pose, int seq, RpcParams rpcParams = default)
        {
            var side = SessionController.Instance.SideOf(rpcParams.Receive.SenderClientId);
            if (side == Side.None || !body.SessionActive) return;
            var variable = side == Side.Left ? LeftPose : RightPose;
            if (seq <= variable.Value.Seq) return; // duplicate or out of order

            if (float.IsNaN(pose.x) || float.IsNaN(pose.y)) pose = Vector2.zero;
            variable.Value = new HandPoseState
            {
                Pose = HandPoseState.Clamp(pose),
                ServerTime = NetworkManager.ServerTime.Time,
                Seq = seq,
            };
        }

        // ---- Server: hands rest while the session is not running ----

        void Update()
        {
            if (!IsServer || !IsSpawned || body.SessionActive) return;
            RestIfMoved(LeftPose);
            RestIfMoved(RightPose);
        }

        void RestIfMoved(NetworkVariable<HandPoseState> variable)
        {
            if (variable.Value.Pose == Vector2.zero) return;
            // Keep Seq: it is the ack the owner compares against.
            variable.Value = new HandPoseState { Pose = Vector2.zero, ServerTime = NetworkManager.ServerTime.Time, Seq = variable.Value.Seq };
        }
    }
}
