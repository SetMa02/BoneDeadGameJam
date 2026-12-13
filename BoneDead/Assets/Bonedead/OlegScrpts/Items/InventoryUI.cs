using UnityEngine;

namespace Bonedead
{
    /// Local inventory window (Tab) and the "E - Pick up" prompt: the shared grid (4x4 by default, one item
    /// per cell) in the middle, P1's weapon slot on its left, P2's weapon slot and the drop slot on its right.
    /// The players' own pockets (keys 1-2) are always on screen at the bottom: P1's left, P2's right;
    /// with the window open they take mouse clicks like any slot.
    /// Click an item to take it, click a slot to put it there (swap if occupied); right-click cancels.
    /// The window is only a view + request sender: it reads the server's slots every frame, so the
    /// partner's changes show at once, and a rejected request leaves the item where it was.
    public class InventoryUI : MonoBehaviour
    {
        const int DropTarget = -2;

        [SerializeField] LocalInputReader input;
        [Tooltip("Frame for the shared cells and the drop slot (Art/UI/butt.png).")]
        [SerializeField] Texture2D pocketFrame;
        [Tooltip("Frame for the Main Hand (weapon) slots (Art/UI/butt1.png).")]
        [SerializeField] Texture2D weaponFrame;
        [Tooltip("Visible part of the frame picture (x, y, width, height as 0..1 of the PNG, from the top-left): it is what fills a slot.")]
        [SerializeField] Rect frameVisible = new Rect(0.128f, 0.124f, 0.733f, 0.737f);
        [Tooltip("Dark inner window of the frame picture (same units): item icons stay inside it, off the decoration.")]
        [SerializeField] Rect frameWindow = new Rect(0.26f, 0.26f, 0.48f, 0.46f);
        [Tooltip("Slot size in pixels on a 1280x720 screen; scales with the screen.")]
        [SerializeField] float slotSize = 72f;
        [Tooltip("Pockets: pixels (1280x720) from the screen centre to the inner edge of each player's pockets - beside the HP ring.")]
        [SerializeField] float pocketsFromCenter = 130f;

        int selectedSlot = -1;
        uint selectedId;
        GUIStyle prompt, small, center;
        float caption = 22f; // height of a slot caption line
        Texture2D white;

        static readonly Color Gold = new Color(1f, 0.8f, 0.2f), Valid = new Color(0.85f, 0.85f, 0.85f), // light grey: a slot the carried item can go to
            Invalid = new Color(0.9f, 0.2f, 0.2f), Locked = new Color(0.35f, 0.1f, 0.1f, 0.6f);

        void OnGUI()
        {
            var inventory = InventoryNetwork.Instance;
            var body = SharedBody.Instance;
            if (inventory == null || !inventory.IsSpawned || body == null || !body.Hud.Value.SessionActive || inventory.Slots.Count == 0)
            {
                selectedSlot = -1;
                return;
            }
            EnsureStyles();
            Scale();
            if (input.InventoryOpen) DrawWindow(inventory);
            else
            {
                selectedSlot = -1;
                DrawPrompt(inventory);
            }
            DrawPockets(inventory, SessionController.Instance.LocalSide);
            if (input.InventoryOpen) DrawHeld(inventory);
        }

        float k; // UI scale: narrow screens shrink instead of overlapping

