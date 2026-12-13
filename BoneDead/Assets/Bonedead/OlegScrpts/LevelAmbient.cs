using UnityEngine;

namespace Bonedead
{
    /// The level's ambient sound, looping from the start (clip and volume: Resources/UiStyle.asset).
    public class LevelAmbient : MonoBehaviour
    {
        void Start()
        {
            var style = UiStyle.Get;
            if (style == null || style.Ambient == null) return;
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = style.Ambient;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = style.AmbientVolume;
            source.Play();
            Debug.Log($"[Bonedead] Ambient {style.Ambient.name} playing");
        }
    }
}
