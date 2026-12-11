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

        /// Escape releases the cursor for the UI; while released all input is neutral.
        public bool CursorReleased { get; private set; }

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
