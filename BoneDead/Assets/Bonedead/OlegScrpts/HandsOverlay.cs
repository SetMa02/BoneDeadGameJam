using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Draws both first-person hands locally on every PC from the shared hand states (PNG never goes
    /// over the network). Own hand: local input, drawn immediately. Partner's hand: server-confirmed
    /// poses, snapshot-interpolated on the server timeline. Shown only while a session body exists.
    /// Lives on HandsCanvas (Screen Space Overlay + Canvas Scaler); tweak the fields in the Inspector.
    public class HandsOverlay : MonoBehaviour
    {
        public static HandsOverlay Instance { get; private set; }
        const float ReferenceHeight = 1080f; // Canvas Scaler matches height: the canvas is always 1080 tall
        [SerializeField] GameObject handsRoot;
        [SerializeField] Image leftImage;
        [SerializeField] Image rightImage;
        [SerializeField] HandInputReader input;
        [Tooltip("Child images of the hands showing the equipped item (sprites come from the ItemDefinition).")]
        [SerializeField] Image leftItemImage;
        [SerializeField] Image rightItemImage;

        [Header("Left hand (bottom-left corner, P1)")]
        public Sprite LeftHandSprite;
        [Tooltip("Height in reference pixels (Canvas Scaler 1920x1080). Width follows the image aspect.")]
        [Min(1f)] public float LeftHeight = 460f;
        [Tooltip("Rest position. X: distance from the left screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 LeftOffset = new Vector2(80f, -40f);
        [Tooltip("Rest rotation in degrees (positive = counter-clockwise).")]
        public float LeftRotation;

        [Header("Right hand (bottom-right corner, P2)")]
        public Sprite RightHandSprite;
        [Tooltip("Easter egg (left holds 6, right holds 7): both hands switch to these empty hands and pump up and down.")]
        public Sprite LeftEmptyHand, RightEmptyHand;
        [Tooltip("Six seven: how high each hand pumps (px at 1080) and how many pumps a second.")]
        public float SixSevenLift = 70f, SixSevenRate = 2.6f;
        [Tooltip("Drinking a potion held in the hand picture: the hand comes this far toward the mouth (px, x toward the centre) and tips this many degrees.")]
        public Vector2 DrinkReach = new Vector2(150f, 120f);
        public float DrinkTilt = 28f;
        [Min(1f)] public float RightHeight = 460f;
        [Tooltip("Rest position. X: distance from the right screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 RightOffset = new Vector2(80f, -40f);
        public float RightRotation;

        [Header("Equipped item (over each hand)")]
        [Tooltip("Height of the item picture in reference pixels. Width follows the image aspect.")]
        [Min(1f)] public float ItemHeight = 420f;
        [Tooltip("Item position relative to the top-center of the hand image (X toward the screen center; mirrored for the right hand).")]
        public Vector2 ItemOffset = new Vector2(110f, -300f);

        [Header("Healing")]
        [Tooltip("Green motes rising over the screen while Heal is channelled or a health potion is drunk: how many a second, colour.")]
        public float HealMotesPerSecond = 70f;
        public Color HealMoteColor = new Color(0.35f, 1f, 0.45f, 0.9f);
        [Header("Spells over a held book")]
        [Tooltip("The book's spells in a row above the book while it is held: the selected one bright and bigger, the rest dim. " +
                 "Lift: px above the top of the book. Names (for spells without an icon) use UiStyle's font.")]
        public float SpellsLift = 14f;
        [Tooltip("Height of a spell's icon (SpellConfig > Icon); a spell without one shows its name instead.")]
        public float SpellsIconSize = 90f;
        public int SpellsFontSize = 26;
        public float SpellsGap = 14f;
        public float SpellsSelectedScale = 1.3f;
        public Color SpellsIdleColor = new Color(1f, 1f, 1f, 0.6f);
        [Tooltip("The selected spell when there is not enough mana for it.")]
        public Color SpellsNoManaColor = new Color(0.55f, 0.45f, 0.5f, 0.8f);

        public HandControlConfig Config => input.Config;
        public float ReferenceAspect => input.Config.ReferenceAspect;

        HandsNetwork boundHands;
        PoseInterpolator leftSamples, rightSamples;
        HandFx fx;
        // The item picture eases toward its pose (a strike sweeps instead of snapping); last action seen per hand.
        struct ItemMotion { public float Angle, Scale; public HandAction Action; public Sprite Sprite; }
        ItemMotion leftMotion, rightMotion;

        void Awake()
        {
            Instance = this;
            double holdGap = 2.0 / input.Config.SendRate;
            leftSamples = new PoseInterpolator(holdGap);
            rightSamples = new PoseInterpolator(holdGap);
            ApplyLayout();
            fx = new GameObject("HandFx", typeof(RectTransform)).AddComponent<HandFx>();
            fx.raycastTarget = false;
            var fxRect = fx.rectTransform;
            fxRect.SetParent(handsRoot.transform, false);
            fxRect.anchorMin = Vector2.zero;
            fxRect.anchorMax = Vector2.one;
            fxRect.offsetMin = fxRect.offsetMax = Vector2.zero;
            fxRect.SetAsLastSibling(); // over hands and items
            handsRoot.SetActive(false); // hidden in the connection menu
        }

        void LateUpdate()
        {
            var hands = HandsNetwork.Instance;
            bool inSession = hands != null && hands.IsSpawned;
            if (handsRoot.activeSelf != inSession) handsRoot.SetActive(inSession);
            Bind(hands);
            if (!inSession) return;

            var rig = SharedCameraRig.Instance;
            ((RectTransform)handsRoot.transform).anchoredPosition = rig != null ? rig.HandsOffset : Vector2.zero;
            double renderTime = hands.NetworkManager.ServerTime.Time - input.Config.InterpolationDelay;
            sixSeven = hands.SixSeven && LeftEmptyHand != null && RightEmptyHand != null;
            SetHand(Side.Left, leftImage, sixSeven ? LeftEmptyHand : LeftHandSprite, LeftHeight);
            SetHand(Side.Right, rightImage, sixSeven ? RightEmptyHand : RightHandSprite, RightHeight);
            Draw(Side.Left, leftImage, LeftOffset, LeftRotation, leftSamples, renderTime);
            Draw(Side.Right, rightImage, RightOffset, RightRotation, rightSamples, renderTime);
            DrawItem(Side.Left, leftItemImage, ref leftMotion);
            DrawItem(Side.Right, rightItemImage, ref rightMotion);
            DrawSpells(Side.Left, leftItemImage, leftImage);
            DrawSpells(Side.Right, rightItemImage, rightImage);
            if (fx != null && Healing())
                for (healMotes += HealMotesPerSecond * Time.deltaTime; healMotes >= 1f; healMotes--) fx.HealMote(HealMoteColor);
        }

        float healMotes;

        // Either hand channels Heal or drinks a health potion (both synced to both players).
        public static bool Healing()
        {
            var inventory = InventoryNetwork.Instance;
            if (inventory == null) return false;
            foreach (var side in new[] { Side.Left, Side.Right })
            {
                var action = inventory.ActionOf(side);
                var spell = inventory.SelectedSpell(side);
                var def = inventory.HandDef(side);
                if (action == HandAction.Strike && spell != null && spell.Kind == SpellKind.Heal) return true;
                if (def != null && def.Kind == ItemKind.HealthPotion && (action == HandAction.Windup || action == HandAction.Strike)) return true;
            }
            return false;
        }

        /// The hand picture for a held item: the open book while its spell is being cast, else its held-hand picture (or none).
        Sprite HeldPicture(Side side, ItemDefinition def)
        {
            if (def == null || sixSeven) return null;
            var cast = def.CastHand(side);
            return cast != null && Casting(side) ? cast : def.HeldHand(side);
        }

        // Casting: the hand casts (server), or its player holds LMB over the book for a combo (own: at once; partner's: synced).
        bool Casting(Side side)
        {
            var action = InventoryNetwork.Instance.ActionOf(side);
            if (action == HandAction.Windup || action == HandAction.Strike) return true;
            var session = SessionController.Instance;
            if (session != null && session.LocalSide == side && HandInputReader.Local != null) return HandInputReader.Local.ComboActive;
            return HandsNetwork.Instance != null && HandsNetwork.Instance.BookOpen(side);
        }

        // Per hand: one entry per spell of the book - its icon, or its name when it has none.
        struct SpellEntry { public Image Icon; public Text Name; }
        readonly SpellEntry[][] spellEntries = new SpellEntry[2][];

        // A row of the book's spells above the visible book (its item picture, or the open book in the hand picture).
        void DrawSpells(Side side, Image item, Image hand)
        {
            var inventory = InventoryNetwork.Instance;
            var spells = inventory != null && !sixSeven ? inventory.BookSpells(side) : null;
            int n = spells?.Length ?? 0, s = side == Side.Left ? 0 : 1;
            var entries = spellEntries[s] ??= new SpellEntry[0];
            if (entries.Length < n)
            {
                System.Array.Resize(ref entries, n);
                for (int i = 0; i < n; i++)
                    if (entries[i].Name == null) entries[i] = new SpellEntry { Icon = SpellIcon($"{side}SpellIcon{i}"), Name = SpellText($"{side}Spell{i}") };
                spellEntries[s] = entries;
            }
            for (int i = n; i < entries.Length; i++) entries[i].Icon.enabled = entries[i].Name.enabled = false;
            if (n == 0) return;

            var rect = (item.enabled ? item : hand).rectTransform;
            var r = rect.rect;
            Vector2 top = fx.rectTransform.InverseTransformPoint(rect.TransformPoint(new Vector2(r.center.x, r.yMax)));
            int selected = inventory.SelectedSpellIndex(side);
            float width = 0f;
            var widths = new float[n];
            for (int i = 0; i < n; i++)
            {
                var e = entries[i];
                var icon = spells[i].Icon;
                bool noMana = ChimeraHealth.Instance != null && ChimeraHealth.Instance.Mana.Value < spells[i].ManaCost;
                Color tint = i != selected ? SpellsIdleColor : noMana ? SpellsNoManaColor : icon != null ? Color.white : spells[i].Color;
                float scale = i == selected ? SpellsSelectedScale : 1f;
                e.Icon.enabled = icon != null;
                e.Name.enabled = icon == null;
                RectTransform shown;
                if (icon != null)
                {
                    e.Icon.sprite = icon;
                    e.Icon.color = tint;
                    shown = e.Icon.rectTransform;
                    shown.sizeDelta = new Vector2(SpellsIconSize * icon.rect.width / icon.rect.height, SpellsIconSize);
                }
                else
                {
                    var t = e.Name;
                    t.font = UiStyle.Get != null && UiStyle.Get.Font != null ? UiStyle.Get.Font : t.font;
                    t.fontSize = SpellsFontSize;
                    t.text = spells[i].DisplayName;
                    t.color = tint;
                    shown = t.rectTransform;
                    shown.sizeDelta = new Vector2(t.preferredWidth, t.preferredHeight);
                }
                shown.localScale = Vector3.one * scale;
                widths[i] = shown.sizeDelta.x * scale;
                width += widths[i] + (i > 0 ? SpellsGap : 0f);
            }
            // Kept on screen: the row is wider than a book in the corner.
            var bounds = ((RectTransform)handsRoot.transform).rect;
            float x = Mathf.Clamp(top.x - width * 0.5f, bounds.xMin + 20f, bounds.xMax - 20f - width);
            for (int i = 0; i < n; i++)
            {
                var shown = entries[i].Icon.enabled ? entries[i].Icon.rectTransform : entries[i].Name.rectTransform;
                shown.anchoredPosition = new Vector2(x + widths[i] * 0.5f, top.y + SpellsLift);
                x += widths[i] + SpellsGap;
            }
        }

        Image SpellIcon(string name)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.raycastTarget = false;
            image.preserveAspect = true;
            var rect = image.rectTransform;
            rect.SetParent(handsRoot.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.SetSiblingIndex(fx.rectTransform.GetSiblingIndex()); // over the hands, under the sparks
            return image;
        }

        Text SpellText(string name)
        {
            var t = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
            t.raycastTarget = false;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.alignment = TextAnchor.LowerCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = t.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -2f);
            var rect = t.rectTransform;
            rect.SetParent(handsRoot.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.SetSiblingIndex(fx.rectTransform.GetSiblingIndex()); // over the hands, under the sparks
            return t;
        }

        // A raised shield held in a held-hand picture: the whole hand comes up a little bigger; so does a bottle being drunk.
        const float HeldBlockScale = 1.1f, DrinkScale = 1.12f;
        bool sixSeven;

        /// The held item's own hand picture (a hand gripping the shield), else the normal hand.
        void SetHand(Side side, Image image, Sprite normal, float height)
        {
            var inventory = InventoryNetwork.Instance;
            var def = inventory != null ? inventory.HandDef(side) : null;
            var held = HeldPicture(side, def);
            var sprite = held != null ? held : normal;
            var action = inventory != null ? inventory.ActionOf(side) : HandAction.Idle;
            float scale = held == null ? 1f : action == HandAction.Block ? HeldBlockScale
                : IsPotion(def) && (action == HandAction.Windup || action == HandAction.Strike) ? DrinkScale : 1f;
            image.rectTransform.localScale = Vector3.one * Mathf.Lerp(image.rectTransform.localScale.x, scale, 1f - Mathf.Exp(-14f * Time.deltaTime));
            if (image.sprite == sprite || sprite == null) return;
            if (logTrail) Debug.Log($"[Bonedead] {side} hand picture -> {sprite.name}");
            image.sprite = sprite;
            image.rectTransform.sizeDelta = new Vector2(height * sprite.rect.width / sprite.rect.height, height);
        }

        /// Zombie claws across the middle of the screen, slanting either way.
        public void ClawMarks()
        {
            if (fx == null || !handsRoot.activeInHierarchy) return;
            float angle = Random.Range(35f, 60f);
            fx.ClawMarks(Random.value < 0.5f ? -angle : angle - 180f);
        }

        /// A round wound of blue fire on the screen where a magic blow at `world` hit (kept inside the middle of
        /// the screen, so a bolt from the side or behind still lands in view).
        public void MagicWound(Vector3 world)
        {
            var cam = Camera.main;
            if (fx == null || cam == null || !handsRoot.activeInHierarchy) return;
            Vector3 vp = cam.WorldToViewportPoint(world);
            if (vp.z < 0.05f) vp = new Vector3(1f - vp.x, 1f - vp.y, 0f); // behind: the nearer screen side
            Vector2 at = new Vector2(Mathf.Clamp(vp.x, 0.25f, 0.75f), Mathf.Clamp(vp.y, 0.3f, 0.7f));
            var r = fx.rectTransform.rect;
            fx.MagicWound(new Vector2(Mathf.Lerp(r.xMin, r.xMax, at.x), Mathf.Lerp(r.yMin, r.yMax, at.y)));
        }

        /// A burst of sparks at a hand's item: its blade tip (sword hit) or its centre (shield block).
        public void Sparks(Side side, bool atTip, int count, Color color)
        {
            var image = side == Side.Left ? leftItemImage : side == Side.Right ? rightItemImage : null;
            if (image == null || fx == null) return;
            var def = InventoryNetwork.Instance != null ? InventoryNetwork.Instance.HandDef(side) : null;
            if (def != null && def.HeldHand(side) != null)
            {
                // No item picture: sparks on the shield circle of the held-hand picture.
                Vector2 uv = def.Kind == ItemKind.Sword ? def.HeldTip(side) : def.HeldBlockCenter(side);
                fx.Burst(OnHand(side, uv), count, color);
                return;
            }
            if (!image.enabled) return;
            var r = image.rectTransform.rect;
            Vector2 local = atTip ? new Vector2(r.center.x, r.yMax) : r.center;
            fx.Burst(fx.rectTransform.InverseTransformPoint(image.rectTransform.TransformPoint(local)), count, color);
        }

        // A point of the hand picture (0..1 from its bottom-left) in HandFx coordinates.
        Vector2 OnHand(Side side, Vector2 uv)
        {
            var hand = (side == Side.Left ? leftImage : rightImage).rectTransform;
            var r = hand.rect;
            return fx.rectTransform.InverseTransformPoint(hand.TransformPoint(new Vector2(Mathf.Lerp(r.xMin, r.xMax, uv.x), Mathf.Lerp(r.yMin, r.yMax, uv.y))));
        }

        // A sword drawn in the hand picture is swung with the whole arm: this share of the item's swing angle.
        const float HeldSwingShare = 0.5f;

        // The hand picture holds the sword: the whole hand winds up and strikes (eased like an item picture),
        // the swing sound plays, and the trail runs along the outer part of the drawn blade.
        void SwingHeldSword(Side side, ItemDefinition def, ref ItemMotion motion)
        {
            var inventory = InventoryNetwork.Instance;
            var action = inventory.ActionOf(side);
            ItemPose(action, inventory.SwingPowerOf(side), def.Kind, out float angle, out _);
            if (motion.Sprite != def.HeldHand(side)) motion = new ItemMotion { Angle = angle, Action = action, Sprite = def.HeldHand(side) };
            if (motion.Action != action && action == HandAction.Strike)
                GameFeel.Play(FeelCue.SwordSwing, SharedBody.Instance.Head.position, side, inventory.SwingPowerOf(side));
            if (motion.Action != action && action == HandAction.Windup) GameFeel.SwordWindup(side);
            if (logTrail && motion.Action == HandAction.Strike && action != HandAction.Strike)
                Debug.Log($"[Bonedead] Trail {side}: {trailSamples} samples, tip moved {trailTravel:0} px");
            if (action == HandAction.Strike && motion.Action != HandAction.Strike) { trailSamples = 0; trailTravel = 0f; }
            motion.Action = action;
            motion.Angle = Mathf.Lerp(motion.Angle, angle, 1f - Mathf.Exp(-(action == HandAction.Strike ? 30f : 14f) * Time.deltaTime));
            var hand = (side == Side.Left ? leftImage : rightImage).rectTransform;
            hand.localEulerAngles += new Vector3(0f, 0f, motion.Angle * HeldSwingShare * (side == Side.Left ? 1f : -1f)); // on top of the pose tilt
            if (action != HandAction.Strike) return;
            Vector2 tip = def.HeldTip(side), guard = def.HeldGuard(side), at = OnHand(side, tip);
            if (trailSamples > 0) trailTravel += (at - lastTip).magnitude;
            trailSamples++; lastTip = at;
            fx.AddTrail(side, at, OnHand(side, Vector2.Lerp(guard, tip, GameFeel.Config.TrailInner)));
        }

        static bool IsPotion(ItemDefinition def) => def != null && (def.Kind == ItemKind.HealthPotion || def.Kind == ItemKind.ManaPotion);

        // The hand picture holds the bottle: drinking brings the whole hand toward the mouth, tips it, and it gulps while drinking.
        void DrinkHeldPotion(Side side, ItemDefinition def, ref ItemMotion motion)
        {
            var action = InventoryNetwork.Instance.ActionOf(side);
            float target = action == HandAction.Windup || action == HandAction.Strike ? 1f : 0f;
            if (motion.Sprite != def.HeldHand(side)) motion = new ItemMotion { Angle = target, Sprite = def.HeldHand(side) };
            motion.Angle = Mathf.Lerp(motion.Angle, target, 1f - Mathf.Exp(-12f * Time.deltaTime)); // here: 0 = rest, 1 = at the mouth
            float mirror = side == Side.Left ? 1f : -1f, gulp = action == HandAction.Strike ? Mathf.Sin(Time.time * 18f) * 3f : 0f;
            var hand = (side == Side.Left ? leftImage : rightImage).rectTransform;
            hand.anchoredPosition += new Vector2(DrinkReach.x * mirror, DrinkReach.y) * motion.Angle;
            hand.localEulerAngles += new Vector3(0f, 0f, -(DrinkTilt * motion.Angle + gulp) * mirror);
        }

        // Test aid ("-logFeel"): how much trail one strike of a held sword drew.
        static readonly bool logTrail = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-logFeel") >= 0;
        int trailSamples;
        float trailTravel;
        Vector2 lastTip;

        // Shows the item confirmed by the server in that hand (empty hand: no item picture) and
        // a simple pose for what the hand does: wind up, strike, recover, block.
        void DrawItem(Side side, Image image, ref ItemMotion motion)
        {
            var inventory = InventoryNetwork.Instance;
            var def = inventory != null ? inventory.HandDef(side) : null;
            if (sixSeven) { image.enabled = false; return; } // empty hands
            var sprite = def != null && HeldPicture(side, def) == null ? def.HandSprite(side) : null; // a held-hand picture already shows it
            image.enabled = sprite != null;
            if (sprite == null && def != null && def.Kind == ItemKind.Sword && def.HeldHand(side) != null) SwingHeldSword(side, def, ref motion);
            if (sprite == null && IsPotion(def) && def.HeldHand(side) != null) DrinkHeldPotion(side, def, ref motion);
            if (sprite == null) return;
            if (image.sprite != sprite)
            {
                image.sprite = sprite;
                float itemHeight = ItemHeight * def.HandScale;
                image.rectTransform.sizeDelta = new Vector2(itemHeight * sprite.rect.width / sprite.rect.height, itemHeight);
            }

            float mirror = side == Side.Left ? 1f : -1f;
            var action = inventory.ActionOf(side);
            ItemPose(action, inventory.SwingPowerOf(side), def.Kind, out float angle, out float scale);
            if (motion.Sprite != sprite) motion = new ItemMotion { Angle = angle, Scale = scale, Action = action, Sprite = sprite };
            if (motion.Action != action && action == HandAction.Strike && def.Kind == ItemKind.Sword)
                GameFeel.Play(FeelCue.SwordSwing, SharedBody.Instance.Head.position, side, inventory.SwingPowerOf(side));
            if (motion.Action != action && action == HandAction.Windup && def.Kind == ItemKind.Sword) GameFeel.SwordWindup(side);
            motion.Action = action;
            float ease = 1f - Mathf.Exp(-(action == HandAction.Strike ? 30f : 14f) * Time.deltaTime);
            motion.Angle = Mathf.Lerp(motion.Angle, angle, ease);
            motion.Scale = Mathf.Lerp(motion.Scale, scale, ease);
            angle = motion.Angle;
            scale = motion.Scale;
            // A book glows in its spell's colour while casting / channelling.
            var spell = def.Kind == ItemKind.Spellbook && (action == HandAction.Windup || action == HandAction.Strike) ? inventory.SelectedSpell(side) : null;
            image.color = spell != null ? Color.Lerp(Color.white, spell.Color, 0.6f + 0.4f * Mathf.Sin(Time.time * 12f)) : Color.white;
            var rect = image.rectTransform;
            rect.anchoredPosition = new Vector2(ItemOffset.x * mirror, ItemOffset.y);
            rect.localEulerAngles = new Vector3(0f, 0f, angle * mirror);
            rect.localScale = Vector3.one * scale;

            // Swing trail: only while the sword strikes; the ribbon spans the outer part of the blade.
            if (def.Kind == ItemKind.Sword && action == HandAction.Strike)
            {
                var r = rect.rect;
                Vector2 tip = new Vector2(r.center.x, r.yMax), inner = new Vector2(r.center.x, Mathf.Lerp(r.yMin, r.yMax, GameFeel.Config.TrailInner));
                fx.AddTrail(side, fx.rectTransform.InverseTransformPoint(rect.TransformPoint(tip)), fx.rectTransform.InverseTransformPoint(rect.TransformPoint(inner)));
            }
        }

        // A harder swing winds up further and strikes through further. A book is raised, not swung.
        static void ItemPose(HandAction action, float power, ItemKind kind, out float angle, out float scale)
        {
            float swing = Mathf.Lerp(0.6f, 1.3f, power);
            angle = 0f; scale = 1f;
            if (kind == ItemKind.HealthPotion || kind == ItemKind.ManaPotion)
            {
                if (action == HandAction.Windup || action == HandAction.Strike) { angle = 55f; scale = 1.2f; } // tipped up to drink
                return;
            }
            if (kind == ItemKind.Spellbook)
            {
                if (action == HandAction.Windup) { angle = 8f; scale = 1.15f; }
                else if (action == HandAction.Strike) { angle = -6f; scale = 1.25f; }
                return;
            }
            switch (action)
            {
                case HandAction.Windup: angle = 25f * swing; break;
                case HandAction.Strike: angle = -60f * swing; scale = 1.1f; break;
                case HandAction.Recovery: angle = -20f; break;
                case HandAction.Block: scale = 1.35f; break;
            }
        }

        /// Where the item picture of a hand is on a screen of this aspect: centre in viewport units
        /// (0..1, origin bottom-left) and radius as a share of the screen height. The server turns this
        /// into the shield's blocking area, so it matches what the players see.
        public bool ItemOnScreen(Side side, Vector2 pose, HandAction action, float aspect, out Vector2 viewport, out float radius)
        {
            viewport = default; radius = 0f;
            var inventory = InventoryNetwork.Instance;
            var def = inventory != null ? inventory.HandDef(side) : null;
            var held = def != null ? def.HeldHand(side) : null;
            var sprite = def != null ? def.HandSprite(side) : null;
            var handSprite = held != null ? held : side == Side.Left ? LeftHandSprite : RightHandSprite;
            if ((sprite == null && held == null) || handSprite == null) return false;

            bool isLeft = side == Side.Left;
            float mirror = isLeft ? 1f : -1f;
            float handH = isLeft ? LeftHeight : RightHeight;
            var hand = new Vector2(handH * handSprite.rect.width / handSprite.rect.height, handH);
            Vector2 offset = isLeft ? LeftOffset : RightOffset;
            var canvas = new Vector2(ReferenceHeight * aspect, ReferenceHeight);
            Vector2 anchored = PoseToScreen(pose, new Vector2(offset.x * mirror, offset.y), hand, isLeft, input.Config.MinVisibleFraction, canvas);
            Vector2 pivot = (isLeft ? Vector2.zero : new Vector2(canvas.x, 0f)) + anchored;
            float handAngle = (isLeft ? LeftRotation : RightRotation) - pose.x * input.Config.MaxTilt;

            if (held != null)
            {
                // The shield is part of the hand picture: its circle, scaled from the hand's corner like on screen.
                float s = action == HandAction.Block ? HeldBlockScale : 1f;
                Vector2 uv = def.HeldBlockCenter(side);
                Vector2 local = new Vector2(isLeft ? uv.x * hand.x : -(1f - uv.x) * hand.x, uv.y * hand.y) * s;
                Vector2 at = pivot + Rotate(local, handAngle);
                viewport = new Vector2(at.x / canvas.x, at.y / canvas.y);
                radius = def.HeldBlockRadius * handH * s / canvas.y;
                return true;
            }

            ItemPose(action, 0f, inventory.HandDef(side).Kind, out float itemAngle, out float scale);
            float itemH = ItemHeight * inventory.HandDef(side).HandScale * scale, itemW = itemH * sprite.rect.width / sprite.rect.height;
            Vector2 itemPivot = new Vector2(hand.x * 0.5f * mirror, hand.y) + new Vector2(ItemOffset.x * mirror, ItemOffset.y);
            Vector2 centre = itemPivot + Rotate(new Vector2(0f, itemH * 0.5f), itemAngle * mirror);
            Vector2 onCanvas = pivot + Rotate(centre, handAngle);
            viewport = new Vector2(onCanvas.x / canvas.x, onCanvas.y / canvas.y);
            radius = 0.25f * (itemW + itemH) / canvas.y;
            return true;
        }

        static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        void Bind(HandsNetwork hands)
        {
            if (hands == boundHands) return;
            if (boundHands != null) boundHands.PoseChanged -= OnPoseChanged;
            boundHands = hands;
            leftSamples.Clear();
            rightSamples.Clear();
            if (hands == null) return;
            hands.PoseChanged += OnPoseChanged;
            // Seed with the current states: changes before we subscribed would otherwise be missed.
            OnPoseChanged(Side.Left, hands.LeftPose.Value);
            OnPoseChanged(Side.Right, hands.RightPose.Value);
        }

        void OnDestroy()
        {
            if (boundHands != null) boundHands.PoseChanged -= OnPoseChanged;
        }

        void OnPoseChanged(Side side, HandPoseState state) =>
            (side == Side.Left ? leftSamples : rightSamples).Add(state.ServerTime, state.Pose);

        void Draw(Side side, Image image, Vector2 restOffset, float restRotation, PoseInterpolator samples, double renderTime)
        {
            bool own = side == SessionController.Instance.LocalSide && input.Driving;
            Vector2 pose = own ? input.LocalPose : samples.Sample(renderTime, Vector2.zero);
            pose = HandsNetwork.Instance.EffectivePose(side, pose); // a shield knocked away by a blow

            var cfg = input.Config;
            bool isLeft = side == Side.Left;
            var rect = image.rectTransform;
            Vector2 rest = new Vector2(isLeft ? restOffset.x : -restOffset.x, restOffset.y);
            rect.anchoredPosition = PoseToScreen(pose, rest, rect.sizeDelta, isLeft, cfg.MinVisibleFraction, ((RectTransform)handsRoot.transform).rect.size);
            rect.localEulerAngles = new Vector3(0f, 0f, restRotation - pose.x * cfg.MaxTilt);
            // Six seven: the hands pump up and down in turn, palms up.
            if (sixSeven) rect.anchoredPosition += Vector2.up * SixSevenLift * Mathf.Sin(Time.time * SixSevenRate * 2f * Mathf.PI + (isLeft ? 0f : Mathf.PI));
        }

        // Pose 0 = rest; pose ±1 = the screen edge on that side, so the hand can reach the whole screen.
        // Edges are where only `visible` of the image is still inside the canvas.
        static Vector2 PoseToScreen(Vector2 pose, Vector2 rest, Vector2 size, bool isLeft, float visible, Vector2 parent)
        {
            float hidden = 1f - visible;
            Vector2 min = isLeft
                ? new Vector2(-size.x * hidden, -size.y * hidden)                         // pivot at left edge
                : new Vector2(-(parent.x - size.x * visible), -size.y * hidden);          // pivot at right edge
            Vector2 max = isLeft
                ? new Vector2(parent.x - size.x * visible, parent.y - size.y * visible)
                : new Vector2(size.x * hidden, parent.y - size.y * visible);
            rest = Vector2.Max(min, Vector2.Min(max, rest));
            return new Vector2(Axis(pose.x, rest.x, min.x, max.x), Axis(pose.y, rest.y, min.y, max.y));
        }

        static float Axis(float t, float rest, float min, float max) =>
            t >= 0f ? Mathf.Lerp(rest, max, t) : Mathf.Lerp(rest, min, -t);

#if UNITY_EDITOR
        // Inspector edits show up immediately, in edit mode and in Play mode.
        // Deferred: UI layout may not be changed inside OnValidate itself.
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && leftImage != null && rightImage != null) ApplyLayout();
            };
        }
#endif

        public void ApplyLayout()
        {
            Place(leftImage, LeftHandSprite, LeftHeight, LeftOffset, LeftRotation, isLeft: true);
            Place(rightImage, RightHandSprite, RightHeight, RightOffset, RightRotation, isLeft: false);
            foreach (var item in new[] { leftItemImage, rightItemImage })
            {
                if (item == null) continue;
                item.preserveAspect = true;
                item.raycastTarget = false;
                item.enabled = false; // shown once the server says the hand holds something
                var rect = item.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 0f);
            }
        }

        static void Place(Image image, Sprite sprite, float height, Vector2 offset, float rotation, bool isLeft)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;

            var corner = new Vector2(isLeft ? 0f : 1f, 0f);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = new Vector2(isLeft ? offset.x : -offset.x, offset.y);
            rect.localEulerAngles = new Vector3(0f, 0f, rotation);

            float aspect = sprite != null ? sprite.rect.width / sprite.rect.height : 1f;
            rect.sizeDelta = new Vector2(height * aspect, height);
        }
    }
}
