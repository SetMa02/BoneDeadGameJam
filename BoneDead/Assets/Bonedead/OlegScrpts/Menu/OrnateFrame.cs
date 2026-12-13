using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// The ornate frame of Art/UI/butt*.png stretched to any width without bending its ornaments:
    /// corners and the centre diamonds stay 1:1 (scaled by the height), only the plain bars between them stretch.
    /// Draws itself with five pieces made on enable (not saved in the scene), behind the other children.
    [ExecuteAlways, RequireComponent(typeof(RectTransform))]
    public class OrnateFrame : MonoBehaviour
    {
        // Measured on the 1254 px frame PNGs: left cap | bar | centre diamond | bar | right cap, and the frame's height (with glow).
        static readonly float[] Columns = { 38f, 360f, 565f, 690f, 895f, 1227f };
        const float Bottom = 45f, Top = 1217f, ArtSize = 1254f;
        static readonly Dictionary<(Texture2D, int), Sprite> cache = new Dictionary<(Texture2D, int), Sprite>();

        [SerializeField] Texture2D source;
        [SerializeField] Color tint = Color.white;
        readonly Image[] pieces = new Image[5];

        public Texture2D Source { get => source; set { source = value; Apply(); } }
        public Color Tint { get => tint; set { tint = value; Apply(); } }

        void OnEnable() => Apply();

        void OnDisable()
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] == null) continue;
                if (Application.isPlaying) Destroy(pieces[i].gameObject); else DestroyImmediate(pieces[i].gameObject);
                pieces[i] = null;
            }
        }

        void OnRectTransformDimensionsChange() => Layout();

        void Apply()
        {
            if (!isActiveAndEnabled || source == null) return;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] == null)
                {
                    var go = new GameObject($"Frame{i}", typeof(RectTransform), typeof(Image)) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
                    go.transform.SetParent(transform, false);
                    pieces[i] = go.GetComponent<Image>();
                }
                pieces[i].transform.SetSiblingIndex(i);
                pieces[i].sprite = Piece(source, i);
                pieces[i].color = tint;
            }
            Layout();
        }

        /// Width of each of the five pieces for a frame of this size (the plain bars take what the caps leave).
        public static float PieceWidth(int i, float width, float height)
        {
            float s = height / (Top - Bottom);
            float caps = (Columns[1] - Columns[0] + Columns[3] - Columns[2] + Columns[5] - Columns[4]) * s;
            return i == 1 || i == 3 ? Mathf.Max(0f, (width - caps) * 0.5f) : (Columns[i + 1] - Columns[i]) * s;
        }

        /// The part of the art a piece shows, in 0..1 texture coordinates.
        public static Rect PieceCoords(int i) => Rect.MinMaxRect(Columns[i] / ArtSize, Bottom / ArtSize, Columns[i + 1] / ArtSize, Top / ArtSize);

        void Layout()
        {
            if (pieces[0] == null || source == null) return;
            var r = ((RectTransform)transform).rect;
            float x = 0f;
            for (int i = 0; i < pieces.Length; i++)
            {
                float w = PieceWidth(i, r.width, r.height);
                var rt = pieces[i].rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0f);
                rt.sizeDelta = new Vector2(w, 0f);
                x += w;
            }
        }

        static Sprite Piece(Texture2D texture, int i)
        {
            if (cache.TryGetValue((texture, i), out var sprite) && sprite != null) return sprite;
            float k = texture.width / ArtSize;
            sprite = Sprite.Create(texture, Rect.MinMaxRect(Columns[i] * k, Bottom * k, Columns[i + 1] * k, Top * k), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return cache[(texture, i)] = sprite;
        }
    }
}
