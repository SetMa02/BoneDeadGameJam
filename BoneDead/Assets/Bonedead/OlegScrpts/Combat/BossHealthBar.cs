using UnityEngine;

namespace Bonedead
{
    /// The boss's long health bar at the top of the screen, soulslike: its name above, the frame of the
    /// menu buttons around it, the part just lost fading after a hit. Shows while the chimera is in the
    /// boss's arena (and while the boss fades out after death).
    public class BossHealthBar : MonoBehaviour
    {
        BossAI shown;
        float alpha, lost = -1f, lostHoldUntil, lastHealth = -1f;
        GUIStyle nameStyle;

        void OnGUI()
        {
            var body = SharedBody.Instance;
            BossAI boss = null;
            if (body != null && body.IsSpawned)
                foreach (var b in BossAI.Bosses)
                    if (b != null && b.IsSpawned && b.InArena(body.transform.position)) { boss = b; break; }
            if (boss != null && boss != shown) { shown = boss; lost = lastHealth = -1f; }
            alpha = Mathf.MoveTowards(alpha, boss != null ? 1f : 0f, Time.unscaledDeltaTime * 2.5f);
            if (shown == null || alpha <= 0f) return;

            var c = shown.Config;
            var s = shown.Net.Value;
            float hp = Mathf.Clamp01(s.Health / c.Health), now = Time.unscaledTime;
            if (lastHealth >= 0f && s.Health < lastHealth) lostHoldUntil = now + 0.4f;
            lastHealth = s.Health;
            lost = lost < hp ? hp : now < lostHoldUntil ? lost : Mathf.MoveTowards(lost, hp, Time.unscaledDeltaTime * 0.6f);

            float k = Screen.height / 1080f, w = Screen.width * 0.62f, h = 58f * k;
            var frame = new Rect((Screen.width - w) * 0.5f, 112f * k, w, h); // below the screen frame's top ornament
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            nameStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, clipping = TextClipping.Overflow };
            nameStyle.font = c.NameFont;
            nameStyle.fontSize = Mathf.RoundToInt(42f * k);
            nameStyle.normal.textColor = new Color(0.93f, 0.86f, 0.8f);
            GUI.Label(new Rect(frame.x, frame.y - 60f * k, frame.width, 58f * k), c.DisplayName, nameStyle);

            var style = UiStyle.Get;
            if (style != null && style.ButtonDown != null) OrnateGui.Frame(frame, style.ButtonDown);
            var inner = new Rect(frame.x + h * 0.27f, frame.y + h * 0.3f, frame.width - h * 0.54f, h * 0.4f);
            if (style == null || style.ButtonDown == null) Fill(inner, new Color(0.05f, 0.02f, 0.03f, alpha * 0.9f));
            Fill(new Rect(inner.x, inner.y, inner.width * lost, inner.height), c.BarLostColor * new Color(1f, 1f, 1f, alpha));
            Fill(new Rect(inner.x, inner.y, inner.width * hp, inner.height), c.BarColor * new Color(1f, 1f, 1f, alpha));
            GUI.color = old;
        }

        static void Fill(Rect r, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
