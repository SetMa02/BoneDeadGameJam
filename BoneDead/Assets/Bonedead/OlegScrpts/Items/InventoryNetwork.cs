using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// The chimera's shared inventory and what each hand does with its item. Lives on the shared body.
    /// Only the server changes anything; clients send requests (pick up, move/swap, drop, use) and
    /// the side is always taken from the real RPC sender (P1 = Left hand, P2 = Right hand).
    /// Slots: [0] P1 weapon, [1] P2 weapon, [2..5] P1 and P2 pockets, then the shared grid cells row by row (see Inventory).
    /// Over the network go only instance ids + definition ids; sprites and assets are in every build.
    [RequireComponent(typeof(SharedBody))]
    public partial class InventoryNetwork : NetworkBehaviour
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
        /// 0..1 strength of each hand's current swing (drawn: a harder swing goes further).
        public readonly NetworkVariable<float> LeftSwing = new NetworkVariable<float>();
        public readonly NetworkVariable<float> RightSwing = new NetworkVariable<float>();

        SharedBody body;
        Collider bodyCollider; // the head sits inside it: never counts as "in the way"
        Inventory inventory;
        readonly HandActionMachine leftHand = new HandActionMachine(), rightHand = new HandActionMachine();
        uint nextInstanceId;
        int leftStrikesDone, rightStrikesDone;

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
            inventory = new Inventory(config.GridColumns * config.GridRows);
            nextInstanceId = 1;
            leftHand.SetItem(null);
            rightHand.SetItem(null);
            Publish();
            foreach (var point in FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.InstanceID))
                if (point.Item != null) SpawnWorldItem(NewInstance(point.Item), point.transform.position, Vector3.zero);
            GiveStartItems();
        }

        // Test aid (host): "-startItems HealthPotion,ManaPotion" puts these straight into the inventory;
        // "Spellbook@Left" straight into that hand.
        void GiveStartItems()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-startItems");
            if (i < 0 || i + 1 >= args.Length) return;
            foreach (var entry in args[i + 1].Split(','))
            {
                var parts = entry.Split('@');
                string name = parts[0];
                var def = System.Array.Find(config.Items, d => d != null && d.name == name);
                var side = Side.None;
                int hand = parts.Length == 2 && System.Enum.TryParse(parts[1], out side) && side != Side.None ? Inventory.WeaponSlot(side) : -1;
                string error = def == null ? "unknown item"
                    : hand < 0 ? inventory.TryAdd(NewInstance(def))
                    : !inventory.Slots[hand].IsEmpty ? "that hand is full"
                    : null;
                if (def != null && hand >= 0 && error == null)
                {
                    inventory.Slots[hand] = NewInstance(def);
                    Machine(side).SetItem(def); // the hand knows what it holds, as after a normal equip
                }
                Debug.Log($"[Bonedead] Start item {name}: {error ?? "in the inventory"}");
            }
            Publish();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
                foreach (var item in new List<WorldItem>(WorldItem.All))
                    if (item.IsSpawned) item.NetworkObject.Despawn(true); // a new session starts from the scene again
            if (Instance == this) Instance = null;
        }

        // ---- Read side (every instance) ----

        public int CellCount => Mathf.Max(0, Slots.Count - Inventory.FirstCell);
        public int GridColumns => Mathf.Max(1, config.GridColumns);
        public ItemInstance SlotItem(int slot) => slot >= 0 && slot < Slots.Count ? Slots[slot] : ItemInstance.None;
        public ItemInstance HandItem(Side side) => side == Side.None ? ItemInstance.None : SlotItem(Inventory.WeaponSlot(side));
        public bool CanEquip(ItemInstance item) => Def(item) is ItemDefinition d && d.Equippable;
        public ItemDefinition Def(ItemInstance item) => config.Find(item.Def);
        public ItemDefinition HandDef(Side side) => Def(HandItem(side));
        public HandAction ActionOf(Side side) => side == Side.Left ? LeftAction.Value : RightAction.Value;
        public float SwingPowerOf(Side side) => side == Side.Left ? LeftSwing.Value : RightSwing.Value;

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

        /// Key 1/2: swap pocket `n` with the local player's hand (a potion moved in is drunk as usual).
        public void RequestQuickSwap(Side side, int n)
        {
            int pocket = Inventory.Pocket(side, n), hand = Inventory.WeaponSlot(side);
            if (Inventory.QuickSwap(side, n, SlotItem(pocket), SlotItem(hand), out int from, out int to))
                RequestMove(from, to, SlotItem(from).Id, SlotItem(to).Id);
        }
        public void RequestPickup(WorldItem item)
        {
            if (item != null && item.IsSpawned) PickupRpc(item.NetworkObject); // on the host it may already be gone
        }
        /// A sword swing as the player's own hand measured it; the server re-checks it and picks the damage.
        public void RequestAttack(float swipeSpeed, float swipeDistance) => AttackRpc(swipeSpeed, swipeDistance);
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
                        ?? inventory.TryAdd(item.Item.Value);
            var picked = item != null ? item.Item.Value : default;
            if (error == null)
            {
                FeelNetwork.Send(FeelCue.Pickup, item.transform.position, Sender(p));
                item.NetworkObject.Despawn(true); // gone at once: a second request finds nothing
            }
            Finish(p, error, $"Picked up {Name(picked)}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void AttackRpc(float swipeSpeed, float swipeDistance, RpcParams p = default)
        {
            var side = Sender(p);
            if (Gate(side) != null) return;
            var hand = Machine(side);
            var sword = hand.Item != null && hand.Item.Kind == ItemKind.Sword ? hand.Item.Behaviour : null;
            string error = sword == null ? "No sword in this hand" : HandsOverlay.Instance == null ? "No hands" : null;
            float speed = 0f, power = -1f;
            if (error == null)
            {
                // Never trust the client's number alone: cap it by how fast the poses we received actually moved.
                float window = Mathf.Max(sword.SwipeSampleWindow, 2f / HandsOverlay.Instance.Config.SendRate);
                float seen = HandsNetwork.Instance.ReceivedSwipePeak(side, body.ServerNow - MaxSwipeAge, window);
                speed = float.IsNaN(swipeSpeed) ? 0f : Mathf.Clamp(swipeSpeed, 0f, seen * sword.ServerSpeedTolerance);
                power = sword.SwingPower(speed);
                if (float.IsNaN(swipeDistance) || swipeDistance < sword.MinSwipeDistance) error = "Swing too short";
                else if (power < 0f) error = $"Swing too slow ({speed:0.0})";
            }
            // Low shared HP: the same swing does less (the hands are already slower: HealthSpeedCurve).
            float weakness = ChimeraHealth.Instance != null ? GameFeel.Config.HealthDamageCurve.Evaluate(ChimeraHealth.Instance.HealthRatio) : 1f;
            if (error == null) error = hand.TryAttack(body.ServerNow, power, sword.DamageFor(power) * weakness);
            if (error != null) { Debug.Log($"[Bonedead] {side} attack ignored: {error}"); return; }
            (side == Side.Left ? LeftSwing : RightSwing).Value = power;
            Debug.Log($"[Bonedead] {side} swing: speed {swipeSpeed:0.0} (accepted {speed:0.0}), power {power:0.00}, damage {hand.Damage:0.#} (HP x{weakness:0.00})");
        }

        const double MaxSwipeAge = 1.5; // a swing is the last moment of a gesture; older poses do not count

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
            TickChannel(leftHand, Side.Left, Time.deltaTime);
            TickChannel(rightHand, Side.Right, Time.deltaTime);
            AutoDrink(leftHand, Side.Left, now);
            AutoDrink(rightHand, Side.Right, now);
            ResolveStrikes(leftHand, ref leftStrikesDone, Side.Left);
            ResolveStrikes(rightHand, ref rightStrikesDone, Side.Right);
            PublishAction(LeftAction, leftHand, Side.Left);
            PublishAction(RightAction, rightHand, Side.Right);
        }

        // Exactly one hit check per swing, even if a long frame skipped the Strike phase.
        void ResolveStrikes(HandActionMachine hand, ref int done, Side side)
        {
            if (hand.StrikeCount == done) return;
            done = hand.StrikeCount;
            if (hand.Spell != null)
            {
                CastSpell(hand, side);
                return;
            }
            if (hand.Item != null && hand.Item.IsPotion)
            {
                FinishDrink(hand, side);
                return;
            }
            var sword = hand.Item != null ? hand.Item.Behaviour : null;
            if (sword == null) return;

            Vector3 head = body.Head.position, forward = Vector3.ProjectOnPlane(body.Head.forward, Vector3.up);
            Enemy target = null;
            float best = float.MaxValue;
            foreach (var enemy in Enemy.All)
            {
                if (!enemy.Alive) continue;
                Vector3 aim = enemy.AimPoint(head), to = aim - head;
                float distance = to.magnitude;
                if (distance > sword.Reach || distance >= best) continue;
                if (Vector3.Angle(forward, Vector3.ProjectOnPlane(to, Vector3.up)) > sword.ConeAngle) continue;
                if (ZombieAttack.Reach(head, aim, sword.Reach, config.ObstacleLayers, bodyCollider, enemy.Body) != null) continue;
                best = distance;
                target = enemy;
            }
            if (target != null && target.ParriesSword($"{side} sword"))
                FeelNetwork.Send(FeelCue.ShieldBlock, target.HitPoint, side); // clang and sparks at the blade, no hitstop
            else if (target != null)
            {
                target.TakeDamage(hand.Damage, $"{side} sword (power {hand.Power:0.00})");
                FeelNetwork.Send(FeelCue.SwordHit, target.HitPoint, side, hand.Power);
            }
            else Debug.Log($"[Bonedead] {side} sword hit nothing");
        }

        /// Server: is a blow from `attackFrom` stopped by a raised shield? The shield's blocking area is its
        /// picture on screen (with the recoil offset), not just "LMB held". A block throws that hand back.
        public bool TryBlock(Vector3 attackFrom, out Side blockedBy)
        {
            blockedBy = Side.None;
            var overlay = HandsOverlay.Instance;
            var hands = HandsNetwork.Instance;
            if (overlay == null || hands == null) return false;
            Vector3 head = body.Head.position;
            var view = Quaternion.Euler(0f, body.Head.eulerAngles.y, 0f);
            foreach (var side in new[] { Side.Left, Side.Right })
            {
                var hand = Machine(side);
                if (!hand.Blocking || hand.Item == null) continue;
                var shield = hand.Item.Behaviour;
                float aspect = overlay.ReferenceAspect;
                if (!overlay.ItemOnScreen(side, hands.ServerEffectivePose(side), HandAction.Block, aspect, out var viewport, out float radius)) continue;
                if (!ShieldGuard.Blocks(head, view, attackFrom, viewport, radius * shield.BlockAreaScale, body.Config.CameraFOV, aspect))
                {
                    Vector3 local = Quaternion.Inverse(view) * (attackFrom - head);
                    float tan = Mathf.Tan(body.Config.CameraFOV * 0.5f * Mathf.Deg2Rad);
                    Debug.Log($"[Bonedead] {side} shield raised but missed: shield at viewport ({viewport.x:0.00}, {viewport.y:0.00}) r {radius * shield.BlockAreaScale:0.00}, " +
                              $"blow from viewport ({0.5f + local.x / (local.z * tan * aspect) / 2f:0.00}, {0.5f + local.y / (local.z * tan) / 2f:0.00})");
                    continue;
                }
                hands.ApplyRecoil(side, HandRecoil.PushFor(ShieldGuard.ViewOffset(head, view, attackFrom), shield), hand.Item.Id);
                FeelNetwork.Send(FeelCue.ShieldBlock, attackFrom, side);
                blockedBy = side;
                return true;
            }
            return false;
        }

        // A potion in a hand is drunk by itself as soon as it would help (full HP / mana: it waits in the hand).
        void AutoDrink(HandActionMachine hand, Side side, double now)
        {
            var health = ChimeraHealth.Instance;
            if (hand.Item == null || !hand.Item.IsPotion || !hand.IsIdle || health == null) return;
            if (!HandActionMachine.PotionWanted(hand.Item.Kind, health.Health.Value, health.MaxHealth, health.Mana.Value, health.MaxMana)) return;
            if (hand.TryDrink(now) != null) return;
            Debug.Log($"[Bonedead] {side} drinks {Name(inventory.Hand(side))}");
            FeelNetwork.Send(FeelCue.PotionDrink, body.Head.position, side);
        }

        // The drink is done: restore, and the empty bottle is gone from the hand.
        void FinishDrink(HandActionMachine hand, Side side)
        {
            var health = ChimeraHealth.Instance;
            var potion = hand.Item;
            string drunk = Name(inventory.Hand(side));
            if (potion.Kind == ItemKind.HealthPotion) health?.Heal(potion.Behaviour.RestoreAmount, false);
            else health?.RestoreMana(potion.Behaviour.RestoreAmount);
            inventory.Remove(Inventory.WeaponSlot(side));
            hand.SetItem(null);
            Publish();
            Debug.Log($"[Bonedead] {side} drank {drunk}: +{potion.Behaviour.RestoreAmount:0} {(potion.Kind == ItemKind.HealthPotion ? "HP" : "mana")} -> HP {health?.Health.Value:0.#}, mana {health?.Mana.Value:0.#}");
        }

        void PublishAction(NetworkVariable<HandAction> variable, HandActionMachine hand, Side side)
        {
            if (variable.Value == hand.State) return;
            if (variable.Value == HandAction.Strike && hand.Spell != null && hand.Spell.Kind == SpellKind.Heal)
                Debug.Log($"[Bonedead] {side} Heal channel over: HP {ChimeraHealth.Instance?.Health.Value:0.#}");
            variable.Value = hand.State;
            Debug.Log($"[Bonedead] {side} hand: {hand.State} ({Name(inventory.Hand(side))}){(hand.HitboxActive && hand.Spell == null ? " hitbox ON" : "")}");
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
            Debug.Log($"[Bonedead] Inventory: {error ?? success} (from {Sender(p)})"); // shared by item use (casts) too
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
            if (Inventory.IsPocket(slot))
                return $"{(Inventory.PocketOwner(slot) == Side.Left ? "P1" : "P2")} pocket {(slot - Inventory.FirstPocket) % Inventory.PocketsPerPlayer + 1}";
            int n = slot - Inventory.FirstCell;
            if (n < 0 || n >= CellCount) return "?";
            return $"cell {n / GridColumns + 1}-{n % GridColumns + 1}";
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
