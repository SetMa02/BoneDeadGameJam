using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Bonedead
{
    /// A menu button on the team's frame art: bright frame when up, dim frame while pressed or disabled,
    /// a little bigger under the cursor. Uses OrnateFrame for the frame and a Text label.
    public class OrnateButton : Button
    {
        [SerializeField] OrnateFrame frame;
        [SerializeField] Texture2D upArt, downArt;
        [SerializeField] Text label;
        [SerializeField] Color labelColor = new Color(0.93f, 0.86f, 0.8f), disabledLabelColor = new Color(0.45f, 0.4f, 0.4f);

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && IsActive() && IsInteractable()) UiStyle.PlayClick();
            base.OnPointerClick(eventData);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (IsActive() && IsInteractable()) UiStyle.PlayClick();
            base.OnSubmit(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            bool down = state == SelectionState.Pressed || state == SelectionState.Disabled;
            if (frame != null)
            {
                frame.Source = down ? downArt : upArt;
                frame.Tint = state == SelectionState.Disabled ? new Color(0.55f, 0.55f, 0.55f) : Color.white;
            }
            if (label != null) label.color = state == SelectionState.Disabled ? disabledLabelColor : down ? labelColor * 0.8f : labelColor;
            transform.localScale = Vector3.one * (state == SelectionState.Highlighted || state == SelectionState.Selected ? 1.04f : 1f);
        }
    }
}
