using UnityEngine;

namespace Bonedead
{
    /// When the chimera's HP hits zero: blood runs down from the top of the screen and quickly covers it in
    /// burgundy, then two buttons - Respawn (either player; back to the last checkpoint with half HP) and
    /// Exit to menu. After a respawn the blood clears. Also a short "Checkpoint" note when a new one is reached.
    /// Look and timing: FeelConfig, "Death screen". Reads only replicated state (ChimeraHealth).
    public class DeathScreen : MonoBehaviour
    {
        float deadSince = -1f, aliveSince = -999f;
        int checkpoints = -1;
        float checkpointShownAt = -999f;
        Texture2D white, dot;
        GUIStyle title, text;

        void OnGUI()
        {
            var health = ChimeraHealth.Instance;
            if (health == null || !health.IsSpawned) { deadSince = -1f; checkpoints = -1; return; }
            var c = GameFeel.Config;
            float now = Time.unscaledTime;
            GUI.depth = -100; // over the HUD, hands and inventory

            if (health.Dead && deadSince < 0f) deadSince = now;
            if (!health.Dead && deadSince >= 0f) { deadSince = -1f; aliveSince = now; }
            if (checkpoints >= 0 && health.CheckpointsReached.Value > checkpoints) checkpointShownAt = now;
            checkpoints = health.CheckpointsReached.Value;

            Setup();
            float w = Screen.width, h = Screen.height, k = Mathf.Min(h / 720f, w / 1280f);
            if (deadSince >= 0f) DrawDeath(health, c, now - deadSince, w, h, k);
            else if (now - aliveSince < c.RespawnClearTime) // respawned: the blood clears
                Fill(new Rect(0, 0, w, h), Fade(c.DeathColor, 1f - (now - aliveSince) / Mathf.Max(0.01f, c.RespawnClearTime)));

            if (deadSince < 0f && now - checkpointShownAt < 2.5f)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(2.5f - (now - checkpointShownAt)));
                text.fontSize = Mathf.RoundToInt(28 * k);
                GUI.Label(new Rect(0, h * 0.2f, w, 40 * k), "Checkpoint", text);
                GUI.color = old;
            }
        }

        void DrawDeath(ChimeraHealth health, FeelConfig c, float t, float w, float h, float k)
        {
            float cover = Mathf.Max(0.1f, c.DeathCoverTime);
            // The burgundy wash comes up under the streaks and closes the last gaps.
            Fill(new Rect(0, 0, w, h), Fade(c.DeathColor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cover * 0.3f, cover, t))));
            // A band of blood along the top edge, then streaks running down from it at their own speeds.
            Fill(new Rect(0, 0, w, h * 0.06f * Mathf.Clamp01(t / (cover * 0.2f))), c.DeathDripColor);
            int n = Mathf.Max(4, c.DeathDrips);
            for (int i = 0; i < n; i++)
            {
                float a = Hash(i, 1), b = Hash(i, 2), d = Hash(i, 3);
                float width = w / n * Mathf.Lerp(0.8f, 2.4f, a);
                float x = (i + Hash(i, 4) - 0.5f) * w / n - width * 0.5f;
                float start = d * cover * 0.25f, run = cover * Mathf.Lerp(0.45f, 0.75f, b);
                float p = Mathf.Clamp01((t - start) / run);
                float length = Mathf.Pow(p, 1.7f) * (h + width); // slow start, then it pours
                if (length <= 0f) continue;
                var color = Color.Lerp(c.DeathDripColor, c.DeathColor * 0.7f, Hash(i, 5) * 0.6f);
                color.a = 1f;
                Fill(new Rect(x, 0, width, length), color);
                var old = GUI.color; // a rounded drop at the running end
                GUI.color = color;
                GUI.DrawTexture(new Rect(x - width * 0.2f, length - width * 0.7f, width * 1.4f, width * 1.4f), dot);
                GUI.color = old;
            }

            float shown = Mathf.Clamp01((t - cover - c.DeathButtonsDelay) / 0.4f);
            if (shown <= 0f) return;
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, shown);
            float cx = w * 0.5f, cy = h * 0.5f;
            title.font = c.DeathTitleFont;
            title.fontStyle = c.DeathTitleFont != null ? FontStyle.Normal : FontStyle.Bold; // fake bold smears a drawn font
            text.font = c.DeathTextFont;
            title.fontSize = Mathf.RoundToInt(c.DeathTitleSize * k);
            text.fontSize = Mathf.RoundToInt(c.DeathTextSize * k);
            GUI.Label(new Rect(0, cy - 120 * k, w, 70 * k), "YOU HAVE FALLEN", title);
            GUI.Label(new Rect(0, cy - 45 * k, w, 30 * k), "Respawn at the last checkpoint with half health. Either of you can press it.", text);
            float bw = 340 * k, bh = 100 * k, gap = 10 * k;
            bool clickable = shown >= 1f;
            if (OrnateGui.Button(new Rect(cx - bw - gap * 0.5f, cy + 30 * k, bw, bh), "RESPAWN", 34 * k, clickable))
                health.RequestRespawn();
            if (OrnateGui.Button(new Rect(cx + gap * 0.5f, cy + 30 * k, bw, bh), "EXIT TO MENU", 34 * k, clickable) && SessionController.Instance != null)
                SessionController.Instance.Disconnect();
            GUI.color = prev;
        }

        static float Hash(int i, int salt) => Mathf.Repeat(Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.5453f, 1f);
        static Color Fade(Color c, float alpha) { c.a *= Mathf.Clamp01(alpha); return c; }

        void Fill(Rect r, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Setup()
        {
            if (white == null) white = Texture2D.whiteTexture;
            if (dot == null)
            {
                const int size = 64;
                dot = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2(x - size / 2f + 0.5f, y - size / 2f + 0.5f).magnitude / (size / 2f);
                    dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 8f)));
                }
                dot.Apply();
            }
            title ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.85f, 0.8f) } };
            text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.85f, 0.8f) } };
        }
    }
}
