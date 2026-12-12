using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// Arcane Barrier on screen (both PCs, from the server's BarrierActive): the MagicSheild frame over the
    /// whole view, breathing and swaying, with violet flames rising off it all round. Fades in and out;
    /// a hit on the ward flares it up. Drawn behind the HUD and the inventory.
    public class BarrierVignette : MonoBehaviour
    {
        struct Flame { public Vector2 Position, Velocity; public float Age, Life, Size, Phase; public Color Color; }

        [Tooltip("Assets/Sprites/MagicSheild.png: stretched over the whole screen. Empty = a plain violet edge.")]
        [SerializeField] Texture2D frame;
        [SerializeField] float fadeTime = 0.35f;
        [Tooltip("How much the frame breathes in and out (px on a 720p screen) and how fast.")]
        [SerializeField] float breathe = 8f;
        [SerializeField] float breatheRate = 1.6f;
        [Tooltip("Flames per second all round the frame (at full strength).")]
        [SerializeField] float flameRate = 220f;
        [Tooltip("Depth of the band they rise from, as a share of the screen height (the frame's own thickness).")]
        [SerializeField] float bandDepth = 0.12f;
        [SerializeField] Vector2 flameSize = new Vector2(14f, 42f);
        [SerializeField] Vector2 flameLife = new Vector2(0.5f, 1.1f);
        [SerializeField] float riseSpeed = 70f;
        [SerializeField] Color flameColor = new Color(0.7f, 0.35f, 1f, 0.9f);
        [SerializeField] Color flameHot = new Color(1f, 0.88f, 1f, 1f);

        readonly List<Flame> flames = new List<Flame>();
        Texture2D dot;
        float shown, flare, spawnDebt;

        void OnEnable() => GameFeel.Played += OnFeel;
        void OnDisable() => GameFeel.Played -= OnFeel;

        void OnFeel(FeelCue cue, Vector3 at, Side side, float strength)
        {
            if (cue == FeelCue.BarrierHit) flare = 1f;
        }

        void Update()
        {
            var health = ChimeraHealth.Instance;
            bool active = health != null && health.IsSpawned && health.BarrierActive;
            float dt = Time.deltaTime;
            shown = Mathf.MoveTowards(shown, active ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
            flare = Mathf.MoveTowards(flare, 0f, dt * 2.5f);

            float k = Screen.height / 720f;
            spawnDebt += flameRate * (shown + flare * 2f) * dt;
            for (; spawnDebt >= 1f; spawnDebt -= 1f) flames.Add(NewFlame(k));
            for (int i = flames.Count - 1; i >= 0; i--)
            {
                var f = flames[i];
                f.Age += dt;
                if (f.Age >= f.Life) { flames.RemoveAt(i); continue; }
                f.Velocity.x += Mathf.Sin((f.Age * 6f + f.Phase) * Mathf.PI) * 60f * k * dt; // flicker side to side
                f.Position += f.Velocity * dt;
                flames[i] = f;
            }
            if (flames.Count > 600) flames.RemoveRange(0, flames.Count - 600);
        }

        // A spot inside the frame band (top, bottom, left or right, by their length), rising up the screen.
        Flame NewFlame(float k)
        {
            float w = Screen.width, h = Screen.height, band = bandDepth * h;
            float d = Random.Range(0.4f, 1.3f) * band; // mostly along the inner edge, where they show against the view
            float along = Random.Range(0f, 2f * (w + h));
            Vector2 p = along < w ? new Vector2(along, d)
                      : along < 2f * w ? new Vector2(along - w, h - d)
                      : along < 2f * w + h ? new Vector2(d * 0.85f, along - 2f * w)
                      : new Vector2(w - d * 0.85f, along - 2f * w - h);
            return new Flame
            {
                Position = p,
                Velocity = new Vector2(Random.Range(-15f, 15f), -riseSpeed * Random.Range(0.6f, 1.4f)) * k, // GUI y grows down
                Life = Random.Range(flameLife.x, flameLife.y),
                Size = Random.Range(flameSize.x, flameSize.y) * k,
                Phase = Random.value * 2f,
                Color = Color.Lerp(flameColor, flameHot, Random.value),
            };
        }

        void OnGUI()
        {
            GUI.depth = 10; // behind the HUD and the inventory (depth 0); set on every event, not only Repaint
            if (Event.current.type != EventType.Repaint || shown <= 0f && flames.Count == 0) return;
            float k = Screen.height / 720f, t = Time.time;
            float strength = Mathf.Clamp01(shown + flare * 0.5f);
            var old = GUI.color;
            if (frame != null)
            {
                // Two layers: the frame swaying a little, and a breathing copy over it - the flames seem to move.
                float sway = Mathf.Sin(t * 1.3f) * 3f * k;
                GUI.color = new Color(1f, 1f, 1f, strength * (0.85f + 0.15f * Mathf.Sin(t * 3.1f)));
                GUI.DrawTexture(new Rect(sway, 0f, Screen.width, Screen.height), frame, ScaleMode.StretchToFill, true);
                float grow = (breathe * (0.5f + 0.5f * Mathf.Sin(t * breatheRate * Mathf.PI * 2f)) + flare * 14f) * k;
                GUI.color = new Color(1f, 1f, 1f, strength * (0.35f + 0.4f * flare));
                GUI.DrawTexture(new Rect(-grow - sway, -grow, Screen.width + 2f * grow, Screen.height + 2f * grow), frame, ScaleMode.StretchToFill, true);
            }
            else
            {
                GUI.color = new Color(0.65f, 0.35f, 1f, 0.35f * strength);
                float e = 14f;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, e), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, Screen.height - e, Screen.width, e), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, 0, e, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - e, 0, e, Screen.height), Texture2D.whiteTexture);
            }

            dot ??= SoftDot();
            foreach (var f in flames)
            {
                float life = f.Age / f.Life;
                float size = f.Size * (1f - life * 0.7f);
                var c = f.Color;
                c.a *= Mathf.Sin(life * Mathf.PI) * Mathf.Max(strength, 0.3f); // swells in, burns out
                GUI.color = c;
                GUI.DrawTexture(new Rect(f.Position.x - size * 0.35f, f.Position.y - size, size * 0.7f, size * 1.6f), dot); // a tall licking flame
            }
            GUI.color = old;
        }

        // Round white dot with a soft edge, made once at runtime (no asset needed).
        static Texture2D SoftDot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - (n - 1) * 0.5f, y - (n - 1) * 0.5f).magnitude / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - r);
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }
    }
}
