using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Our thorn ring around the team's minimap (Setma's CircularMinimapGraphic, left untouched): at run time
    /// an Image is laid over the map, in its canvas, sized so the ring's inner edge sits on the map's edge.
    /// Shown while the map is (a session body exists). Tweak Scale / Offset here (HandsCanvas > MinimapRing).
    public class MinimapRing : MonoBehaviour
    {
        public Sprite Ring;
        [Tooltip("1 = the ring's inner edge on the map's edge; bigger = a wider ring.")]
        public float Scale = 1f;
        [Tooltip("Shift of the ring in px of the map's canvas (Y up).")]
        public Vector2 Offset;
        [Tooltip("Calibration of the art: the ring's centre and inner radius in pixels of the picture (from its top-left).")]
        public Vector2 ArtCenter = new Vector2(613f, 597f);
        public float ArtInnerRadius = 515f;

        Graphic map;
        Image ring;
        float nextSearch;

        void LateUpdate()
        {
            if (map == null)
            {
                if (Ring == null || Time.unscaledTime < nextSearch) return;
                nextSearch = Time.unscaledTime + 1f;
                // Found by type name: the minimap is in the default assembly, which ours cannot reference.
                foreach (var g in FindObjectsByType<Graphic>(FindObjectsInactive.Exclude))
                    if (g.GetType().Name == "CircularMinimapGraphic") { map = g; break; }
                if (map == null) return;
                ring = new GameObject("MinimapRing", typeof(RectTransform)).AddComponent<Image>();
                ring.sprite = Ring;
                ring.raycastTarget = false;
                var rect = ring.rectTransform;
                rect.SetParent(map.transform.parent, false);
                rect.SetSiblingIndex(map.transform.GetSiblingIndex() + 1); // over the map
                Debug.Log($"[Bonedead] Minimap ring put around {map.name}");
            }
            var body = SharedBody.Instance;
            ring.enabled = map.isActiveAndEnabled && body != null && body.IsSpawned;
            if (!ring.enabled) return;

            var mapRect = map.rectTransform;
            float mapRadius = Mathf.Min(mapRect.rect.width, mapRect.rect.height) * 0.5f;
            float k = mapRadius / ArtInnerRadius * Scale; // canvas px per art px
            Vector2 art = Ring.rect.size; // the art is 1230 x 1278, imported at full size
            var r = ring.rectTransform;
            r.anchorMin = r.anchorMax = mapRect.anchorMin;
            r.pivot = new Vector2(ArtCenter.x / art.x, 1f - ArtCenter.y / art.y); // pivot on the ring's centre
            r.sizeDelta = art * k;
            r.anchoredPosition = mapRect.anchoredPosition + (Vector2.one * 0.5f - mapRect.pivot) * mapRect.rect.size + Offset;
        }
    }
}
