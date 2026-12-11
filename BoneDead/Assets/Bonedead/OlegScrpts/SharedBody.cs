using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// State the server publishes for HUDs. Clients never derive turn order from the Transform.
    public struct BodyHudState : INetworkSerializable, IEquatable<BodyHudState>
    {
        public bool SessionActive;
        public bool TogetherMode;
        public Side Expected;
        public float Multiplier;
        public double ChainDeadline;
        public double StallUntil;
        public bool TurnConflict;
        public bool Stepping;
        public int LastAcceptedSeq;
        public int AcceptedCount;
        public int RejectCount;
        public FixedString64Bytes LastReject;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref SessionActive);
            serializer.SerializeValue(ref TogetherMode);
            serializer.SerializeValue(ref Expected);
            serializer.SerializeValue(ref Multiplier);
            serializer.SerializeValue(ref ChainDeadline);
            serializer.SerializeValue(ref StallUntil);
            serializer.SerializeValue(ref TurnConflict);
            serializer.SerializeValue(ref Stepping);
            serializer.SerializeValue(ref LastAcceptedSeq);
            serializer.SerializeValue(ref AcceptedCount);
            serializer.SerializeValue(ref RejectCount);
            serializer.SerializeValue(ref LastReject);
        }

        public bool Equals(BodyHudState o) =>
            SessionActive == o.SessionActive && TogetherMode == o.TogetherMode && Expected == o.Expected && Multiplier == o.Multiplier &&
            ChainDeadline == o.ChainDeadline && StallUntil == o.StallUntil && TurnConflict == o.TurnConflict &&
            Stepping == o.Stepping && LastAcceptedSeq == o.LastAcceptedSeq && AcceptedCount == o.AcceptedCount &&
            RejectCount == o.RejectCount && LastReject == o.LastReject;
    }

    /// The single chimera body. Server-owned: receives player intents over RPC, runs StepResolver,
    /// moves the CharacterController and publishes HUD state. NetworkTransform replicates position/yaw.
    [RequireComponent(typeof(CharacterController))]
    public class SharedBody : NetworkBehaviour
    {
        public static SharedBody Instance { get; private set; }

        [SerializeField] MovementConfig config;
        [SerializeField] Transform head;

        public readonly NetworkVariable<BodyHudState> Hud = new NetworkVariable<BodyHudState>();

        CharacterController controller;
        StepResolver resolver;
        float yaw;

        public Transform Head => head;
        public MovementConfig Config => config;
        public double ServerNow => NetworkManager.ServerTime.Time;

        /// Session gate, set by SessionController on the server once both players are connected.
        public bool SessionActive
        {
            get => IsServer && resolver != null && resolver.Active;
            set { if (IsServer) resolver.Active = value; }
        }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            head.localPosition = new Vector3(0f, config.CameraHeight, 0f);
            // Only the server moves the body; clients just follow the replicated transform.
            controller.enabled = IsServer;
            if (IsServer)
            {
                resolver = new StepResolver(config);
                yaw = transform.eulerAngles.y;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
        }

        // ---- Client -> server intents. Any connected client may call; the server validates the sender. ----

        /// Server only (the host's menu): simple walk = both press the same key; otherwise take turns.
        public void SetSimpleWalk(bool on)
        {
            if (!IsServer) return;
            var mode = on ? StepMode.Together : StepMode.Alternating;
            if (resolver.Mode == mode) return;
            resolver.Mode = mode;
            Debug.Log($"[Bonedead] Walk mode: {mode}");
        }

        public void SubmitStep(StepDirection direction, int seq) => StepRpc(direction, seq);
        public void SubmitTurnHeld(bool held, int seq) => TurnRpc(held, seq);
        public void SubmitStepHeld(StepDirection held, int seq) => StepHeldRpc(held, seq);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void StepHeldRpc(StepDirection held, int seq, RpcParams rpcParams = default)
        {
            var side = SessionController.Instance.SideOf(rpcParams.Receive.SenderClientId);
            resolver.SetStepHeld(side, held, seq, ServerNow);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void StepRpc(StepDirection direction, int seq, RpcParams rpcParams = default)
        {
            var side = SessionController.Instance.SideOf(rpcParams.Receive.SenderClientId);
            resolver.SubmitStep(side, direction, seq, ServerNow);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void TurnRpc(bool held, int seq, RpcParams rpcParams = default)
        {
            var side = SessionController.Instance.SideOf(rpcParams.Receive.SenderClientId);
            resolver.SetTurnHeld(side, held, seq, ServerNow);
        }

        // ---- Server simulation ----

        void Update()
        {
            if (!IsServer || !IsSpawned) return;

            double now = ServerNow;
            float dt = Time.deltaTime;
            resolver.Tick(now, dt);

            yaw += resolver.AngularVelocity * dt;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            MoveCurrentStep(dt);
            PublishHud();
        }

        void MoveCurrentStep(float dt)
        {
            var step = resolver.Current;
            if (step == null) return;

            float distance = Mathf.Min(step.Speed * dt, step.Remaining);
            float sign = step.Direction == StepDirection.Forward ? 1f : -1f;
            // Direction follows the body's current forward, so turning mid-step bends the path.
            Vector3 requested = transform.forward * (sign * distance);

            Vector3 before = transform.position;
            // shortcut: no gravity, the test map is a flat floor; add it when levels get slopes or drops.
            controller.Move(requested);
            Vector3 moved = transform.position - before;
            moved.y = 0f;

            bool blocked = distance > 0f && moved.magnitude < distance * config.BlockedFraction;
            resolver.ConsumeStep(distance, blocked);
        }

        void PublishHud()
        {
            var old = Hud.Value;
            Hud.Value = new BodyHudState
            {
                SessionActive = resolver.Active,
                TogetherMode = resolver.Mode == StepMode.Together,
                Expected = resolver.ExpectedSide,
                Multiplier = resolver.ChainMultiplier,
                ChainDeadline = double.IsNegativeInfinity(resolver.ChainDeadline) ? 0 : resolver.ChainDeadline,
                StallUntil = double.IsNegativeInfinity(resolver.StallUntil) ? 0 : resolver.StallUntil,
                TurnConflict = resolver.TurnConflict,
                Stepping = resolver.Current != null,
                LastAcceptedSeq = resolver.LastAcceptedSeq,
                AcceptedCount = resolver.AcceptedCount,
                RejectCount = resolver.RejectCount,
                LastReject = new FixedString64Bytes(Truncate(resolver.LastReject, 60)),
            };
            var hud = Hud.Value;
            // Event log for test sessions (only on change, never per frame).
            if (hud.AcceptedCount != old.AcceptedCount)
                Debug.Log($"[Bonedead] Step #{hud.AcceptedCount} accepted (seq {hud.LastAcceptedSeq}), next {hud.Expected}, x{hud.Multiplier:0.00}");
            if (hud.RejectCount != old.RejectCount)
                Debug.Log($"[Bonedead] Rejected: {hud.LastReject}");
        }

        static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
    }
}
