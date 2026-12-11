using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Draws both first-person hands locally on every PC from the shared hand states (PNG never goes
    /// over the network). Own hand: local input, drawn immediately. Partner's hand: server-confirmed
    /// poses, snapshot-interpolated on the server timeline. Shown only while a session body exists.
    /// Lives on HandsCanvas (Screen Space Overlay + Canvas Scaler); tweak the fields in the Inspector.
    public class HandsOverlay : MonoBehaviour
    {
        [SerializeField] GameObject handsRoot;
        [SerializeField] Image leftImage;
        [SerializeField] Image rightImage;
        [SerializeField] HandInputReader input;

        [Header("Left hand (bottom-left corner, P1)")]
        public Sprite LeftHandSprite;
        [Tooltip("Height in reference pixels (Canvas Scaler 1920x1080). Width follows the image aspect.")]
        [Min(1f)] public float LeftHeight = 460f;
        [Tooltip("Rest position. X: distance from the left screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 LeftOffset = new Vector2(80f, -40f);
        [Tooltip("Rest rotation in degrees (positive = counter-clockwise).")]
        public float LeftRotation;

        [Header("Right hand (bottom-right corner, P2)")]
        public Sprite RightHandSprite;
        [Min(1f)] public float RightHeight = 460f;
        [Tooltip("Rest position. X: distance from the right screen edge (positive = toward center). Y: up from the bottom edge (negative = lower).")]
        public Vector2 RightOffset = new Vector2(80f, -40f);
        public float RightRotation;

        HandsNetwork boundHands;
        PoseInterpolator leftSamples, rightSamples;

        void Awake()
        {
            double holdGap = 2.0 / input.Config.SendRate;
            leftSamples = new PoseInterpolator(holdGap);
            rightSamples = new PoseInterpolator(holdGap);
            ApplyLayout();
            handsRoot.SetActive(false); // hidden in the connection menu
        }

        void LateUpdate()
        {
            var hands = HandsNetwork.Instance;
            bool inSession = hands != null && hands.IsSpawned;
            if (handsRoot.activeSelf != inSession) handsRoot.SetActive(inSession);
            Bind(hands);
            if (!inSession) return;

            double renderTime = hands.NetworkManager.ServerTime.Time - input.Config.InterpolationDelay;
            Draw(Side.Left, leftImage, LeftOffset, LeftRotation, leftSamples, renderTime);
            Draw(Side.Right, rightImage, RightOffset, RightRotation, rightSamples, renderTime);
        }

        void Bind(HandsNetwork hands)
        {
            if (hands == boundHands) return;
            if (boundHands != null) boundHands.PoseChanged -= OnPoseChanged;
            boundHands = hands;
            leftSamples.Clear();
            rightSamples.Clear();
            if (hands == null) return;
            hands.PoseChanged += OnPoseChanged;
            // Seed with the current states: changes before we subscribed would otherwise be missed.
            OnPoseChanged(Side.Left, hands.LeftPose.Value);
            OnPoseChanged(Side.Right, hands.RightPose.Value);
        }

        void OnDestroy()
        {
            if (boundHands != null) boundHands.PoseChanged -= OnPoseChanged;
        }

        void OnPoseChanged(Side side, HandPoseState state) =>
            (side == Side.Left ? leftSamples : rightSamples).Add(state.ServerTime, state.Pose);

        void Draw(Side side, Image image, Vector2 restOffset, float restRotation, PoseInterpolator samples, double renderTime)
        {
            bool own = side == SessionController.Instance.LocalSide && input.Driving;
            Vector2 pose = own ? input.LocalPose : samples.Sample(renderTime, Vector2.zero);

            var cfg = input.Config;
            bool isLeft = side == Side.Left;
            var rect = image.rectTransform;
            Vector2 rest = new Vector2(isLeft ? restOffset.x : -restOffset.x, restOffset.y);
            rect.anchoredPosition = PoseToScreen(pose, rest, rect.sizeDelta, isLeft, cfg.MinVisibleFraction);
            rect.localEulerAngles = new Vector3(0f, 0f, restRotation - pose.x * cfg.MaxTilt);
        }

        // Pose 0 = rest; pose ±1 = the screen edge on that side, so the hand can reach the whole screen.
        // Edges are where only `visible` of the image is still inside the canvas.
        Vector2 PoseToScreen(Vector2 pose, Vector2 rest, Vector2 size, bool isLeft, float visible)
        {
            Vector2 parent = ((RectTransform)handsRoot.transform).rect.size;
            float hidden = 1f - visible;
            Vector2 min = isLeft
                ? new Vector2(-size.x * hidden, -size.y * hidden)                         // pivot at left edge
                : new Vector2(-(parent.x - size.x * visible), -size.y * hidden);          // pivot at right edge
            Vector2 max = isLeft
                ? new Vector2(parent.x - size.x * visible, parent.y - size.y * visible)
                : new Vector2(size.x * hidden, parent.y - size.y * visible);
            rest = Vector2.Max(min, Vector2.Min(max, rest));
            return new Vector2(Axis(pose.x, rest.x, min.x, max.x), Axis(pose.y, rest.y, min.y, max.y));
        }

        static float Axis(float t, float rest, float min, float max) =>
            t >= 0f ? Mathf.Lerp(rest, max, t) : Mathf.Lerp(rest, min, -t);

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
            Place(leftImage, LeftHandSprite, LeftHeight, LeftOffset, LeftRotation, isLeft: true);
            Place(rightImage, RightHandSprite, RightHeight, RightOffset, RightRotation, isLeft: false);
        }

        static void Place(Image image, Sprite sprite, float height, Vector2 offset, float rotation, bool isLeft)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
            image.raycastTarget = false;

            var corner = new Vector2(isLeft ? 0f : 1f, 0f);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = new Vector2(isLeft ? offset.x : -offset.x, offset.y);
            rect.localEulerAngles = new Vector3(0f, 0f, rotation);

            float aspect = sprite != null ? sprite.rect.width / sprite.rect.height : 1f;
            rect.sizeDelta = new Vector2(height * aspect, height);
        }
    }
}
