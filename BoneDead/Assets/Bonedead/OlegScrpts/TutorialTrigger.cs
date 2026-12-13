using UnityEngine;

namespace Bonedead
{
    /// A tutorial picture: drop Assets/Bonedead/TutorialTrigger.prefab into the scene, drag an image into
    /// Picture and size the box. When the chimera walks in, the picture appears; after CloseAfter seconds E
    /// closes it. Each trigger shows once per session. Purely local: each PC shows and closes its own copy.
    [RequireComponent(typeof(BoxCollider))]
    public class TutorialTrigger : MonoBehaviour
    {
        [Tooltip("The tutorial picture: drag any image from the project here.")]
        public Texture2D Picture;
        [Tooltip("Seconds before E can close it.")]
        public float CloseAfter = 2f;
        [Tooltip("The largest share of the screen the picture may take.")]
        [Range(0.2f, 1f)] public float ScreenShare = 0.8f;

        /// The one on this PC's screen now.
        public static TutorialTrigger Current { get; private set; }

        BoxCollider box;
        BoxCollider Box => box != null ? box : box = GetComponent<BoxCollider>();
        Object seenIn; // the session (its body) this one was shown in; a new session shows it again
        float shownAt;
        GUIStyle hint;

        void Awake()
        {
            Box.isTrigger = true;
            gameObject.layer = 2; // Ignore Raycast: never blocks sight lines, swords or fireballs
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void Update()
        {
            var body = SharedBody.Instance;
            if (body == null || !body.IsSpawned) { OnDisable(); return; }
            if (Checkpoint.BoxContains(Box, body.transform.position + Vector3.up)) Show(body, Time.unscaledTime);
        }

        /// Puts the picture up, unless another is up or this one was already seen in this session.
        public bool Show(Object session, float now)
        {
            if (Current != null || Picture == null || seenIn == session) return false;
            seenIn = session;
            shownAt = now;
            Current = this;
            return true;
        }

        /// Takes it down once it has been up for CloseAfter seconds.
        public bool Close(float now)
        {
            if (Current != this || now - shownAt < CloseAfter) return false;
            Current = null;
            return true;
        }

        void OnGUI()
        {
            if (Current != this) return;
            GUI.depth = -50; // over the HUD and the inventory, under the death screen
            float fit = Mathf.Min(Screen.width * ScreenShare / Picture.width, Screen.height * ScreenShare / Picture.height);
            var rect = new Rect(0f, 0f, Picture.width * fit, Picture.height * fit);
            rect.center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            // Dim the level and HUD so the picture and the hint read clearly.
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill,
                true, 0f, new Color(0f, 0f, 0f, 0.75f), 0f, 0f);
            GUI.DrawTexture(rect, Picture);
            if (Time.unscaledTime - shownAt < CloseAfter) return;

            if (hint == null)
            {
                var font = UiStyle.Get != null ? UiStyle.Get.Font : null;
                hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = font };
            }
            hint.fontSize = Screen.height / 30;
            float height = Screen.height / 18f;
            var line = new Rect(0f, Mathf.Min(rect.yMax, Screen.height - height), Screen.width, height);
            hint.normal.textColor = Color.white;
            GUI.Label(line, "E — закрыть", hint);
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.12f);
            Gizmos.DrawCube(Box.center, Box.size);
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(Box.center, Box.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
