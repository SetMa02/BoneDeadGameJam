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
        BodyMotor motor;
        StepResolver resolver;
        float fallStartY;
        // Test aid: "-logPos" logs the body (and world items) on server and client, to compare what each one shows.
        static readonly bool logPositions = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logPos") >= 0;
        float nextPositionLog, nextItemLog;
        float yaw;

        public Transform Head => head;
        public Collider Collider => controller;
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
                motor = new BodyMotor(controller, config);
                fallStartY = transform.position.y;
                yaw = transform.eulerAngles.y;
                ZombieSpawnPoint.SpawnAll(); // enemies live as long as the session's body
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) ZombieSpawnPoint.DespawnAll();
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
            if (logPositions && IsSpawned) LogPositions();
            if (!IsServer || !IsSpawned) return;

            double now = ServerNow;
            float dt = Time.deltaTime;
            resolver.Tick(now, dt);

            yaw += resolver.AngularVelocity * dt;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            MoveBody(dt);
            PublishHud();
        }

        /// Server: move the body at once (respawn): no interpolation on the clients, no fall counted.
        public void Teleport(Vector3 position, float newYaw)
        {
            if (!IsServer) return;
            controller.enabled = false; // a CharacterController would keep its old position
            yaw = newYaw;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            transform.SetPositionAndRotation(position, rotation);
            GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(position, rotation, transform.localScale);
            controller.enabled = true;
            fallStartY = position.y;
        }

        // Gravity runs every frame (between steps, during a stall, with the inventory open); a step only adds the horizontal part.
        void MoveBody(float dt)
        {
            var step = resolver.Current;
            float distance = 0f;
            Vector3 horizontal = Vector3.zero;
            if (step != null)
            {
                distance = Mathf.Min(step.Speed * dt, step.Remaining);
                float sign = step.Direction == StepDirection.Forward ? 1f : -1f;
                // Direction follows the body's current forward, so turning mid-step bends the path.
                horizontal = transform.forward * (sign * distance);
            }

            bool wasGrounded = motor.Grounded;
            float moved = motor.Move(horizontal, dt);
            resolver.SetGrounded(motor.Grounded); // footing lost: the rest of this step is cancelled
            LogFooting(wasGrounded);

            if (step != null && resolver.Current == step)
                resolver.ConsumeStep(distance, distance > 0f && moved < distance * config.BlockedFraction);
        }

        void LogFooting(bool wasGrounded)
        {
            if (wasGrounded == motor.Grounded) return;
            float y = transform.position.y;
            if (motor.Grounded) Debug.Log($"[Bonedead] Landed at y={y:0.00} after a {fallStartY - y:0.00} m fall");
            else
            {
                fallStartY = y;
                Debug.Log($"[Bonedead] Lost footing at y={y:0.00}");
            }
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

        void LogPositions()
        {
            string who = IsServer ? "server" : "client";
            if (Time.time >= nextPositionLog)
            {
                nextPositionLog = Time.time + 0.5f;
                var p = transform.position;
                Debug.Log($"[Bonedead] Pos {who} {p.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} yaw {transform.eulerAngles.y:0.0}");
                foreach (var enemy in Enemy.All)
                {
                    string state = enemy is ZombieAI z ? z.Net.Value.State.ToString() : enemy is HarpyAI h ? h.Net.Value.State.ToString() : "?";
                    Debug.Log($"[Bonedead] {(enemy is HarpyAI ? "Harpy" : "Zombie")} {who} {enemy.NetworkObjectId} {state} at {enemy.transform.position.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}");
                }
            }
            if (Time.time >= nextItemLog)
            {
                nextItemLog = Time.time + 2f;
                foreach (var item in WorldItem.All)
                    Debug.Log($"[Bonedead] Item {who} #{item.Item.Value.Id} at {item.transform.position.ToString("F2")}");
            }
        }

        static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max);
    }
}
