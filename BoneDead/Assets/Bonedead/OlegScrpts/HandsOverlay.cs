using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Static first-person hands drawn locally on every PC (nothing goes over the network).
    /// Both hands are always shown to both players, only while a session body exists.
    /// Lives on the HandsCanvas object (Screen Space Overlay + Canvas Scaler); tweak the fields in the Inspector.
    public class HandsOverlay : MonoBehaviour
    {
        [SerializeField] GameObject handsRoot;
        [SerializeField] Image leftImage;
        [SerializeField] Image rightImage;

        [Header("Left hand (bottom-left corner)")]
        public Sprite LeftHandSprite;
        [Tooltip("Height in reference pixels (Canvas Scaler 1920x1080). Width follows the image aspect.")]
        [Min(1f)] public float LeftHeight = 460f;
        [Tooltip("X: distance from the left screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 LeftOffset = new Vector2(80f, -40f);

        [Header("Right hand (bottom-right corner)")]
        public Sprite RightHandSprite;
        [Min(1f)] public float RightHeight = 460f;
        [Tooltip("X: distance from the right screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 RightOffset = new Vector2(80f, -40f);

        void Awake()
        {
            ApplyLayout();
            handsRoot.SetActive(false); // hidden in the connection menu
        }

        void Update()
        {
            var body = SharedBody.Instance;
            bool inSession = body != null && body.IsSpawned;
            if (handsRoot.activeSelf != inSession) handsRoot.SetActive(inSession);
        }

#if UNITY_EDITOR
        // Inspector edits show up immediately, in edit mode and in Play mode.
        // Deferred: UI layout may not be changed inside OnValidate itself.
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && leftImage != null && rightImage != null) ApplyLayout();
            };
        }
#endif

        public void ApplyLayout()
        {
            Place(leftImage, LeftHandSprite, LeftHeight, LeftOffset, isLeft: true);
            Place(rightImage, RightHandSprite, RightHeight, RightOffset, isLeft: false);
        }

        static void Place(Image image, Sprite sprite, float height, Vector2 offset, bool isLeft)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;

            var corner = new Vector2(isLeft ? 0f : 1f, 0f);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = new Vector2(isLeft ? offset.x : -offset.x, offset.y);

            float aspect = sprite != null ? sprite.rect.width / sprite.rect.height : 1f;
            rect.sizeDelta = new Vector2(height * aspect, height);
        }
    }
}
