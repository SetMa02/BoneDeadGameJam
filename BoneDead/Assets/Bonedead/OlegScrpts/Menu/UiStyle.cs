using UnityEngine;

namespace Bonedead
{
    /// Look and click sound of every button, menu and in game: Assets/Bonedead/Resources/UiStyle.asset
    /// (made by the builder; loaded by name, so no scene needs a reference).
    [CreateAssetMenu(menuName = "Bonedead/UI Style")]
    public class UiStyle : ScriptableObject
    {
        [Tooltip("Frame art: up = the bright button, down = pressed / disabled (Art/UI/butt1.png, butt.png).")]
        public Texture2D ButtonUp, ButtonDown;
        public Font Font;
        public Color TextColor = new Color(0.93f, 0.86f, 0.8f);
        [Tooltip("One of these plays on every button click (Effects volume applies).")]
        public AudioClip[] Clicks;
        [Range(0f, 1f)] public float ClickVolume = 0.8f;
        [Tooltip("Loops all the time on the level (LevelAmbient); Master volume applies.")]
        public AudioClip Ambient;
        [Range(0f, 1f)] public float AmbientVolume = 0.5f;

        static UiStyle instance;
        static AudioSource source;

        public static UiStyle Get
        {
            get
            {
                if (instance == null) instance = Resources.Load<UiStyle>("UiStyle");
                return instance;
            }
        }

        public static void PlayClick()
        {
            var style = Get;
            if (style == null || style.Clicks == null || style.Clicks.Length == 0) return;
            var clip = style.Clicks[Random.Range(0, style.Clicks.Length)];
            if (clip == null) return;
            if (source == null)
            {
                source = new GameObject("UI click").AddComponent<AudioSource>(); // survives the scene change a click may start
                DontDestroyOnLoad(source.gameObject);
                source.spatialBlend = 0f;
                source.playOnAwake = false;
            }
            source.PlayOneShot(clip, style.ClickVolume * GameSettings.EffectsVolume);
        }
    }
}
