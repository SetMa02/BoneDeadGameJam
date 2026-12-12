using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Bonedead
{
    /// One scene object ("GameTuning") with sliders for the fight: enemy damage and detection radius,
    /// sword and fireball damage. The values are written into the config assets the server reads live,
    /// so moving a slider (Inspector, or F5 in game on the host) takes effect at once.
    public class GameTuning : MonoBehaviour
    {
        [SerializeField] ZombieConfig zombie;
        [SerializeField] HarpyConfig harpy;
        [SerializeField] ItemBehaviourConfig sword;
        [SerializeField] SpellConfig fireball;
        [SerializeField] WitchConfig witch;

        [Header("Zombie")]
        [Tooltip("Damage of one zombie blow.")]
        [Range(0f, 60f)] public float ZombieDamage = 15f;
        [Tooltip("Metres: closer than this and the zombie notices you and comes.")]
        [Range(1f, 30f)] public float ZombieDetection = 5f;

        [Header("Harpy")]
        [Range(0f, 60f)] public float HarpyDamage = 12f;
        [Tooltip("Metres: the harpy notices you this close if she can see you.")]
        [Range(1f, 30f)] public float HarpyDetection = 12f;

        [Header("Witch")]
        [Tooltip("Damage of one purple fireball (the shield does not stop it; Arcane Barrier soaks it).")]
        [Range(0f, 60f)] public float WitchDamage = 12f;
        [Tooltip("Metres: she starts shooting this close if she can see you.")]
        [Range(1f, 30f)] public float WitchDetection = 14f;

        [Header("Players")]
        [Tooltip("Damage of a full-power sword swing (weak swings do less).")]
        [Range(1f, 100f)] public float SwordDamage = 35f;
        [Range(1f, 200f)] public float FireballDamage = 60f;

        bool panel;

        void Awake()
        {
            panel = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-tuningOpen") >= 0; // test aid
            Apply();
        }

        void OnValidate() => Apply();

        public void Apply()
        {
            if (zombie != null)
            {
                zombie.AttackDamage = ZombieDamage;
                zombie.DetectionRadius = ZombieDetection;
                zombie.LoseTargetRadius = Mathf.Max(zombie.LoseTargetRadius, ZombieDetection + 1f); // else it gives up at once
            }
            if (harpy != null)
            {
                harpy.AttackDamage = HarpyDamage;
                harpy.DetectionRadius = HarpyDetection;
                harpy.LoseTargetRadius = Mathf.Max(harpy.LoseTargetRadius, HarpyDetection + 1f);
            }
            if (witch != null)
            {
                witch.DetectionRadius = WitchDetection;
                witch.LoseTargetRadius = Mathf.Max(witch.LoseTargetRadius, WitchDetection + 1f);
                if (witch.Bolt != null) witch.Bolt.BlastDamage = WitchDamage;
            }
            if (sword != null) sword.MaxDamage = Mathf.Max(SwordDamage, sword.MinDamage);
            if (fireball != null) fireball.BlastDamage = FireballDamage;
#if UNITY_EDITOR
            foreach (var asset in new Object[] { zombie, harpy, sword, fireball, witch, witch != null ? witch.Bolt : null })
                if (asset != null) UnityEditor.EditorUtility.SetDirty(asset);
#endif
        }

        void Update()
        {
            if (Keyboard.current != null && Application.isFocused && Keyboard.current.f5Key.wasPressedThisFrame) panel = !panel;
        }

        // Only the host's values matter: the server runs the enemies and the hits.
        void OnGUI()
        {
            if (!panel) return;
            var nm = NetworkManager.Singleton;
            bool canEdit = nm == null || !nm.IsListening || nm.IsServer;
            GUILayout.BeginArea(new Rect(Screen.width - 330, 170, 320, 370), GUI.skin.box); // under the P2 weapon slot
            GUILayout.Label(canEdit ? "Tuning (F5 close, Esc frees the mouse)" : "Tuning: only the host can change these");
            GUI.enabled = canEdit;
            GUI.changed = false;
            ZombieDamage = Slider("Zombie damage", ZombieDamage, 0f, 60f);
            ZombieDetection = Slider("Zombie detection, m", ZombieDetection, 1f, 30f);
            HarpyDamage = Slider("Harpy damage", HarpyDamage, 0f, 60f);
            HarpyDetection = Slider("Harpy detection, m", HarpyDetection, 1f, 30f);
            WitchDamage = Slider("Witch fireball damage", WitchDamage, 0f, 60f);
            WitchDetection = Slider("Witch detection, m", WitchDetection, 1f, 30f);
            SwordDamage = Slider("Sword damage (full swing)", SwordDamage, 1f, 100f);
            FireballDamage = Slider("Fireball damage", FireballDamage, 1f, 200f);
            GUI.enabled = true;
            GUILayout.EndArea();
            if (GUI.changed) Apply();
        }

        static float Slider(string label, float value, float min, float max)
        {
            GUILayout.Label($"{label}: {value:0.#}");
            return Mathf.Round(GUILayout.HorizontalSlider(value, min, max) * 2f) / 2f;
        }
    }
}
