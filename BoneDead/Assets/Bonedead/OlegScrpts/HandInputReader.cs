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
        readonly SwipeMeter swipe = new SwipeMeter();
        bool sentBlock;
        uint usedItemId;
        // Test aids: scripted sword swings ("-autoSwipe fast|slow|jitter") and a fixed hand pose ("-holdPose 0.3,0.2").
        string autoSwipe;
        // Test aid: "-autoCast fireball|barrier|heal" selects that spell in the book hand and casts it every 4 server seconds.
        string autoCast;
        float nextAutoSelect;
        Vector2? holdPose;
        double autoSwipeStart = double.NegativeInfinity;
        long lastAutoSecond;

        /// This player's reader (one per process).
        public static HandInputReader Local { get; private set; }
        /// Spell combo being typed: LMB held with a book. W/A/S/D then type the combo instead of walking.
        public bool ComboActive { get; private set; }
        public readonly SpellCombo Combo = new SpellCombo();
        bool autoTyping;
        float nextAutoKey;

        /// Pose of the local hand as the local player drives it (drawn without waiting for the server).
        public Vector2 LocalPose { get; private set; }
        /// True while the local player is actively driving their hand.
        public bool Driving { get; private set; }
        public HandControlConfig Config => config;

        float lastSwordHit = -999f;

        void OnEnable() => GameFeel.Played += OnFeel;
        void OnDisable() => GameFeel.Played -= OnFeel;

        // The server says our own sword hit something: the hand freezes, then stays heavy for a moment.
        void OnFeel(FeelCue cue, Vector3 at, Side side, float strength)
        {
            if (cue != FeelCue.SwordHit || SessionController.Instance == null || side != SessionController.Instance.LocalSide) return;
            lastSwordHit = Time.unscaledTime;
            if (logHitstop) Debug.Log($"[Bonedead] Hitstop on {side} hand: frozen {config.HitFreezeTime:0.##} s, heavy {config.HitHeavyTime:0.##} s");
        }

        static readonly bool logHitstop = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;

        void Awake()
        {
            Local = this;
            sender = new HandPoseSender(config);
            // Test aid: "-handDemo" moves the local hand by itself so sync can be checked without a mouse.
            demo = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-handDemo") >= 0;
            // Test aid: "-autoUse" swings an equipped sword every 2 server seconds / keeps a shield raised.
            var args = System.Environment.GetCommandLineArgs();
            autoUse = System.Array.IndexOf(args, "-autoUse") >= 0;
            int i = System.Array.IndexOf(args, "-autoSwipe");
            if (i >= 0 && i + 1 < args.Length) autoSwipe = args[i + 1].ToLowerInvariant();
            i = System.Array.IndexOf(args, "-autoCast");
            if (i >= 0 && i + 1 < args.Length) autoCast = args[i + 1].ToLowerInvariant();
            i = System.Array.IndexOf(args, "-holdPose");
            if (i >= 0 && i + 1 < args.Length)
            {
                var xy = args[i + 1].Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (xy.Length == 2 && float.TryParse(xy[0], System.Globalization.NumberStyles.Float, inv, out float x)
                                   && float.TryParse(xy[1], System.Globalization.NumberStyles.Float, inv, out float y))
                    holdPose = HandPoseState.Clamp(new Vector2(x, y));
            }
        }

        /// How fast the hand follows the mouse now: low shared HP and a recent shield blow both slow it,
        /// never below MinControlMultiplier while alive.
        public float ControlMultiplier(Side side)
        {
            float health = ChimeraHealth.Instance != null ? config.HealthSpeedCurve.Evaluate(ChimeraHealth.Instance.HealthRatio) : 1f;
            float recoil = HandsNetwork.Instance != null ? HandsNetwork.Instance.RecoilControl(side) : 1f;
            return Mathf.Clamp(health * recoil, config.MinControlMultiplier, 1f);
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
            bool scripted = demo || holdPose.HasValue || autoSwipe != null || autoCast != null;
            Driving = sessionActive && (scripted || (movementInput.HasControl && Mouse.current != null));

            var side = SessionController.Instance.LocalSide;
            if (autoSwipe != null && Driving) TickAutoSwipeClock();
            LocalPose = Driving ? NextPose(side) : Vector2.zero; // focus loss / Esc / inventory: back to rest
            if (!sessionActive) return; // server ignores poses until both players are in

            UseItem(side);
            if (sender.ShouldSend(LocalPose, Time.realtimeSinceStartupAsDouble, hands.StateOf(side).Seq, out int seq))
                hands.SubmitPose(LocalPose, seq);
        }

        // The equipped item decides what LMB does. The hand's input is rebuilt whenever its item changes,
        // and dropped (gesture cancelled, shield lowered) whenever the player loses control.
        void UseItem(Side side)
        {
            var inventory = InventoryNetwork.Instance;
            ComboActive = false; // only a held book keeps it on
            if (inventory == null) return;
            var item = inventory.HandItem(side);
            var def = inventory.Def(item);
            if (item.Id != usedItemId)
            {
                usedItemId = item.Id;
                gesturing = false;
                SendBlock(inventory, false);
            }

            if (autoUse && def != null && def.Kind == ItemKind.Shield)
            {
                SendBlock(inventory, true);
                return;
            }

            bool lmb = Driving && (autoSwipe != null ? AutoSwipeHeld() : !demo && !holdPose.HasValue && Mouse.current.leftButton.isPressed);
            if (def == null || !Driving)
            {
                gesturing = false;
                SendBlock(inventory, false);
                return;
            }
            if (def.Kind == ItemKind.Shield) SendBlock(inventory, lmb);
            else if (def.Kind == ItemKind.Spellbook) UseBook(inventory, side);
            else if (def.Kind == ItemKind.Sword)
            {
                // Gesture: press LMB, swing the hand, release. Speed = fastest stretch of the swing over a fixed window.
                var sword = def.Behaviour;
                if (lmb && !gesturing) { gesturing = true; swipe.Reset(); }
                if (gesturing && lmb) swipe.Add(Time.unscaledTimeAsDouble, LocalPose, sword.SwipeSampleWindow);
                if (gesturing && !lmb)
                {
                    gesturing = false;
                    bool swing = swipe.Distance >= sword.MinSwipeDistance && sword.SwingPower(swipe.PeakSpeed) >= 0f;
                    if (swing) inventory.RequestAttack(swipe.PeakSpeed, swipe.Distance);
                    if (autoSwipe != null) Debug.Log($"[Bonedead] Swipe {autoSwipe}: distance {swipe.Distance:0.00}, speed {swipe.PeakSpeed:0.0} -> {(swing ? "attack sent" : "not a swing")}");
                }
            }
        }

        // Book: RMB picks the next spell. Hold LMB and type the spell's combo (W/A/S/D or arrows): the last key casts
        // (the server checks mana and the hand). Releasing LMB or a wrong key starts the combo over.
        void UseBook(InventoryNetwork inventory, Side side)
        {
            var spells = inventory.BookSpells(side);
            if (spells == null) return;
            if (autoCast != null)
            {
                AutoCast(inventory, side, spells);
                return;
            }
            if (demo || holdPose.HasValue || autoSwipe != null) return;
            if (Mouse.current.rightButton.wasPressedThisFrame) inventory.RequestSelectSpell((inventory.SelectedSpellIndex(side) + 1) % spells.Length);
            var spell = inventory.SelectedSpell(side);
            if (string.IsNullOrEmpty(spell.Combo))
            {
                if (Mouse.current.leftButton.wasPressedThisFrame) inventory.RequestCast();
                return;
            }
            ComboActive = Mouse.current.leftButton.isPressed;
            if (!ComboActive || Combo.Combo != spell.Combo) Combo.Start(spell.Combo);
            // Keys typed while the hand still casts are ignored, not counted as mistakes.
            if (!ComboActive || inventory.ActionOf(side) != HandAction.Idle || ComboKey(Keyboard.current) is not char key) return;
            int before = Combo.Progress;
            bool cast = Combo.Feed(key, Time.unscaledTimeAsDouble);
            var at = SharedBody.Instance.Head.position;
            GameFeel.Play(cast ? FeelCue.ComboDone : Combo.Progress > before ? FeelCue.ComboKey : FeelCue.ComboFail, at, side);
            if (cast) inventory.RequestCast();
        }

        static char? ComboKey(Keyboard k)
        {
            if (k == null) return null;
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) return 'U';
            if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) return 'D';
            if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) return 'L';
            if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) return 'R';
            return null;
        }

        void AutoCast(InventoryNetwork inventory, Side side, SpellConfig[] spells)
        {
            int want = -1;
            for (int i = 0; i < spells.Length; i++)
                if (spells[i].Kind.ToString().ToLowerInvariant().Contains(autoCast)) want = i;
            if (want < 0) return;
            if (inventory.SelectedSpellIndex(side) != want)
            {
                if (Time.unscaledTime < nextAutoSelect) return;
                nextAutoSelect = Time.unscaledTime + 0.5f;
                inventory.RequestSelectSpell(want);
                return;
            }
            // Types the combo through the same SpellCombo as the keyboard, one key per 0.2 s, from every 4th server second.
            var spell = spells[want];
            long second = (long)System.Math.Floor(SharedBody.Instance.ServerNow);
            if (!autoTyping && second % 4 == 0 && second != lastAutoSecond)
            {
                lastAutoSecond = second;
                autoTyping = true;
                Combo.Start(spell.Combo);
                nextAutoKey = Time.unscaledTime + 0.2f;
            }
            ComboActive = autoTyping;
            if (!autoTyping || Time.unscaledTime < nextAutoKey) return;
            nextAutoKey += 0.2f;
            if (spell.Combo.Length == 0 || Combo.Feed(spell.Combo[Combo.Progress], Time.unscaledTimeAsDouble))
            {
                autoTyping = false;
                Debug.Log($"[Bonedead] Combo {spell.Combo} typed for {spell.DisplayName}");
                inventory.RequestCast();
            }
        }

        void SendBlock(InventoryNetwork inventory, bool held)
        {
            if (held == sentBlock) return;
            sentBlock = held;
            inventory.SetBlockHeld(held);
        }

        Vector2 NextPose(Side side)
        {
            if (demo) return DemoPose();
            if (holdPose.HasValue) return holdPose.Value;
            if (autoSwipe != null) return AutoSwipePose();
            Vector2 delta = Mouse.current.delta.ReadValue() * config.MouseSensitivity * ControlMultiplier(side)
                            * config.Hitstop(Time.unscaledTime - lastSwordHit);
            if (config.InvertY) delta.y = -delta.y;
            return HandPoseState.Clamp(LocalPose + delta);
        }

        // Every 3 server seconds: hold "LMB" and move the hand right-to-left across the screen like a mouse would,
        // slowed by the same control multiplier (so low HP gives a slower swing).
        float AutoSwipeDuration => autoSwipe == "fast" ? 0.15f : autoSwipe == "slow" ? 0.9f : 0.4f;
        float AutoSwipeTravel => autoSwipe == "jitter" ? 0.06f : 1.2f;

        // Called before the pose is computed, so a new swing starts from its first pose (no jump inside the gesture).
        void TickAutoSwipeClock()
        {
            double now = SharedBody.Instance.ServerNow;
            long second = (long)System.Math.Floor(now);
            if (second % 3 == 0 && second != lastAutoSecond) { lastAutoSecond = second; autoSwipeStart = now; }
        }

        bool AutoSwipeHeld()
        {
            double now = SharedBody.Instance.ServerNow;
            float duration = AutoSwipeDuration / ControlMultiplier(SessionController.Instance.LocalSide);
            return now - autoSwipeStart <= duration;
        }

        Vector2 AutoSwipePose()
        {
            float duration = AutoSwipeDuration / ControlMultiplier(SessionController.Instance.LocalSide);
            float t = Mathf.Clamp01((float)((SharedBody.Instance.ServerNow - autoSwipeStart) / duration));
            var from = new Vector2(AutoSwipeTravel * 0.5f, 0.2f);
            return Vector2.Lerp(from, new Vector2(-from.x, -0.1f), t);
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
