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
        bool demo;
        float demoTime;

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
            }
            if (hands == null || !hands.IsSpawned) { Driving = false; return; }

            var body = SharedBody.Instance;
            bool sessionActive = body != null && body.Hud.Value.SessionActive;
            Driving = sessionActive && (demo || (Application.isFocused && !movementInput.CursorReleased && Mouse.current != null));

            LocalPose = Driving ? NextPose() : Vector2.zero; // focus loss / Esc / menu: back to rest
            if (!sessionActive) return; // server ignores poses until both players are in

            var side = SessionController.Instance.LocalSide;
            if (sender.ShouldSend(LocalPose, Time.realtimeSinceStartupAsDouble, hands.StateOf(side).Seq, out int seq))
                hands.SubmitPose(LocalPose, seq);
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
