using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// The chimera's shared inventory and what each hand does with its item. Lives on the shared body.
    /// Only the server changes anything; clients send requests (pick up, equip, unequip, drop, use) and
    /// the side is always taken from the real RPC sender (P1 = Left hand, P2 = Right hand).
    /// Over the network go only instance ids + definition ids; sprites and assets are in every build.
    [RequireComponent(typeof(SharedBody))]
    public class InventoryNetwork : NetworkBehaviour
    {
        public const int LeftIndex = 0, RightIndex = 1, BackpackStart = 2;

        public static InventoryNetwork Instance { get; private set; }

        [SerializeField] InventoryConfig config;
        [SerializeField] WorldItem worldItemPrefab;

        /// [0] Left hand, [1] Right hand, [2..] backpack. One list, so a swap arrives as one update.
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
            inventory = new Inventory(config.BackpackSize);
            nextInstanceId = 1;
            leftHand.SetItem(null);
            rightHand.SetItem(null);
            Publish();
            foreach (var point in FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.InstanceID))
                if (point.Item != null) SpawnWorldItem(NewInstance(point.Item), point.transform.position);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
                foreach (var item in new List<WorldItem>(WorldItem.All))
                    if (item.IsSpawned) item.NetworkObject.Despawn(true); // a new session starts from the scene again
            if (Instance == this) Instance = null;
        }

        // ---- Read side (every instance) ----

        public int BackpackSize => Mathf.Max(0, Slots.Count - BackpackStart);
        public ItemInstance BackpackSlot(int i) => Slots[BackpackStart + i];
        public ItemInstance HandItem(Side side) => Slots.Count < BackpackStart ? ItemInstance.None : Slots[side == Side.Left ? LeftIndex : RightIndex];
        public ItemDefinition Def(ItemInstance item) => config.Find(item.Def);
        public ItemDefinition HandDef(Side side) => Def(HandItem(side));
        public HandAction ActionOf(Side side) => side == Side.Left ? LeftAction.Value : RightAction.Value;

        /// The item the shared view aims at (closest to the view direction inside the cone and range).
        public WorldItem FindAimTarget()
        {
            Vector3 head = body.Head.position, forward = body.Head.forward;
            WorldItem best = null;
            float bestAngle = config.AimConeAngle;
            foreach (var item in WorldItem.All)
            {
                Vector3 to = item.transform.position - head;
                if (to.magnitude > config.PickupDistance) continue;
                float angle = Vector3.Angle(forward, to);
                if (angle > bestAngle || WorldItemRules.CheckPickup(head, item.transform.position, config.PickupDistance, bodyCollider) != null) continue;
                bestAngle = angle;
                best = item;
            }
            return best;
        }

        // ---- Requests (client -> server) ----

        public void RequestEquip(int slot, uint expectedId) => EquipRpc(slot, expectedId);
        public void RequestUnequip(uint expectedId) => UnequipRpc(expectedId);
        public void RequestDrop(int slot, uint expectedId) => DropRpc(slot, expectedId);
        public void RequestPickup(WorldItem item)
        {
            if (item != null && item.IsSpawned) PickupRpc(item.NetworkObject); // on the host it may already be gone
        }
        public void RequestAttack() => AttackRpc();
        public void SetBlockHeld(bool held) => BlockRpc(held);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void EquipRpc(int slot, uint expectedId, RpcParams p = default)
        {
            var side = Sender(p);
            string error = Gate(side) ?? HandBusy(side) ?? inventory.Equip(side, slot, expectedId);
            if (error == null) Machine(side).SetItem(Def(inventory.Hand(side)));
            Finish(p, error, $"{side} hand equipped {Name(inventory.Hand(side))}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void UnequipRpc(uint expectedId, RpcParams p = default)
        {
            var side = Sender(p);
            var held = side == Side.None ? ItemInstance.None : inventory.Hand(side);
            string error = Gate(side) ?? HandBusy(side) ?? inventory.Unequip(side, expectedId);
            if (error == null) Machine(side).SetItem(null);
            Finish(p, error, $"{side} hand unequipped {Name(held)}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void DropRpc(int slot, uint expectedId, RpcParams p = default)
        {
            string error = Gate(Sender(p)) ?? inventory.CheckSlot(slot, expectedId);
            ItemInstance item = error == null ? inventory.Backpack[slot] : default;
            if (error == null)
            {
                if (!WorldItemRules.TryFindDropSpot(body.Head.position, transform.position, transform.forward, config.DropDistance, 1f, out var spot, bodyCollider))
                    error = "No room to drop here";
                else if (!SpawnWorldItem(item, spot))
                    error = "Could not drop";
                else
                    inventory.Remove(slot); // only after the world item exists: never lost, never doubled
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
                error = WorldItemRules.CheckPickup(body.Head.position, item.transform.position, config.PickupDistance + 0.3f, bodyCollider) // +0.3: client view lags a little
                        ?? inventory.TryAdd(item.Item.Value);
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
            int size = BackpackStart + inventory.Backpack.Length;
            while (Slots.Count < size) Slots.Add(ItemInstance.None);
            Set(LeftIndex, inventory.Left);
            Set(RightIndex, inventory.Right);
            for (int i = 0; i < inventory.Backpack.Length; i++) Set(BackpackStart + i, inventory.Backpack[i]);
        }

        void Set(int index, ItemInstance item)
        {
            if (!Slots[index].Equals(item)) Slots[index] = item;
        }

        ItemInstance NewInstance(ItemDefinition def) => new ItemInstance(nextInstanceId++, def.Id);

        bool SpawnWorldItem(ItemInstance item, Vector3 position)
        {
            var world = Instantiate(worldItemPrefab, position, Quaternion.identity);
            world.Item.Value = item;
            try
            {
                world.NetworkObject.Spawn(true);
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
