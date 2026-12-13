using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Bonedead
{
    /// The films before the menu (Assets/Bonedead/Resources/Intro.mp4, then Cutscene.mp4): once per game start,
    /// over the main menu, right after the Unity logo. Any key or mouse click skips the one playing.
    public class IntroVideo : MonoBehaviour
    {
        static readonly string[] Films = { "Intro", "Cutscene" };

        VideoPlayer player;
        AspectRatioFitter fitter;
        RawImage film;
        int next;

        [RuntimeInitializeOnLoadMethod]
        static void Play()
        {
            var args = System.Environment.GetCommandLineArgs(); // -host / -join go straight to the level
            if (SceneManager.GetActiveScene().name != MenuLaunch.MenuScene
                || System.Array.IndexOf(args, "-host") >= 0 || System.Array.IndexOf(args, "-join") >= 0) return;

            // A canvas over everything: black, the film keeping its shape, and no clicks reach the menu.
            var canvas = new GameObject("IntroVideo", typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var black = new GameObject("Black", typeof(Image));
            black.transform.SetParent(canvas.transform, false);
            black.GetComponent<Image>().color = Color.black;
            Stretch(black);
            var screen = new GameObject("Film", typeof(RawImage), typeof(AspectRatioFitter));
            screen.transform.SetParent(canvas.transform, false);
            Stretch(screen);
            var fitter = screen.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var intro = canvas.gameObject.AddComponent<IntroVideo>();
            var video = intro.player = canvas.gameObject.AddComponent<VideoPlayer>();
            intro.fitter = fitter;
            intro.film = screen.GetComponent<RawImage>();
            video.playOnAwake = false;
            video.loopPointReached += _ => intro.End();
            video.errorReceived += (_, message) => { Debug.LogWarning($"[Bonedead] Intro failed: {message}"); intro.End(); };
            video.prepareCompleted += v =>
            {
                for (ushort i = 0; i < v.audioTrackCount; i++) v.SetDirectAudioVolume(i, GameSettings.MasterVolume);
                v.Play();
            };
            intro.Next();
        }

        // Starts the next film, or takes the screen down when there is none left.
        void Next()
        {
            VideoClip clip = null;
            while (clip == null && next < Films.Length) clip = Resources.Load<VideoClip>(Films[next++]);
            if (clip == null) { Destroy(gameObject); return; }

            if (player.targetTexture != null) player.targetTexture.Release();
            var texture = new RenderTexture((int)clip.width, (int)clip.height, 0);
            texture.Create();
            Graphics.Blit(Texture2D.blackTexture, texture); // black until the first frame arrives
            fitter.aspectRatio = (float)clip.width / clip.height;
            film.texture = player.targetTexture = texture;
            player.clip = clip;
            player.Prepare();
            Debug.Log($"[Bonedead] Video {clip.name} started");
        }

        static void Stretch(GameObject go)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame
                || mouse != null && (mouse.leftButton.wasReleasedThisFrame || mouse.rightButton.wasReleasedThisFrame)) End();
        }

        void End()
        {
            Debug.Log("[Bonedead] Video over");
            player.Stop();
            Next();
        }
    }
}
