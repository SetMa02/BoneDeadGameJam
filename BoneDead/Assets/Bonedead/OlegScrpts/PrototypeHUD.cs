using UnityEngine;
using UnityEngine.InputSystem;

namespace Bonedead
{
    /// Temporary IMGUI menu and HUD (English). Reads only published server state.
    public class PrototypeHUD : MonoBehaviour
    {
        [SerializeField] SessionController session;
        [SerializeField] LocalInputReader input;

        bool showDebug = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-debugHud") >= 0; // test aid
        GUIStyle big, centered, comboStyle;

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) showDebug = !showDebug;
        }

        void OnGUI()
        {
            big ??= new GUIStyle(GUI.skin.label) { fontSize = 32, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            centered ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };

            var body = SharedBody.Instance;
            if (!session.IsRunning) DrawMenu();
            else if (body == null || !body.IsSpawned) DrawConnecting();
            else DrawSession(body);
        }

        void DrawMenu()
        {
            GUILayout.BeginArea(new Rect(20, 20, 380, 260), GUI.skin.box);
            GUILayout.Label("BONEDEAD - LAN prototype");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Host IP", GUILayout.Width(60));
            session.Address = GUILayout.TextField(session.Address);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("UDP port", GUILayout.Width(60));
            session.Port = GUILayout.TextField(session.Port);
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            if (GUILayout.Button("Host (Left Half, P1)")) session.StartHost();
            if (GUILayout.Button("Join (Right Half, P2)")) session.StartClient();
            GUILayout.Space(6);
            if (!string.IsNullOrEmpty(session.Status)) GUILayout.Label(session.Status);
            GUILayout.EndArea();

            DrawWalkMode(new Rect(20, 290, 380, 80), session.SimpleWalk, canChange: true,
                "Applies when you Host; can be changed in game (Esc).");
        }

        // Host-only switch between the simple walk and the original take-turns walk.
        void DrawWalkMode(Rect area, bool simple, bool canChange, string hint)
        {
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Walk mode" + (canChange ? "" : " (host decides)"));
            GUI.enabled = canChange;
            bool now = GUILayout.Toggle(simple, simple
                ? " SIMPLE: walk while both HOLD the same W/S"
                : " ORIGINAL: take turns P1, P2, P1...");
            GUI.enabled = true;
            if (now != simple) session.SetSimpleWalk(now);
            GUILayout.Label(hint);
            GUILayout.EndArea();
        }

        void DrawConnecting()
        {
            GUILayout.BeginArea(new Rect(20, 20, 380, 90), GUI.skin.box);
            GUILayout.Label($"Connecting to {session.Address}:{session.Port} ...");
            if (GUILayout.Button("Cancel")) session.Disconnect();
            GUILayout.EndArea();
        }

        // Temporary shared bars bottom-centre: HP (red), mana (blue) under it, magic shield (violet, if any) above.
        void DrawHealth()
        {
            var health = ChimeraHealth.Instance;
            if (health == null) return;
            float w = Screen.width * 0.25f, x = (Screen.width - w) / 2f, y = Screen.height - 40f;
            Bar(new Rect(x, y, w, 14f), health.HealthRatio, new Color(0.75f, 0.1f, 0.1f));
            Bar(new Rect(x, y + 17f, w, 8f), health.ManaRatio, new Color(0.2f, 0.45f, 1f));
            GUI.Label(new Rect(x, y - 46f, w, 20f), $"HP {health.Health.Value:0}/{health.MaxHealth:0}   MP {health.Mana.Value:0}/{health.MaxMana:0}" +
                (health.MagicShield.Value > 0f ? $"   shield {health.MagicShield.Value:0}" : ""));
            if (health.MagicShield.Value > 0f) Bar(new Rect(x, y - 24f, w, 4f), Mathf.Clamp01(health.MagicShield.Value / health.MaxHealth), new Color(0.65f, 0.35f, 1f));
            DrawSpells(health, x, y, w);
        }

        // Temporary: each book hand's selected spell and its cost; screen edge glows while a ward or a heal is on.
        void DrawSpells(ChimeraHealth health, float x, float y, float w)
        {
            var inventory = InventoryNetwork.Instance;
            if (inventory == null) return;
            string line = "";
            bool healing = false;
            foreach (var side in new[] { Side.Left, Side.Right })
            {
                var spell = inventory.SelectedSpell(side);
                if (spell == null) continue;
                bool mine = side == session.LocalSide;
                line += $"{(line.Length > 0 ? "   |   " : "")}{(side == Side.Left ? "L" : "R")} book: {spell.DisplayName} {spell.ManaCost:0} MP {SpellCombo.Arrows(spell.Combo)}" +
                        (mine ? (health.Mana.Value < spell.ManaCost ? " (no mana)" : "") + "  [hold LMB + WASD, RMB next]" : "");
                if (mine) DrawCombo(spell, Screen.width * 0.5f, Screen.height * 0.5f);
                healing |= spell.Kind == SpellKind.Heal && inventory.ActionOf(side) == HandAction.Strike;
            }
            if (line.Length > 0) GUI.Label(new Rect(x - w * 0.5f, y - 68f, w * 2f, 20f), line, centered);
            if (health.BarrierActive) Edge(new Color(0.65f, 0.35f, 1f, 0.35f));
            if (healing) Edge(new Color(0.3f, 1f, 0.4f, 0.3f));
        }

        // The combo being typed, Helldivers-style, in the centre of the screen: typed keys bright green, a wrong key flashes red.
        void DrawCombo(SpellConfig spell, float cx, float cy)
        {
            var reader = HandInputReader.Local;
            if (reader == null || !reader.ComboActive || string.IsNullOrEmpty(spell.Combo)) return;
            comboStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 64, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            string arrows = SpellCombo.Arrows(spell.Combo);
            const float cell = 72f, height = 90f;
            float left = cx - cell * arrows.Length * 0.5f;
            bool failed = Time.unscaledTimeAsDouble - reader.Combo.FailTime < 0.3;
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.DrawTexture(new Rect(left - 12f, cy - height * 0.5f, cell * arrows.Length + 24f, height), Texture2D.whiteTexture);
            for (int i = 0; i < arrows.Length; i++)
            {
                var cellRect = new Rect(left + i * cell, cy - height * 0.5f, cell, height);
                GUI.color = new Color(0f, 0f, 0f, 0.9f); // shadow keeps the arrow readable on any background
                GUI.Label(new Rect(cellRect.x + 3f, cellRect.y + 3f, cell, height), arrows[i].ToString(), comboStyle);
                GUI.color = failed ? new Color(1f, 0.25f, 0.2f) : i < reader.Combo.Progress ? new Color(0.35f, 1f, 0.35f) : new Color(0.45f, 0.72f, 0.45f);
                GUI.Label(cellRect, arrows[i].ToString(), comboStyle);
            }
            GUI.color = old;
        }

        static void Edge(Color c)
        {
            const float t = 14f;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - t, Screen.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, 0, t, Screen.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(Screen.width - t, 0, t, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Bar(Rect r, float fill, Color c)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * fill, r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        void DrawSession(SharedBody body)
        {
            var hud = body.Hud.Value;
            double now = body.ServerNow;
            bool left = session.LocalSide == Side.Left;
            DrawHealth();

            if (input.InventoryOpen)
            {
                // The inventory takes the top of the screen; keep just the walking info, out of its way.
                string step = hud.TogetherMode ? "Step: HOLD W/S together"
                    : $"Next step: {(hud.Expected == Side.None ? "Either" : hud.Expected.ToString())}{(hud.Expected == Side.None || hud.Expected == session.LocalSide ? " <- you" : "")}";
                GUI.Label(new Rect(20, Screen.height - 54, 600, 24), $"{step}   speed x{hud.Multiplier:0.00}   (inventory open: W/S and turning still work)");
                if (hud.TurnConflict) GUI.Label(new Rect(0, Screen.height * 0.75f, Screen.width, 50), "TURN CONFLICT", big);
                else if (hud.StallUntil > now) GUI.Label(new Rect(0, Screen.height * 0.75f, Screen.width, 50), "STALL", big);
                if (showDebug) DrawDebug(body, hud);
                return;
            }

            GUILayout.BeginArea(new Rect(20, 20, 360, 270), GUI.skin.box);
            GUILayout.Label(left ? "You: LEFT HALF (P1)" : "You: RIGHT HALF (P2)");
            GUILayout.Label(left ? "W/S: step   A: turn left" : "W/S: step   D: turn right");
            GUILayout.Label(left ? "Mouse: move LEFT hand" : "Mouse: move RIGHT hand");
            GUILayout.Label("LMB: use item   Tab: inventory   E: pick up");
            GUILayout.Label(hud.SessionActive ? "Connected" : "Waiting for partner");
            if (hud.SessionActive)
            {
                if (hud.TogetherMode)
                    GUILayout.Label("Step: HOLD W/S together with partner");
                else
                {
                    string next = hud.Expected == Side.None ? "Either" : hud.Expected == Side.Left ? "Left" : "Right";
                    bool mine = hud.Expected == Side.None || hud.Expected == session.LocalSide;
                    GUILayout.Label($"Next step: {next}{(mine ? "  <- you" : "")}");
                }

                float remaining = Mathf.Clamp01((float)(hud.ChainDeadline - now) / body.Config.CadenceWindow);
                float multiplier = remaining > 0f ? hud.Multiplier : 1f;
                GUILayout.Label($"Rhythm [{new string('|', Mathf.RoundToInt(remaining * 20)).PadRight(20, '.')}]  speed x{multiplier:0.00}");
            }
            GUILayout.Label(input.CursorReleased ? "Esc: resume control" : "Esc: release cursor");
            if (input.CursorReleased && GUILayout.Button("Disconnect")) session.Disconnect();
            GUILayout.EndArea();

            if (session.IsHost)
                DrawWalkMode(new Rect(20, 300, 360, 80), hud.TogetherMode, canChange: input.CursorReleased,
                    input.CursorReleased ? "Click to switch for both players" : "Esc, then click to switch");
            else
                DrawWalkMode(new Rect(20, 300, 360, 80), hud.TogetherMode, canChange: false, "Only the host can switch it");

            if (hud.TurnConflict) GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 50), "TURN CONFLICT", big);
            else if (hud.StallUntil > now) GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 50), "STALL", big);

            if (showDebug) DrawDebug(body, hud);
            else GUI.Label(new Rect(20, Screen.height - 30, 200, 24), "F1: debug");
        }

        void DrawDebug(SharedBody body, BodyHudState hud)
        {
            var p = body.transform.position;
            GUILayout.BeginArea(new Rect(Screen.width - 340, input.InventoryOpen ? Screen.height - 250 : 20, 320, 220), GUI.skin.box);
            GUILayout.Label($"pos ({p.x:0.00}, {p.y:0.00}, {p.z:0.00})  yaw {body.transform.eulerAngles.y:0.0}");
            GUILayout.Label($"expected {hud.Expected}  stepping {hud.Stepping}");
            GUILayout.Label($"accepted {hud.AcceptedCount} (last seq {hud.LastAcceptedSeq})  rejected {hud.RejectCount}");
            GUILayout.Label($"last reject: {hud.LastReject}");
            GUILayout.Label($"server time {body.ServerNow:0.00}");
            var hands = HandsNetwork.Instance;
            if (hands != null)
            {
                var l = hands.LeftPose.Value; var r = hands.RightPose.Value;
                GUILayout.Label($"hand L ({l.Pose.x:0.00},{l.Pose.y:0.00}) #{l.Seq}  R ({r.Pose.x:0.00},{r.Pose.y:0.00}) #{r.Seq}");
                var inv = InventoryNetwork.Instance;
                if (inv != null) GUILayout.Label($"items L {inv.HandItem(Side.Left)} {inv.LeftAction.Value}  R {inv.HandItem(Side.Right)} {inv.RightAction.Value}");
            }
            GUILayout.EndArea();
        }
    }
}
