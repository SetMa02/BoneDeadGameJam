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
        StepDirection sentStepHeld;
        StepDirection? autoStep;
        StepDirection autoHold;
        long lastAutoSecond;
        bool autoPickup, autoInventoryOpen, autoTurn, autoInventoryToggle;
        long lastPickupSecond;
        float nextToggleTime;
        string autoQuick = ""; // test aid: pocket keys to press, one per 1.5 s
        float nextQuickTime;
        bool waitForRelease;     // after Esc / focus loss: movement keys must be pressed again
        bool waitForMouseRelease; // after the inventory closes: the click used in the UI never attacks

        /// Escape releases the cursor for the UI; while released all input is neutral.
        public bool CursorReleased { get; private set; }
        /// Tab: this PC's inventory window (never opens on the partner's PC). Steps and turning keep
        /// working while it is open; only the mouse is taken by the window.
        public bool InventoryOpen { get; private set; }
        /// True while this player's mouse drives their hand and item (sword gesture, shield).
        public bool HasControl { get; private set; }
        bool comboKeysHeld;

        void Awake()
        {
            // Test aid: "-autoStep W" or "-autoStep S" presses that key once per server second, no focus
            // needed, so two windows on one PC can press together.
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-autoStep");
            if (i >= 0 && i + 1 < args.Length)
                autoStep = args[i + 1].ToUpperInvariant() == "S" ? StepDirection.Backward : StepDirection.Forward;
            // Test aid: "-autoHold W" or "-autoHold S" keeps that key held (simple walk), no focus needed.
            i = System.Array.IndexOf(args, "-autoHold");
            if (i >= 0 && i + 1 < args.Length)
                autoHold = args[i + 1].ToUpperInvariant() == "S" ? StepDirection.Backward : StepDirection.Forward;
            // Test aids: "-autoPickup" presses E once per server second; "-invOpen" opens the inventory window.
            autoPickup = System.Array.IndexOf(args, "-autoPickup") >= 0;
            autoInventoryOpen = System.Array.IndexOf(args, "-invOpen") >= 0;
            // "-autoTurn" keeps this player's turn key held; "-invToggle" opens/closes the window every 1.5 s.
            autoTurn = System.Array.IndexOf(args, "-autoTurn") >= 0;
            autoInventoryToggle = System.Array.IndexOf(args, "-invToggle") >= 0;
            // "-autoQuick 121" presses pocket keys 1, 2, 1: the first 8 s into the session, then 1.5 s apart.
            i = System.Array.IndexOf(args, "-autoQuick");
            if (i >= 0 && i + 1 < args.Length) autoQuick = args[i + 1];
        }

        public void SetInventoryOpen(bool open)
        {
            if (open == InventoryOpen) return;
            InventoryOpen = open;
            if (!open) waitForMouseRelease = true; // held keys (W/S/turn) are NOT touched: movement never paused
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
                sentStepHeld = StepDirection.None;
                CursorReleased = false;
                InventoryOpen = autoInventoryOpen;
                waitForRelease = waitForMouseRelease = false;
            }

            var keyboard = Keyboard.current;
            bool inSession = body != null && body.IsSpawned;
            // Dead: no walking, no hands, cursor free for the death screen's buttons; keys held through it do not resume.
            bool dead = inSession && ChimeraHealth.Instance != null && ChimeraHealth.Instance.Dead;
            if (dead) waitForRelease = waitForMouseRelease = true;
            if (!inSession || dead) InventoryOpen = false;
            if (inSession && !dead && keyboard != null && Application.isFocused)
            {
                if (keyboard.tabKey.wasPressedThisFrame) SetInventoryOpen(!InventoryOpen);
                else if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (InventoryOpen) SetInventoryOpen(false); // Esc closes the window first
                    else { CursorReleased = !CursorReleased; if (!CursorReleased) waitForRelease = waitForMouseRelease = true; }
                }
            }
            ApplyCursor(inSession && !dead && !CursorReleased && !InventoryOpen);

            if (inSession && autoInventoryToggle && Time.realtimeSinceStartup >= nextToggleTime)
            {
                nextToggleTime = Time.realtimeSinceStartup + 1.5f;
                SetInventoryOpen(!InventoryOpen);
                Debug.Log($"[Bonedead] Inventory window {(InventoryOpen ? "opened" : "closed")}");
            }

            var inventory = InventoryNetwork.Instance;
            if (inSession && autoPickup && inventory != null)
            {
                long second = (long)System.Math.Floor(body.ServerNow);
                if (second != lastPickupSecond && inventory.FindAimTarget() is WorldItem target)
                {
                    lastPickupSecond = second;
                    inventory.RequestPickup(target);
                    inventory.RequestPickup(target); // twice on purpose: the second must find the item gone
                }
            }

            // Keys 1-2: own pocket <-> own hand (quick weapon change, drink a potion).
            var side = SessionController.Instance != null ? SessionController.Instance.LocalSide : Side.None;
            if (inSession && inventory != null && side != Side.None)
            {
                bool keys = keyboard != null && Application.isFocused && !CursorReleased;
                int pocket = !keys ? -1 : keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame ? 0
                           : keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame ? 1 : -1;
                if (autoQuick.Length > 0 && Time.realtimeSinceStartup >= nextQuickTime)
                {
                    if (nextQuickTime > 0f) { pocket = autoQuick[0] - '1'; autoQuick = autoQuick.Substring(1); }
                    nextQuickTime = Time.realtimeSinceStartup + (nextQuickTime > 0f ? 1.5f : 8f); // first press after 8 s
                }
                if (pocket >= 0 && pocket < Inventory.PocketsPerPlayer) inventory.RequestQuickSwap(side, pocket);
            }

            // Movement: the inventory window does not matter here (it only takes the mouse).
            // Test aids (-autoHold/-autoStep) skip only the focus check, so they go through this same gate.
            bool testKeys = autoHold != StepDirection.None || autoStep.HasValue || autoTurn;
            bool canMove = inSession && !dead && keyboard != null && (Application.isFocused || testKeys) && !CursorReleased;
            // After Esc / focus loss: nothing resumes from a key that stayed down.
            if (canMove && waitForRelease)
                waitForRelease = !testKeys && MovementKeyHeld(keyboard);
            canMove &= !waitForRelease;

            // Hand and item use: not while the window is open, and not from the click that closed it.
            if (waitForMouseRelease)
                waitForMouseRelease = Mouse.current != null && Mouse.current.leftButton.isPressed;
            HasControl = canMove && !InventoryOpen && !waitForMouseRelease;

            if (canMove && autoTurn) SendTurnHeld(true);
            if (canMove && autoHold != StepDirection.None)
            {
                SendStepHeld(autoHold);
                return;
            }
            if (canMove && autoStep.HasValue)
            {
                long second = (long)System.Math.Floor(body.ServerNow);
                if (second != lastAutoSecond) { lastAutoSecond = second; body.SubmitStep(autoStep.Value, ++seq); }
                return;
            }
            if (canMove && autoTurn) return;

            if (!canMove)
            {
                SendTurnHeld(false);
                SendStepHeld(StepDirection.None);
                return;
            }

            // Typing a spell combo takes W/A/S/D; keys still down when it ends do not start a walk.
            if (HandInputReader.Local != null && HandInputReader.Local.ComboActive || comboKeysHeld)
            {
                comboKeysHeld = HandInputReader.Local != null && HandInputReader.Local.ComboActive || MovementKeyHeld(keyboard);
                SendTurnHeld(false);
                SendStepHeld(StepDirection.None);
                return;
            }

            // E closes a tutorial picture first (nothing is picked up while one is up); otherwise it picks up.
            if (keyboard.eKey.wasPressedThisFrame)
            {
                if (TutorialTrigger.Current != null) TutorialTrigger.Current.Close(Time.unscaledTime);
                else if (!InventoryOpen && inventory != null && inventory.FindAimTarget() is WorldItem aimed)
                    inventory.RequestPickup(aimed);
            }

            ReadSteps(keyboard, body);
            // Simple walk uses the held key (W or S alone; both or none = nothing held).
            bool w = keyboard.wKey.isPressed, s = keyboard.sKey.isPressed;
            SendStepHeld(w == s ? StepDirection.None : w ? StepDirection.Forward : StepDirection.Backward);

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
            if (autoTurn) Debug.Log($"[Bonedead] Turn key sent: {(held ? "held" : "released")}");
            if (boundBody != null && boundBody.IsSpawned) boundBody.SubmitTurnHeld(held, ++seq);
        }

        void SendStepHeld(StepDirection held)
        {
            if (held == sentStepHeld) return;
            sentStepHeld = held;
            if (boundBody != null && boundBody.IsSpawned) boundBody.SubmitStepHeld(held, ++seq);
        }

        static bool MovementKeyHeld(Keyboard keyboard) =>
            keyboard.wKey.isPressed || keyboard.sKey.isPressed || keyboard.aKey.isPressed || keyboard.dKey.isPressed;

        void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus) { waitForRelease = waitForMouseRelease = true; return; }
            SendTurnHeld(false);
            SendStepHeld(StepDirection.None);
        }

        static void ApplyCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
