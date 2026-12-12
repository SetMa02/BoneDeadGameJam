using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BoneDead.Setma.Minimap;

namespace BoneDead.Setma.Editor
{
    public static class MapEditorMinimapSetup
    {
        [MenuItem("Tools/BoneDead/Minimap/Setup in Current Scene")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Minimap setup requires Edit Mode."); return; }
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            SetmaMapRoot map = null; MapEditorMinimapController existing = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent<SetmaMapRoot>(out var candidate)) map = candidate;
                if (root.TryGetComponent<MapEditorMinimapController>(out var controller)) existing = controller;
            }
            if (map == null) { Debug.LogError("Minimap: current scene has no SetmaMapRoot."); return; }
            if (existing != null) { existing.RebuildMap(); Selection.activeGameObject = existing.gameObject; return; }
            var canvasObject = new GameObject("Setma_MinimapCanvas", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            Undo.RegisterCreatedObjectUndo(canvasObject, "Create minimap canvas");
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var scaler = canvasObject.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = 0.5f;
            var frame = new GameObject("MinimapFrame", typeof(RectTransform)); frame.transform.SetParent(canvasObject.transform, false);
            var disk = new GameObject("CircularMap", typeof(RectTransform), typeof(CircularMinimapGraphic)); disk.transform.SetParent(frame.transform, false);
            var rect = disk.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            var graphic = disk.GetComponent<CircularMinimapGraphic>(); graphic.raycastTarget = false;
            var component = canvasObject.AddComponent<MapEditorMinimapController>();
            component.Configure(map, graphic, frame.GetComponent<RectTransform>());
            EditorUtility.SetDirty(component); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = canvasObject;
            Debug.Log("Minimap ready. " + component.Status + ". No additional camera or input system changes.");
        }

        [MenuItem("Tools/BoneDead/Minimap/Rebuild Current Scene Map")]
        public static void Rebuild()
        {
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.TryGetComponent<MapEditorMinimapController>(out var minimap)) minimap.RebuildMap();
        }
        [MenuItem("Tools/BoneDead/Minimap/Preview at Camera (Edit Mode)")]
        public static void Preview()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            MapEditorMinimapController controller = null; Camera camera = null;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.TryGetComponent<MapEditorMinimapController>(out var value)) controller = value;
                if (root.TryGetComponent<Camera>(out var cam)) camera = cam;
            }
            if (controller == null || camera == null) return;
            var so = new SerializedObject(controller);
            var map = so.FindProperty("_mapRoot").objectReferenceValue as SetmaMapRoot;
            var graphic = so.FindProperty("_graphic").objectReferenceValue as CircularMinimapGraphic;
            controller.ApplyLayout(); controller.RebuildMap();
            Vector3 relative = camera.transform.position - map.transform.position;
            Vector2 center = new Vector2(relative.x, relative.z);
            var fog = new MinimapExploration(); fog.Configure(controller.Data, so.FindProperty("_explorationResolution").floatValue);
            float radius = so.FindProperty("_revealRadius").floatValue; fog.Reveal(center, radius, 0f);
            graphic.Present(controller.Data, fog, center, camera.transform.eulerAngles.y, so.FindProperty("_viewRadius").floatValue,
                radius, 1f, 0f, so.FindProperty("_exploredBrightness").floatValue, so.FindProperty("_lineWidth").floatValue,
                so.FindProperty("_playerDotSize").floatValue, so.FindProperty("_enemyDotSize").floatValue, null, true);
            Canvas.ForceUpdateCanvases(); UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }
}