        void Scale()
        {
            k = Mathf.Min(Screen.height / 720f, Screen.width / 1280f);
            small.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * k)); // text shrinks with the slots on small screens
            center.fontSize = Mathf.Max(9, Mathf.RoundToInt(15f * k));
            caption = 22f * k;
        }

        /// Both players' pockets at the bottom on either side of the HP ring: P1 left, P2 right; the key number under your own.
        void DrawPockets(InventoryNetwork inventory, Side mine)
        {
            float size = slotSize * k, gap = 8f * k, inner = pocketsFromCenter * k;
            float y = Screen.height - size - 96f * k;
            float width = Inventory.PocketsPerPlayer * size + (Inventory.PocketsPerPlayer - 1) * gap;
            foreach (var owner in new[] { Side.Left, Side.Right })
            {
                float x = owner == Side.Left ? Screen.width * 0.5f - inner - width : Screen.width * 0.5f + inner;
                bool own = owner == mine;
                Label(new Rect(x - 20, y - 24f * k, width + 40, 22f * k), owner == Side.Left ? "P1 POCKETS" : "P2 POCKETS", own ? Gold : Color.white);
                for (int n = 0; n < Inventory.PocketsPerPlayer; n++, x += size + gap)
                    SlotAt(inventory, mine, Inventory.Pocket(owner, n), new Rect(x, y, size, size));
            }
        }

        // The taken item follows the cursor (drawn last, over every slot).
        void DrawHeld(InventoryNetwork inventory)
        {
            var selected = selectedSlot >= 0 ? inventory.SlotItem(selectedSlot) : ItemInstance.None;
            if (selectedSlot < 0 || !(inventory.Def(selected)?.Icon is Sprite held)) return;
            float size = slotSize * k;
            var m = Event.current.mousePosition;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUI.DrawTexture(new Rect(m.x - size * 0.35f, m.y - size * 0.35f, size * 0.7f, size * 0.7f), held.texture, ScaleMode.ScaleToFit);
            GUI.color = old;
        }

        void EnsureStyles()
        {
            if (white != null) return;
            white = Texture2D.whiteTexture;
            var font = UiStyle.Get != null ? UiStyle.Get.Font : null; // Mercha, like the rest of the UI (null: default)
            prompt = new GUIStyle(GUI.skin.label) { font = font, fontSize = 22, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            small = new GUIStyle(GUI.skin.label) { font = font, fontSize = 13, alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, wordWrap = true };
            center = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.UpperCenter, wordWrap = true };
        }

        void DrawPrompt(InventoryNetwork inventory)
        {
            var target = inventory.FindAimTarget();
            float y = Screen.height * 0.58f;
            if (target != null) GUI.Label(new Rect(0, y, Screen.width, 34), $"E — Pick up {target.DisplayName}", prompt);
            if (Time.unscaledTime - inventory.LastMessageTime < 2.5f)
                GUI.Label(new Rect(0, y + 34, Screen.width, 30), inventory.LastMessage, prompt);
        }

        void DrawWindow(InventoryNetwork inventory)
        {
            var mine = SessionController.Instance.LocalSide;
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 1) { selectedSlot = -1; e.Use(); } // right-click: put it back

            // The selected item left its slot (partner moved it, or the server answered): drop the selection.
            if (selectedSlot >= 0 && inventory.SlotItem(selectedSlot).Id != selectedId) selectedSlot = -1;

            float size = slotSize * k, gap = 6f * k, blockGap = 44f * k;
            int cols = inventory.GridColumns, cells = inventory.CellCount, rows = (cells + cols - 1) / cols;
            float gridW = cols * size + (cols - 1) * gap, gridH = rows * size + (rows - 1) * gap;
            float top = Screen.height * 0.13f, left = (Screen.width - gridW) * 0.5f;

            // Shared grid in the middle, one item per cell.
            Label(new Rect(left, top - 24f * k, gridW, 22f * k), $"SHARED INVENTORY ({cells})", Color.white);
            for (int i = 0; i < cells; i++)
                SlotAt(inventory, mine, Inventory.Cell(i), new Rect(left + i % cols * (size + gap), top + i / cols * (size + gap), size, size));

            // P1 weapon on the left of the grid, P2 weapon and the drop slot on the right.
            var w1 = new Rect(left - blockGap - size, top, size, size);
            var w2 = new Rect(left + gridW + blockGap, top, size, size);
            Label(new Rect(w1.x - 40, top - 24f * k, size + 80, 22f * k), mine == Side.Left ? "P1 - LEFT (you)" : "P1 - LEFT", mine == Side.Left ? Gold : Color.white);
            Label(new Rect(w2.x - 40, top - 24f * k, size + 80, 22f * k), mine == Side.Right ? "P2 - RIGHT (you)" : "P2 - RIGHT", mine == Side.Right ? Gold : Color.white);
            SlotAt(inventory, mine, Inventory.LeftWeapon, w1);
            SlotAt(inventory, mine, Inventory.RightWeapon, w2);
            DropSlot(inventory, mine, new Rect(w2.x, top + gridH - size, size, size));

            // Middle panel: what is selected, how it works, the server's last answer.
            var panel = new Rect(Screen.width * 0.31f, top + gridH + 30f * k, Screen.width * 0.38f, 100f * k);
            Fill(panel, new Color(0f, 0f, 0f, 0.55f));
            var selected = selectedSlot >= 0 ? inventory.SlotItem(selectedSlot) : ItemInstance.None;
            string text = selectedSlot >= 0
                ? $"Holding: {inventory.Def(selected)?.DisplayName} #{selected.Id} (from {inventory.SlotName(selectedSlot)})\nClick a green slot to put it there (occupied = swap). Right-click: cancel."
                : $"Click an item to take it. All {inventory.CellCount} cells and all pockets are shared;\nonly your weapon is yours. Keys 1-2: your own pockets.\nTab / Esc: close. W/S and turning still work.";
            if (Time.unscaledTime - inventory.LastMessageTime < 4f) text += "\n" + inventory.LastMessage;
            GUI.Label(new Rect(panel.x + 8, panel.y + 6, panel.width - 16, panel.height - 12), text, center);
        }

        void SlotAt(InventoryNetwork inventory, Side mine, int slot, Rect r)
        {
            var item = inventory.SlotItem(slot);
            bool weapon = Inventory.IsWeaponSlot(slot);
            bool partnersWeapon = weapon && !Inventory.CanUse(mine, slot);
            bool isSource = slot == selectedSlot;

            Rect window = DrawFrame(r, weapon ? weaponFrame : pocketFrame);
            var def = inventory.Def(item);
            if (def != null && def.Icon != null)
            {
                var old = GUI.color;
                if (isSource) GUI.color = new Color(1f, 1f, 1f, 0.3f); // it is "in the hand" now
                GUI.DrawTexture(window, def.Icon.texture, ScaleMode.ScaleToFit);
                GUI.color = old;
            }

            if (weapon)
            {
                Label(new Rect(r.x - 40, r.yMax + 2, r.width + 80, caption), partnersWeapon ? "LOCKED" : "YOUR WEAPON", partnersWeapon ? Invalid : Gold);
                if (partnersWeapon) Fill(window, Locked);
            }
            else if (Inventory.IsPocket(slot))
            {
                bool own = Inventory.PocketOwner(slot) == mine;
                int key = (slot - Inventory.FirstPocket) % Inventory.PocketsPerPlayer + 1;
                // The partner's pockets open in the window (no key: 1-2 are your own).
                Label(new Rect(r.x - 10, r.yMax + 2, r.width + 20, caption), own ? $"[{key}]" : "partner", own ? Gold : Color.white);
            }

            if (selectedSlot >= 0 && !isSource)
            {
                bool ok = CanPlace(inventory, mine, selectedSlot, slot);
                Outline(r, ok ? Valid : Invalid, 3f);
                if (!ok) Fill(r, new Color(0.6f, 0f, 0f, 0.25f));
            }
            if (isSource) Outline(r, Color.yellow, 3f);

            if (!input.InventoryOpen || !GUI.Button(r, GUIContent.none, GUIStyle.none)) return; // closed: view only
            if (selectedSlot < 0)
            {
                if (!item.IsEmpty && Inventory.CanUse(mine, slot)) { selectedSlot = slot; selectedId = item.Id; }
            }
            else if (isSource) selectedSlot = -1;
            else if (CanPlace(inventory, mine, selectedSlot, slot))
            {
                inventory.RequestMove(selectedSlot, slot, selectedId, item.Id);
                selectedSlot = -1; // if the server says no, the item simply stays where it was
            }
        }

        void DropSlot(InventoryNetwork inventory, Side mine, Rect r)
        {
            Rect window = DrawFrame(r, pocketFrame);
            Label(new Rect(r.x - 10, window.center.y - caption * 0.4f, r.width + 20, caption), "DROP", Color.white);
            Label(new Rect(r.x - 10, r.yMax + 2, r.width + 20, caption), "throw out", Color.white);
            if (selectedSlot >= 0)
            {
                bool ok = !Inventory.IsWeaponSlot(selectedSlot);
                Outline(r, ok ? Valid : Invalid, 3f);
            }
            if (!GUI.Button(r, GUIContent.none, GUIStyle.none) || selectedSlot < 0) return;
            if (Inventory.IsWeaponSlot(selectedSlot)) return; // weapons go to a cell first
            inventory.RequestDrop(selectedSlot, selectedId);
            selectedSlot = -1;
        }

        /// Client-side mirror of the server rules, only for colouring targets; the server decides.
        static bool CanPlace(InventoryNetwork inventory, Side mine, int from, int to)
        {
            if (from == to || !Inventory.CanUse(mine, from) || !Inventory.CanUse(mine, to)) return false;
            var moving = inventory.SlotItem(from);
            var target = inventory.SlotItem(to);
            if (Inventory.IsWeaponSlot(to) && !inventory.CanEquip(moving)) return false;
            if (Inventory.IsWeaponSlot(from) && !target.IsEmpty && !inventory.CanEquip(target)) return false;
            return true;
        }

        /// Draws the frame PNG so its visible part fills `r` (the transparent margin hangs outside),
        /// keeping its proportions. Returns the inner window, where the icon goes.
        Rect DrawFrame(Rect r, Texture2D frame)
        {
            var full = new Rect(r.x - frameVisible.x / frameVisible.width * r.width, r.y - frameVisible.y / frameVisible.height * r.height,
                                r.width / frameVisible.width, r.height / frameVisible.height);
            if (frame != null) GUI.DrawTexture(full, frame, ScaleMode.StretchToFill, true);
            else Fill(r, new Color(0.2f, 0.2f, 0.2f)); // frame not assigned: still usable
            return new Rect(full.x + frameWindow.x * full.width, full.y + frameWindow.y * full.height,
                            frameWindow.width * full.width, frameWindow.height * full.height);
        }

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Outline(Rect r, Color c, float w)
        {
            Fill(new Rect(r.x, r.y, r.width, w), c);
            Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            Fill(new Rect(r.x, r.y, w, r.height), c);
            Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        void Label(Rect r, string text, Color c)
        {
            var old = GUI.contentColor;
            GUI.contentColor = c;
            GUI.Label(r, text, small);
            GUI.contentColor = old;
        }

    }
}
