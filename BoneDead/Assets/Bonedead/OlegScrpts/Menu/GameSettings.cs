using UnityEngine;

namespace Bonedead
{
    /// Player options kept between runs (PlayerPrefs): master volume (everything) and effects volume (GameFeel sounds).
    public static class GameSettings
    {
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat("MasterVolume", 1f);
            set { PlayerPrefs.SetFloat("MasterVolume", Mathf.Clamp01(value)); AudioListener.volume = MasterVolume; }
        }

        public static float EffectsVolume
        {
            get => PlayerPrefs.GetFloat("EffectsVolume", 1f);
            set => PlayerPrefs.SetFloat("EffectsVolume", Mathf.Clamp01(value));
        }

        [RuntimeInitializeOnLoadMethod]
        static void Load() => AudioListener.volume = MasterVolume;
    }
}
