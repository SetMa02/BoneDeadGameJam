using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// The shared HP and mana in the ornate ring at the bottom centre: the right half of its vessels fills red
    /// with HP from the bottom up (magic shield stacked above it in violet, the part just lost fading in pale),
    /// the left half blue with mana. Inside, the hero's face: full / half / low HP, and a hurt face that shakes
    /// for a moment whenever HP goes down. Builds its own images on start; look and geometry: FeelConfig, "Health ring HUD".
    [RequireComponent(typeof(RectTransform))]
    public class HealthRingHud : MonoBehaviour
    {
        [SerializeField] Sprite ring;
        [SerializeField] Sprite faceFull, faceHalf, faceLow, faceHit;

        CanvasGroup group;
        Image frame, back, face, empty, shield, lost, health, mana;
        RectTransform faceMask;
        float shownHealth = -1f, shownMana, lostHealth, lostHoldUntil, lastHealth = -1f, hitAt = -99f;

        void Awake()
        {
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            Sprite disc = Circle(0f), band = Circle(GameFeel.Config.RingInnerPx / GameFeel.Config.RingOuterPx);
            back = Make("FaceBack", transform, disc);
            faceMask = Make("FaceMask", transform, disc).rectTransform;
            faceMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            face = Make("Face", faceMask, faceFull);
            face.preserveAspect = true;
            empty = Make("Empty", transform, band);
            shield = Fill("Shield", band, clockwise: false);
            lost = Fill("Lost", band, clockwise: false);
            health = Fill("Health", band, clockwise: false); // right half: bottom -> right -> top
            mana = Fill("Mana", band, clockwise: true);      // left half: bottom -> left -> top
            frame = Make("Frame", transform, ring);
        }

        void LateUpdate()
        {
            var chimera = ChimeraHealth.Instance;
            bool on = chimera != null && chimera.IsSpawned && ring != null;
            group.alpha = on ? 1f : 0f;
            if (!on) { shownHealth = lastHealth = -1f; return; }
            var c = GameFeel.Config;
            Layout(c);

            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            float hp = chimera.HealthRatio, mp = chimera.ManaRatio;
            if (lastHealth >= 0f && chimera.Health.Value < lastHealth - 0.01f) { hitAt = now; lostHoldUntil = now + 0.35f; }
            lastHealth = chimera.Health.Value;
            if (shownHealth < 0f) { shownHealth = lostHealth = hp; shownMana = mp; }
            shownHealth = Mathf.MoveTowards(shownHealth, hp, dt * 2f);
            shownMana = Mathf.MoveTowards(shownMana, mp, dt * 2f);
            lostHealth = hp >= lostHealth ? hp : now < lostHoldUntil ? lostHealth : Mathf.MoveTowards(lostHealth, hp, dt * 0.5f);
            float shieldShare = Mathf.Clamp01((chimera.Health.Value + chimera.MagicShield.Value) / chimera.MaxHealth);

            health.fillAmount = shownHealth * 0.5f;
            lost.fillAmount = lostHealth * 0.5f;
            shield.fillAmount = chimera.MagicShield.Value > 0f ? shieldShare * 0.5f : 0f;
            mana.fillAmount = shownMana * 0.5f;
            health.color = c.RingHealthColor;
            lost.color = c.RingHealthLostColor;
            shield.color = c.RingShieldColor;
            mana.color = c.RingManaColor;
            empty.color = c.RingEmptyColor;
            back.color = c.RingFaceBackColor;

            float sinceHit = now - hitAt;
            bool hurt = sinceHit < c.HitFaceTime && faceHit != null;
            face.sprite = hurt ? faceHit : hp <= c.FaceLowBelow && faceLow != null ? faceLow : hp <= c.FaceHalfBelow && faceHalf != null ? faceHalf : faceFull;
            float diameter = faceMask.sizeDelta.x;
            Vector2 shake = hurt ? Random.insideUnitCircle * c.HitFaceShake * (1f - sinceHit / c.HitFaceTime) : Vector2.zero;
            face.rectTransform.sizeDelta = Vector2.one * diameter * c.FaceZoom;
            face.rectTransform.anchoredPosition = c.FaceOffset * diameter + shake;
            face.enabled = face.sprite != null;
        }

        // The ring stands on the bottom edge; the vessel bands and the face circle sit on its measured centre.
        void Layout(FeelConfig c)
        {
            var rt = (RectTransform)transform;
            Rect px = ring.rect;
            float scale = c.RingHeight / px.height;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(px.width, px.height) * scale;
            rt.anchoredPosition = new Vector2(0f, c.RingBottomOffset);
            Place(frame.rectTransform, rt.sizeDelta * 0.5f, rt.sizeDelta);
            Vector2 centre = (c.RingCenterPx - px.position) * scale;
            foreach (var band in new[] { empty, shield, lost, health, mana })
                Place(band.rectTransform, centre, Vector2.one * c.RingOuterPx * 2f * scale);
            Place(back.rectTransform, centre, Vector2.one * c.RingFacePx * 2f * scale);
            Place(faceMask, centre, Vector2.one * c.RingFacePx * 2f * scale);
        }

        static void Place(RectTransform r, Vector2 centreFromBottomLeft, Vector2 size)
        {
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = centreFromBottomLeft;
            r.sizeDelta = size;
        }

        static Image Make(string name, Transform parent, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        Image Fill(string name, Sprite band, bool clockwise)
        {
            var image = Make(name, transform, band);
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Bottom;
            image.fillClockwise = clockwise;
            return image;
        }

        /// A white disc (inner = 0) or ring band (inner = share of the outer radius), soft 1.5 px edges.
        static Sprite Circle(float inner)
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RingBand" };
            float half = size * 0.5f, rOut = half - 1f, rIn = inner * rOut;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude;
                float a = Mathf.Clamp01((rOut - r) / 1.5f) * (inner > 0f ? Mathf.Clamp01((r - rIn) / 1.5f) : 1f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
