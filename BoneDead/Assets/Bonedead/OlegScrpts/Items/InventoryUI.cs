using UnityEngine;

namespace Bonedead
{
    /// Local IMGUI inventory window (Tab) and the "E - Pick up" prompt. Purely a view + request sender:
    /// it reads the server-published slots every frame, so the partner's changes show up at once.
    /// Selection remembers the item instance, not the slot, so a request never hits a different item.
    public class InventoryUI : MonoBehaviour
    {
        [SerializeField] LocalInputReader input;

        uint selectedId;
        GUIStyle prompt;

        void OnGUI()
        {
            var inventory = InventoryNetwork.Instance;
            var body = SharedBody.Instance;
            if (inventory == null || !inventory.IsSpawned || body == null || !body.Hud.Value.SessionActive)
            {
                selectedId = 0;
                return;
            }
            if (input.InventoryOpen) DrawWindow(inventory);
            else
            {
                selectedId = 0;
                DrawPrompt(inventory);
            }
        }

        void DrawPrompt(InventoryNetwork inventory)
        {
            prompt ??= new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            var target = inventory.FindAimTarget();
            float y = Screen.height * 0.58f;
            if (target != null) GUI.Label(new Rect(0, y, Screen.width, 34), $"E — Pick up {target.DisplayName}", prompt);
            if (Time.unscaledTime - inventory.LastMessageTime < 2.5f)
                GUI.Label(new Rect(0, y + 34, Screen.width, 30), inventory.LastMessage, prompt);
        }

        void DrawWindow(InventoryNetwork inventory)
        {
            var mine = SessionController.Instance.LocalSide;
            if (!IsSelectable(inventory, mine, selectedId)) selectedId = 0; // the item moved away (e.g. partner took it)
            var area = new Rect(Screen.width / 2f - 300f, Screen.height / 2f - 230f, 600f, 460f);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("INVENTORY (shared backpack)   Tab / Esc: close");

            // Hands: own hand selectable (for Unequip), partner's hand view only.
            GUILayout.BeginHorizontal();
            HandBox(inventory, Side.Left, mine);
            HandBox(inventory, Side.Right, mine);
            GUILayout.EndHorizontal();

            GUILayout.Label("Backpack");
            int columns = 3;
            int selectedSlot = -1;
            for (int i = 0; i < inventory.BackpackSize; i++)
            {
                if (i % columns == 0) GUILayout.BeginHorizontal();
                var item = inventory.BackpackSlot(i);
                if (!item.IsEmpty && item.Id == selectedId) selectedSlot = i;
                if (SlotButton(inventory, item, item.Id == selectedId && !item.IsEmpty, "(empty)", 70) && !item.IsEmpty)
                    selectedId = item.Id;
                if (i % columns == columns - 1 || i == inventory.BackpackSize - 1) GUILayout.EndHorizontal();
            }

            var ownHand = inventory.HandItem(mine);
            bool handSelected = !ownHand.IsEmpty && ownHand.Id == selectedId;

            var selectedItem = selectedSlot >= 0 ? inventory.BackpackSlot(selectedSlot) : handSelected ? ownHand : ItemInstance.None;
            GUILayout.Label("Selected: " + (selectedItem.IsEmpty ? "-" : $"{inventory.Def(selectedItem)?.DisplayName} #{selectedItem.Id}"));

            GUILayout.BeginHorizontal();
            GUI.enabled = selectedSlot >= 0;
            if (GUILayout.Button(ownHand.IsEmpty ? "Equip" : "Equip (swap)", GUILayout.Height(30)))
                inventory.RequestEquip(selectedSlot, selectedId);
            GUI.enabled = !ownHand.IsEmpty;
            if (GUILayout.Button("Unequip", GUILayout.Height(30)))
                inventory.RequestUnequip(ownHand.Id);
            GUI.enabled = selectedSlot >= 0;
            if (GUILayout.Button("Drop", GUILayout.Height(30)))
                inventory.RequestDrop(selectedSlot, selectedId);
            GUI.enabled = true;
            if (GUILayout.Button("Close", GUILayout.Height(30))) input.SetInventoryOpen(false);
            GUILayout.EndHorizontal();

            if (Time.unscaledTime - inventory.LastMessageTime < 4f) GUILayout.Label(inventory.LastMessage);
            GUILayout.EndArea();
        }

        static bool IsSelectable(InventoryNetwork inventory, Side mine, uint id)
        {
            if (id == 0) return false;
            if (inventory.HandItem(mine).Id == id) return true;
            for (int i = 0; i < inventory.BackpackSize; i++) if (inventory.BackpackSlot(i).Id == id) return true;
            return false;
        }

        void HandBox(InventoryNetwork inventory, Side side, Side mine)
        {
            var item = inventory.HandItem(side);
            GUILayout.BeginVertical(GUILayout.Width(290));
            GUILayout.Label(side == Side.Left ? "Left Hand (P1)" : "Right Hand (P2)");
            GUI.enabled = side == mine;
            if (SlotButton(inventory, item, side == mine && !item.IsEmpty && item.Id == selectedId,
                    side == mine ? "(empty hand)" : "(empty)", 70) && !item.IsEmpty)
                selectedId = item.Id;
            GUI.enabled = true;
            if (side != mine) GUILayout.Label("partner's hand - view only");
            GUILayout.EndVertical();
        }

        static bool SlotButton(InventoryNetwork inventory, ItemInstance item, bool selected, string emptyText, float height)
        {
            var def = inventory.Def(item);
            var content = item.IsEmpty ? new GUIContent(emptyText)
                : new GUIContent($" {def?.DisplayName ?? "?"} #{item.Id}", def != null && def.Icon != null ? def.Icon.texture : null);
            var old = GUI.color;
            if (selected) GUI.color = Color.yellow;
            bool clicked = GUILayout.Button(content, GUILayout.Height(height), GUILayout.MinWidth(180));
            GUI.color = old;
            return clicked;
        }
    }
}
