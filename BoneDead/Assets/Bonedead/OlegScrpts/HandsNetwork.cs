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
        /// Last blocked blow per hand (see HandRecoil). Set by the server, played back by everyone.
        public readonly NetworkVariable<HandRecoilState> LeftRecoil = new NetworkVariable<HandRecoilState>();
        public readonly NetworkVariable<HandRecoilState> RightRecoil = new NetworkVariable<HandRecoilState>();

        SharedBody body;
        // Server: the poses as received, to check how fast a player really swung (see InventoryNetwork.AttackRpc).
        readonly SwipeMeter leftReceived = new SwipeMeter(), rightReceived = new SwipeMeter();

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
        public HandRecoilState RecoilOf(Side side) => side == Side.Left ? LeftRecoil.Value : RightRecoil.Value;
        double Now => NetworkManager.ServerTime.Time;

        /// The shield config a recoil plays with (the item may have been swapped since; the id still resolves).
        ItemBehaviourConfig RecoilConfig(HandRecoilState state) =>
            state.IsSet && InventoryNetwork.Instance != null ? InventoryNetwork.Instance.Config.Find(state.ShieldDef)?.Behaviour : null;

        /// Where the hand really is: the player's pose plus the recoil offset (drawing and blocking use this).
        public Vector2 EffectivePose(Side side, Vector2 controlPose)
        {
            var recoil = RecoilOf(side);
            return HandPoseState.Clamp(controlPose + HandRecoil.Offset(recoil, RecoilConfig(recoil), Now));
        }

        /// Share of normal mouse control left by a recent blocked blow (1 = none).
        public float RecoilControl(Side side)
        {
            var recoil = RecoilOf(side);
            return HandRecoil.Control(recoil, RecoilConfig(recoil), Now);
        }

        /// Server: the server's own view of the hand right now.
        public Vector2 ServerEffectivePose(Side side) => EffectivePose(side, StateOf(side).Pose);

        /// Server: a shield in this hand took a blow.
        public void ApplyRecoil(Side side, Vector2 push, ushort shieldDef)
        {
            if (!IsServer) return;
            var state = new HandRecoilState { Push = push, StartTime = Now, ShieldDef = shieldDef };
            if (side == Side.Left) LeftRecoil.Value = state; else RightRecoil.Value = state;
        }

        /// Server: peak windowed speed of the poses received from this side since `since`.
        public float ReceivedSwipePeak(Side side, double since, float window) =>
            (side == Side.Left ? leftReceived : rightReceived).PeakSince(since, window);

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
            (side == Side.Left ? leftReceived : rightReceived).Add(variable.Value.ServerTime, variable.Value.Pose, float.PositiveInfinity);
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
