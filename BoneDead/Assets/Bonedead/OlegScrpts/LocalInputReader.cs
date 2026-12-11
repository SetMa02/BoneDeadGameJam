using UnityEngine;
using UnityEngine.InputSystem;

namespace Bonedead
{
    /// Reads this PC's keyboard and sends intents to the shared body. Never moves anything itself:
    /// the host's own input takes the same RPC path as the client's.
    public class LocalInputReader : MonoBehaviour
    {
        SharedBody boundBody;
        int seq;
        bool sentTurnHeld;
        StepDirection? autoStep;
        long lastAutoSecond;

        /// Escape releases the cursor for the UI; while released all input is neutral.
        public bool CursorReleased { get; private set; }

        void Awake()
        {
            // Test aid: "-autoStep W" or "-autoStep S" presses that key once per server second, no focus
            // needed, so two windows on one PC can press together.
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-autoStep");
            if (i >= 0 && i + 1 < args.Length)
                autoStep = args[i + 1].ToUpperInvariant() == "S" ? StepDirection.Backward : StepDirection.Forward;
        }

        void Update()
        {
            var body = SharedBody.Instance;
            if (body != boundBody)
            {
                // New session: fresh sequence numbers and no held keys.
                boundBody = body;
                seq = 0;
                sentTurnHeld = false;
                CursorReleased = false;
            }

            var keyboard = Keyboard.current;
            bool inSession = body != null && body.IsSpawned;
            if (inSession && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                CursorReleased = !CursorReleased;
            ApplyCursor(inSession && !CursorReleased);

            if (inSession && autoStep.HasValue)
            {
                long second = (long)System.Math.Floor(body.ServerNow);
                if (second != lastAutoSecond) { lastAutoSecond = second; body.SubmitStep(autoStep.Value, ++seq); }
                return;
            }

            bool canControl = inSession && keyboard != null && Application.isFocused && !CursorReleased;
            if (!canControl)
            {
                SendTurnHeld(false);
                return;
            }

            ReadSteps(keyboard, body);

            // P1 (Left half) owns A = turn left, P2 (Right half) owns D = turn right. The other key does nothing.
            var turnKey = SessionController.Instance.LocalSide == Side.Left ? keyboard.aKey : keyboard.dKey;
            SendTurnHeld(turnKey.isPressed);
        }

        void ReadSteps(Keyboard keyboard, SharedBody body)
        {
            // Both W and S down on one keyboard is neutral: no random pick, no contradicting pair.
            if (keyboard.wKey.isPressed && keyboard.sKey.isPressed) return;
            if (keyboard.wKey.wasPressedThisFrame) body.SubmitStep(StepDirection.Forward, ++seq);
            else if (keyboard.sKey.wasPressedThisFrame) body.SubmitStep(StepDirection.Backward, ++seq);
        }

        void SendTurnHeld(bool held)
        {
            if (held == sentTurnHeld) return;
            sentTurnHeld = held;
            if (boundBody != null && boundBody.IsSpawned) boundBody.SubmitTurnHeld(held, ++seq);
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SendTurnHeld(false);
        }

        static void ApplyCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
