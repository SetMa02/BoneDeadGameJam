using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// The chimera's shared inventory and what each hand does with its item. Lives on the shared body.
    /// Only the server changes anything; clients send requests (pick up, move/swap, drop, use) and
    /// the side is always taken from the real RPC sender (P1 = Left hand, P2 = Right hand).
    /// Slots: [0] P1 weapon, [1] P2 weapon, then P1's pockets, then P2's pockets (see Inventory).
    /// Over the network go only instance ids + definition ids; sprites and assets are in every build.
    [RequireComponent(typeof(SharedBody))]
    public class InventoryNetwork : NetworkBehaviour
    {

        public static InventoryNetwork Instance { get; private set; }

        [SerializeField] InventoryConfig config;
        [SerializeField] WorldItem worldItemPrefab;
        [Tooltip("Child of the shared view point (Head). Drops start here and go along its forward; its local position is the offset from the view.")]
        [SerializeField] Transform dropOrigin;

        /// Same layout as Inventory.Slots. One list, so a swap arrives as one update.
        public readonly NetworkList<ItemInstance> Slots = new NetworkList<ItemInstance>();
        public readonly NetworkVariable<HandAction> LeftAction = new NetworkVariable<HandAction>();
        public readonly NetworkVariable<HandAction> RightAction = new NetworkVariable<HandAction>();

        SharedBody body;
        Collider bodyCollider; // the head sits inside it: never counts as "in the way"
        Inventory inventory;
        readonly HandActionMachine leftHand = new HandActionMachine(), rightHand = new HandActionMachine();
        uint nextInstanceId;

        public InventoryConfig Config => config;

        /// Local only: the last answer the server sent to this player (shown in the inventory window).
        public string LastMessage { get; private set; } = "";
        public float LastMessageTime { get; private set; } = -100f;

        void Awake()
        {
            body = GetComponent<SharedBody>();
            bodyCollider = GetComponent<CharacterController>();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) return;
            inventory = new Inventory(config.PocketsPerPlayer);
            nextInstanceId = 1;
            leftHand.SetItem(null);
            rightHand.SetItem(null);
            Publish();
            foreach (var point in FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.InstanceID))
                if (point.Item != null) SpawnWorldItem(NewInstance(point.Item), point.transform.position, Vector3.zero);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
                foreach (var item in new List<WorldItem>(WorldItem.All))
                    if (item.IsSpawned) item.NetworkObject.Despawn(true); // a new session starts from the scene again
            if (Instance == this) Instance = null;
        }

        // ---- Read side (every instance) ----

        public int PocketsPerPlayer => Mathf.Max(0, (Slots.Count - Inventory.FirstPocket) / 2);
        public int Pocket(Side owner, int n) => Inventory.FirstPocket + (owner == Side.Right ? PocketsPerPlayer : 0) + n;
        public ItemInstance SlotItem(int slot) => slot >= 0 && slot < Slots.Count ? Slots[slot] : ItemInstance.None;
        public ItemInstance HandItem(Side side) => side == Side.None ? ItemInstance.None : SlotItem(Inventory.WeaponSlot(side));
        public bool CanEquip(ItemInstance item) => Def(item) is ItemDefinition d && d.Equippable;
        public ItemDefinition Def(ItemInstance item) => config.Find(item.Def);
        public ItemDefinition HandDef(Side side) => Def(HandItem(side));
        public HandAction ActionOf(Side side) => side == Side.Left ? LeftAction.Value : RightAction.Value;

        /// The item the shared view aims at (closest to the view direction inside the cone and range).
        /// The view never pitches, so the cone is measured around the vertical axis: items on the floor right ahead count.
        public WorldItem FindAimTarget()
        {
            Vector3 head = body.Head.position, forward = Vector3.ProjectOnPlane(body.Head.forward, Vector3.up);
            WorldItem best = null;
            float bestAngle = config.AimConeAngle;
            foreach (var item in WorldItem.All)
            {
                Vector3 to = item.AimPoint - head;
                if (to.magnitude > config.PickupDistance) continue;
                float angle = Vector3.Angle(forward, Vector3.ProjectOnPlane(to, Vector3.up));
                if (angle > bestAngle || WorldItemRules.CheckPickup(head, item.AimPoint, config.PickupDistance, bodyCollider, config.ObstacleLayers) != null) continue;
                bestAngle = angle;
                best = item;
            }
            return best;
        }

        // ---- Requests (client -> server) ----

        /// Move the item in `from` to `to` (swap if `to` is occupied), naming what the player saw in both.
        public void RequestMove(int from, int to, uint expectedFrom, uint expectedTo) => MoveRpc(from, to, expectedFrom, expectedTo);
        public void RequestDrop(int slot, uint expectedId) => DropRpc(slot, expectedId);
        public void RequestPickup(WorldItem item)
        {
            if (item != null && item.IsSpawned) PickupRpc(item.NetworkObject); // on the host it may already be gone
        }
        public void RequestAttack() => AttackRpc();
        public void SetBlockHeld(bool held) => BlockRpc(held);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void MoveRpc(int from, int to, uint expectedFrom, uint expectedTo, RpcParams p = default)
        {
            var side = Sender(p);
            var moving = inventory.IsValid(from) ? inventory.Slots[from] : ItemInstance.None;
            // Touching your own weapon slot needs an idle hand: no swap mid-attack, during Recovery or a block.
            bool weapon = Inventory.IsWeaponSlot(from) || Inventory.IsWeaponSlot(to);
            string error = Gate(side) ?? (weapon && Inventory.CanUse(side, from) && Inventory.CanUse(side, to) ? HandBusy(side) : null)
                           ?? inventory.Move(side, from, to, expectedFrom, expectedTo, CanEquip);
            if (error == null && weapon) Machine(side).SetItem(Def(inventory.Hand(side))); // old behaviour (and hitbox) gone
            Finish(p, error, $"Moved {Name(moving)}: {SlotName(from)} -> {SlotName(to)}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void DropRpc(int slot, uint expectedId, RpcParams p = default)
        {
            string error = Gate(Sender(p)) ?? inventory.CheckDrop(Sender(p), slot, expectedId);
            ItemInstance item = error == null ? inventory.Slots[slot] : default;
            if (error == null)
            {
                // Always from the server's own body: a client never tells where the item goes.
                if (!WorldItemRules.TryFindDropSpot(dropOrigin.position, dropOrigin.forward, config.DropDistance, config.DropMinDistance,
                        worldItemPrefab.Radius, out var spot, bodyCollider, config.ObstacleLayers))
                    error = "No room to drop here";
                else if (!SpawnWorldItem(item, spot, dropOrigin.forward * config.DropThrowSpeed))
                    error = "Could not drop";
                else
                {
                    inventory.Remove(slot); // only after the world item exists: never lost, never doubled
                    Debug.Log($"[Bonedead] Drop spot {spot.ToString("F2")} from {dropOrigin.position.ToString("F2")} along {dropOrigin.forward.ToString("F2")}");
                }
            }
            Finish(p, error, $"Dropped {Name(item)}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void PickupRpc(NetworkObjectReference target, RpcParams p = default)
        {
            string error = Gate(Sender(p));
            WorldItem item = null;
            if (error == null && (!target.TryGet(out var obj) || !obj.TryGetComponent(out item) || !item.IsSpawned))
                error = "Item is gone";
            if (error == null)
                error = WorldItemRules.CheckPickup(body.Head.position, item.AimPoint, config.PickupDistance + config.PickupLagTolerance, bodyCollider, config.ObstacleLayers)
                        ?? inventory.TryAdd(item.Item.Value, Sender(p));
            var picked = item != null ? item.Item.Value : default;
            if (error == null) item.NetworkObject.Despawn(true); // gone at once: a second request finds nothing
            Finish(p, error, $"Picked up {Name(picked)}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void AttackRpc(RpcParams p = default)
        {
            var side = Sender(p);
            if (Gate(side) != null) return;
            string error = Machine(side).TryAttack(body.ServerNow);
            if (error != null) Debug.Log($"[Bonedead] {side} attack ignored: {error}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void BlockRpc(bool held, RpcParams p = default)
        {
            var side = Sender(p);
            if (Gate(side) == null) Machine(side).SetBlockHeld(held, body.ServerNow);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void ResultRpc(bool ok, string message, RpcParams p = default)
        {
            LastMessage = message;
            LastMessageTime = Time.unscaledTime;
        }

        // ---- Server ----

        void Update()
        {
            if (!IsServer || !IsSpawned) return;
            double now = body.ServerNow;
            leftHand.Tick(now);
            rightHand.Tick(now);
            PublishAction(LeftAction, leftHand, Side.Left);
            PublishAction(RightAction, rightHand, Side.Right);
        }

        void PublishAction(NetworkVariable<HandAction> variable, HandActionMachine hand, Side side)
        {
            if (variable.Value == hand.State) return;
            variable.Value = hand.State;
            Debug.Log($"[Bonedead] {side} hand: {hand.State} ({Name(inventory.Hand(side))}){(hand.HitboxActive ? " hitbox ON" : "")}");
        }

        Side Sender(RpcParams p) => SessionController.Instance.SideOf(p.Receive.SenderClientId);
        HandActionMachine Machine(Side side) => side == Side.Left ? leftHand : rightHand;

        string Gate(Side side)
        {
            if (side == Side.None) return "Not in this session";
            return body.SessionActive ? null : "Waiting for partner";
        }

        // No swapping mid-attack or during Recovery (and no queuing the swap for later).
        string HandBusy(Side side) => Machine(side).IsIdle ? null : "Hand is busy - wait until it is idle";

        void Finish(RpcParams p, string error, string success)
        {
            if (error == null) Publish();
            Debug.Log($"[Bonedead] Inventory: {error ?? success} (from {Sender(p)})");
            ResultRpc(error == null, error ?? success, RpcTarget.Single(p.Receive.SenderClientId, RpcTargetUse.Temp));
        }

        void Publish()
        {
            while (Slots.Count < inventory.Slots.Length) Slots.Add(ItemInstance.None);
            for (int i = 0; i < inventory.Slots.Length; i++) Set(i, inventory.Slots[i]);
        }

        public string SlotName(int slot)
        {
            if (slot == Inventory.LeftWeapon) return "P1 weapon";
            if (slot == Inventory.RightWeapon) return "P2 weapon";
            int n = slot - Inventory.FirstPocket;
            if (n < 0 || n >= 2 * PocketsPerPlayer) return "?";
            return $"{(n < PocketsPerPlayer ? "P1" : "P2")} pocket {n % PocketsPerPlayer + 1}";
        }

        void Set(int index, ItemInstance item)
        {
            if (!Slots[index].Equals(item)) Slots[index] = item;
        }

        ItemInstance NewInstance(ItemDefinition def) => new ItemInstance(nextInstanceId++, def.Id);

        bool SpawnWorldItem(ItemInstance item, Vector3 position, Vector3 velocity)
        {
            var world = Instantiate(worldItemPrefab, position, Quaternion.identity);
            world.Item.Value = item;
            // The body walks through items and never stands on them; they still lie on floors and stairs.
            Physics.IgnoreCollision(world.Shape, bodyCollider);
            try
            {
                world.NetworkObject.Spawn(true);
                world.Body.linearVelocity = velocity;
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                if (world != null) Destroy(world.gameObject);
                return false;
            }
        }

        string Name(ItemInstance item) => item.IsEmpty ? "nothing" : $"{Def(item)?.DisplayName ?? "?"} #{item.Id}";
    }
}
