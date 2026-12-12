using UnityEngine;
using UnityEngine.InputSystem;

namespace Bonedead
{
    /// Local mouse -> pose of this player's own hand (P1 left, P2 right). Never touches the camera.
    /// Sends intents to HandsNetwork; the server confirms. While input is off the hand goes to rest.
    public class HandInputReader : MonoBehaviour
    {
        [SerializeField] HandControlConfig config;
        [SerializeField] LocalInputReader movementInput;

        HandsNetwork boundHands;
        HandPoseSender sender;
        bool demo, autoUse;
        float demoTime;
        // Item use of the local hand: the sword gesture in progress and the shield hold last sent.
        bool gesturing;
        float gestureTravel;
        bool sentBlock;
        uint usedItemId;
        long lastAutoSecond;

        /// Pose of the local hand as the local player drives it (drawn without waiting for the server).
        public Vector2 LocalPose { get; private set; }
        /// True while the local player is actively driving their hand.
        public bool Driving { get; private set; }
        public HandControlConfig Config => config;

        void Awake()
        {
            sender = new HandPoseSender(config);
            // Test aid: "-handDemo" moves the local hand by itself so sync can be checked without a mouse.
            demo = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-handDemo") >= 0;
            // Test aid: "-autoUse" swings an equipped sword every 2 server seconds / keeps a shield raised.
            autoUse = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autoUse") >= 0;
        }

        void Update()
        {
            var hands = HandsNetwork.Instance;
            if (hands != boundHands)
            {
                // New session: fresh sequence numbers, hand at rest.
                boundHands = hands;
                sender.Reset();
                LocalPose = Vector2.zero;
                demoTime = 0f;
                gesturing = sentBlock = false;
                usedItemId = 0;
            }
            if (hands == null || !hands.IsSpawned) { Driving = false; return; }

            var body = SharedBody.Instance;
            bool sessionActive = body != null && body.Hud.Value.SessionActive;
            Driving = sessionActive && (demo || (movementInput.HasControl && Mouse.current != null));

            Vector2 before = LocalPose;
            LocalPose = Driving ? NextPose() : Vector2.zero; // focus loss / Esc / inventory: back to rest
            if (!sessionActive) return; // server ignores poses until both players are in

            var side = SessionController.Instance.LocalSide;
            UseItem(side, (LocalPose - before).magnitude);
            if (sender.ShouldSend(LocalPose, Time.realtimeSinceStartupAsDouble, hands.StateOf(side).Seq, out int seq))
                hands.SubmitPose(LocalPose, seq);
        }

        // The equipped item decides what LMB does. The hand's input is rebuilt whenever its item changes,
        // and dropped (gesture cancelled, shield lowered) whenever the player loses control.
        void UseItem(Side side, float travel)
        {
            var inventory = InventoryNetwork.Instance;
            if (inventory == null) return;
            var item = inventory.HandItem(side);
            var def = inventory.Def(item);
            if (item.Id != usedItemId)
            {
                usedItemId = item.Id;
                gesturing = false;
                SendBlock(inventory, false);
            }

            if (autoUse && def != null)
            {
                if (def.Kind == ItemKind.Shield) SendBlock(inventory, true);
                long second = (long)System.Math.Floor(SharedBody.Instance.ServerNow);
                if (def.Kind == ItemKind.Sword && second % 2 == 0 && second != lastAutoSecond) { lastAutoSecond = second; inventory.RequestAttack(); }
                return;
            }

            bool lmb = Driving && !demo && Mouse.current.leftButton.isPressed;
            if (def == null || !Driving)
            {
                gesturing = false;
                SendBlock(inventory, false);
                return;
            }
            if (def.Kind == ItemKind.Shield) SendBlock(inventory, lmb);
            else if (def.Kind == ItemKind.Sword)
            {
                // Gesture: press LMB, swing the hand, release. Enough travel = one attack.
                if (lmb && !gesturing) { gesturing = true; gestureTravel = 0f; }
                if (gesturing && lmb) gestureTravel += travel;
                if (gesturing && !lmb)
                {
                    gesturing = false;
                    if (gestureTravel >= def.Behaviour.GestureTravel) inventory.RequestAttack();
                }
            }
        }

        void SendBlock(InventoryNetwork inventory, bool held)
        {
            if (held == sentBlock) return;
            sentBlock = held;
            inventory.SetBlockHeld(held);
        }

        Vector2 NextPose()
        {
            if (demo) return DemoPose();
            Vector2 delta = Mouse.current.delta.ReadValue() * config.MouseSensitivity;
            if (config.InvertY) delta.y = -delta.y;
            return HandPoseState.Clamp(LocalPose + delta);
        }

        // Circle for 6 s, then hold a fixed pose: both screens must end up showing the same spot.
        Vector2 DemoPose()
        {
            demoTime += Time.deltaTime;
            if (demoTime > 6f) return new Vector2(0.5f, 0.3f);
            float a = demoTime * 2f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.8f;
        }
    }
}
