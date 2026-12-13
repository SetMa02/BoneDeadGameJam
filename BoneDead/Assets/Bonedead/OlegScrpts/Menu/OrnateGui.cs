using UnityEngine;

namespace Bonedead
{
    /// The menu button look for IMGUI screens (death screen, session panel): the same five-piece frame,
    /// Mercha label, bigger under the cursor, dim while pressed or disabled, click sound.
    public static class OrnateGui
    {
        static GUIStyle label;

        /// A button in the frame's full rect (the art has a glow: the visible frame is ~80% of the height).
        public static bool Button(Rect r, string text, float fontSize, bool enabled = true)
        {
            var style = UiStyle.Get;
            if (style == null || style.ButtonUp == null) return GUI.Button(r, text) && enabled; // no art: plain button
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            bool down = !enabled || (hover && GUIUtility.hotControl != 0);
            var shown = hover && !down ? Grow(r, 1.04f) : r;

            var old = GUI.color;
            if (!enabled) GUI.color = old * new Color(0.55f, 0.55f, 0.55f, 1f);
            Frame(shown, down && style.ButtonDown != null ? style.ButtonDown : style.ButtonUp);
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            label.font = style.Font;
            label.fontSize = Mathf.Max(8, Mathf.RoundToInt(fontSize * shown.height / r.height));
            label.normal.textColor = style.TextColor * (enabled && !down ? 1f : 0.7f);
            GUI.Label(shown, text, label);
            GUI.color = old;

            if (!GUI.Button(r, GUIContent.none, GUIStyle.none) || !enabled) return false;
            UiStyle.PlayClick();
            return true;
        }

        /// A layout version: takes a row of the given height in the current GUILayout area.
        public static bool Button(string text, float height, float fontSize, bool enabled = true) =>
            Button(GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true)), text, fontSize, enabled);

        public static void Frame(Rect r, Texture2D art)
        {
            float x = r.x;
            for (int i = 0; i < 5; i++)
            {
                float w = OrnateFrame.PieceWidth(i, r.width, r.height);
                GUI.DrawTextureWithTexCoords(new Rect(x, r.y, w, r.height), art, OrnateFrame.PieceCoords(i));
                x += w;
            }
        }

        static Rect Grow(Rect r, float k) => new Rect(r.center.x - r.width * k * 0.5f, r.center.y - r.height * k * 0.5f, r.width * k, r.height * k);
    }
}
