using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoneDead.Setma.Editor
{
    public sealed class SetmaMapBuilderWindow : EditorWindow
    {
        private enum BrushMode { Build, Paint, Erase }
        [SerializeField] private GameObject _mapRoot;
        [SerializeField] private Material _material;
        [SerializeField] private float _cellSize = 1f;
        [SerializeField] private int _layer;
        [SerializeField] private Vector3Int _fillOrigin;
        [SerializeField] private Vector3Int _fillSize = new Vector3Int(8, 1, 8);
        [SerializeField] private BrushMode _mode;
        private bool _brushEnabled;
        private ObjectField _rootField;
        private HelpBox _status;
        private bool _hasPreview;
        private Vector3Int _previewCell;

        [MenuItem("Tools/BoneDead/Map Builder")]
        public static void Open() => GetWindow<SetmaMapBuilderWindow>("Map Builder");

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedo;
            _brushEnabled = false;
            SceneView.RepaintAll();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            if (_mapRoot != null && _mapRoot.TryGetComponent<SetmaMapRoot>(out var savedGrid)) _cellSize = savedGrid.CellSize;
            var panel = new ScrollView();
            rootVisualElement.Add(panel);
            panel.Add(new Label("BoneDead — Cube Map Builder"));
            panel.Add(new HelpBox("Редактор меняет только свои блоки внутри выбранного корня. Alt + мышь — навигация. Ctrl+Z — отмена. Сохранение сцены: Ctrl+S.", HelpBoxMessageType.Info));
            _rootField = new ObjectField("Корень карты") { objectType = typeof(GameObject), allowSceneObjects = true, value = _mapRoot };
            _rootField.RegisterValueChangedCallback(evt => { _mapRoot = evt.newValue as GameObject; CreateGUI(); SceneView.RepaintAll(); });
            panel.Add(_rootField);
            panel.Add(new Button(CreateMapRoot) { text = "Создать новую карту" });
            var materialField = new ObjectField("Материал кисти") { objectType = typeof(Material), allowSceneObjects = false, value = _material };
            materialField.RegisterValueChangedCallback(evt => _material = evt.newValue as Material);
            panel.Add(materialField);
            var cellField = new FloatField("Размер клетки (м)") { value = _cellSize };
            cellField.RegisterValueChangedCallback(evt =>
            {
                if (float.IsNaN(evt.newValue) || float.IsInfinity(evt.newValue)) { cellField.SetValueWithoutNotify(_cellSize); return; }
                if (_mapRoot != null && _mapRoot.GetComponentsInChildren<SetmaMapBlock>(true).Length > 0)
                {
                    cellField.SetValueWithoutNotify(_cellSize);
                    Notify("На заполненной карте размер сетки менять нельзя. Создайте новую карту для другого размера.");
                    return;
                }
                _cellSize = Mathf.Max(0.1f, evt.newValue);
                if (_mapRoot != null && _mapRoot.TryGetComponent<SetmaMapRoot>(out var grid) && ValidateRoot(out _))
                {
                    Undo.RecordObject(grid, "Change map grid size");
                    grid.Initialize(_cellSize);
                    EditorUtility.SetDirty(grid);
                    EditorSceneManager.MarkSceneDirty(_mapRoot.scene);
                }
                cellField.SetValueWithoutNotify(_cellSize);
                SceneView.RepaintAll();
            });
            panel.Add(cellField);
            panel.Add(new HelpBox("Размер клетки хранится на корне карты и восстанавливается автоматически. Корень: без родителя, Rotation = 0, Scale = 1.", HelpBoxMessageType.Info));
            var layerField = new IntegerField("Слой Y (нижняя грань)") { value = _layer };
            layerField.RegisterValueChangedCallback(evt => { _layer = evt.newValue; SceneView.RepaintAll(); });
            panel.Add(layerField);
            var modeField = new EnumField("Режим", _mode);
            modeField.RegisterValueChangedCallback(evt => { _mode = (BrushMode)evt.newValue; SceneView.RepaintAll(); });
            panel.Add(modeField);
            var toggle = new Toggle("Кисть включена в Scene View") { value = _brushEnabled };
            toggle.RegisterValueChangedCallback(evt => { _brushEnabled = evt.newValue; SceneView.RepaintAll(); });
            panel.Add(toggle);
            panel.Add(new HelpBox("Build: отдельный клик ЛКМ добавляет блок на грань либо на плоскость слоя Y. Paint / Erase: ЛКМ по блоку, можно вести мышь с зажатой ЛКМ. Escape выключает кисть.", HelpBoxMessageType.Info));
            var originField = new Vector3IntField("Начальная клетка XYZ") { value = _fillOrigin };
            originField.RegisterValueChangedCallback(evt => _fillOrigin = evt.newValue);
            panel.Add(originField);
            var sizeField = new Vector3IntField("Размер заполнения XYZ") { value = _fillSize };
            sizeField.RegisterValueChangedCallback(evt => _fillSize = evt.newValue);
            panel.Add(sizeField);
            panel.Add(new Button(FillVolume) { text = "Заполнить объём (до 10 000 блоков)" });
            panel.Add(new Button(ExportPrefab) { text = "Сохранить карту как Prefab…" });
            panel.Add(new Button(() =>
            {
                if (ValidateRoot(out var error)) EditorSceneManager.SaveScene(_mapRoot.scene);
                else Notify(error);
            }) { text = "Сохранить сцену карты" });
            _status = new HelpBox("", HelpBoxMessageType.Info);
            panel.Add(_status);
            Refresh();
        }

        private void OnUndoRedo() { CreateGUI(); SceneView.RepaintAll(); }
        private void Notify(string message) { if (_status != null) _status.text = message; }
        private void Refresh()
        {
            if (!ValidateRoot(out var error)) { Notify(error); return; }
            Notify($"Блоков: {_mapRoot.GetComponentsInChildren<SetmaMapBlock>(true).Length}. Размер клетки: {_cellSize:g} м.");
        }

        private bool ValidateRoot(out string error)
        {
            error = "";
            if (EditorApplication.isPlayingOrWillChangePlaymode) error = "Редактор карт доступен только вне Play Mode.";
            else if (_mapRoot == null) error = "Создайте или выберите корень карты.";
            else if (_mapRoot.GetComponent<SetmaMapRoot>() == null) error = "Выберите корень с SetmaMapRoot, созданный кнопкой новой карты.";
            else if (EditorUtility.IsPersistent(_mapRoot) || !_mapRoot.scene.IsValid() || !_mapRoot.scene.isLoaded) error = "Нужен объект загруженной сцены, не prefab-ассет.";
            else if (PrefabUtility.IsPartOfPrefabInstance(_mapRoot)) error = "Для редактирования распакуйте prefab через Unpack Prefab Completely либо откройте его в Prefab Mode.";
            else if (_mapRoot.transform.parent != null || Quaternion.Angle(_mapRoot.transform.rotation, Quaternion.identity) > 0.01f || (_mapRoot.transform.localScale - Vector3.one).sqrMagnitude > 0.00001f) error = "Корень должен быть без родителя, Rotation = 0 и Scale = 1.";
            else if (_cellSize < 0.1f || float.IsNaN(_cellSize) || float.IsInfinity(_cellSize)) error = "Некорректный размер клетки.";
            return error.Length == 0;
        }

        private void CreateMapRoot()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Notify("Выйдите из Play Mode."); return; }
            _mapRoot = new GameObject($"SetmaMap_Cell_{_cellSize:g}");
            _mapRoot.AddComponent<SetmaMapRoot>().Initialize(_cellSize);
            Undo.RegisterCreatedObjectUndo(_mapRoot, "Create map root");
            if (_rootField != null) _rootField.SetValueWithoutNotify(_mapRoot);
            Selection.activeGameObject = _mapRoot;
            EditorSceneManager.MarkSceneDirty(_mapRoot.scene);
            Refresh();
        }

        private Vector3 CellCenter(Vector3Int cell) => _mapRoot.transform.position + ((Vector3)cell + Vector3.one * 0.5f) * _cellSize;
        private Vector3Int WorldToCell(Vector3 world) => Vector3Int.FloorToInt((world - _mapRoot.transform.position) / _cellSize);

        private Dictionary<Vector3Int, SetmaMapBlock> GetBlocks()
        {
            var blocks = new Dictionary<Vector3Int, SetmaMapBlock>();
            foreach (var block in _mapRoot.GetComponentsInChildren<SetmaMapBlock>(true))
                if (block.transform.parent == _mapRoot.transform) blocks[WorldToCell(block.transform.position)] = block;
            return blocks;
        }

        private SetmaMapBlock CreateBlock(Vector3Int cell)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = $"Block_{cell.x}_{cell.y}_{cell.z}";
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cube, _mapRoot.scene);
            cube.transform.SetParent(_mapRoot.transform, false);
            cube.transform.position = CellCenter(cell);
            cube.transform.localScale = Vector3.one * _cellSize;
            cube.AddComponent<SetmaMapBlock>();
            if (_material != null) cube.GetComponent<MeshRenderer>().sharedMaterial = _material;
            Undo.RegisterCreatedObjectUndo(cube, "Build map block");
            return cube.GetComponent<SetmaMapBlock>();
        }

        private void FillVolume()
        {
            if (!ValidateRoot(out var error)) { Notify(error); return; }
            if (_fillSize.x <= 0 || _fillSize.y <= 0 || _fillSize.z <= 0 || _fillSize.x > 10000 || _fillSize.y > 10000 || _fillSize.z > 10000) { Notify("Каждый размер должен быть в диапазоне 1–10 000."); return; }
            long count = (long)_fillSize.x * _fillSize.y * _fillSize.z;
            if (count > 10000) { Notify("Объём — не более 10 000 клеток."); return; }
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fill map volume");
            var blocks = GetBlocks();
            int created = 0;
            for (int x = 0; x < _fillSize.x; x++)
                for (int y = 0; y < _fillSize.y; y++)
                    for (int z = 0; z < _fillSize.z; z++)
                    {
                        var cell = _fillOrigin + new Vector3Int(x, y, z);
                        if (blocks.ContainsKey(cell)) continue;
                        blocks.Add(cell, CreateBlock(cell));
                        created++;
                    }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(_mapRoot.scene);
            Refresh();
            Notify($"Добавлено {created} блоков. Существующие клетки пропущены.");
            SceneView.RepaintAll();
        }

        private bool GetTarget(Ray ray, out SetmaMapBlock target, out Vector3Int cell)
        {
            target = null;
            cell = default;
            Physics.SyncTransforms();
            float nearest = float.PositiveInfinity;
            RaycastHit best = default;
            foreach (var block in _mapRoot.GetComponentsInChildren<SetmaMapBlock>())
            {
                if (block.transform.parent != _mapRoot.transform || !block.TryGetComponent<Collider>(out var collider) || !collider.enabled) continue;
                if (!collider.Raycast(ray, out var hit, 10000f) || hit.distance >= nearest) continue;
                target = block;
                best = hit;
                nearest = hit.distance;
            }
            if (target != null)
            {
                cell = _mode == BrushMode.Build
                    ? WorldToCell(best.point + best.normal * (_cellSize * 0.01f))
                    : WorldToCell(target.transform.position);
                return true;
            }
            if (_mode != BrushMode.Build) return false;
            var plane = new Plane(Vector3.up, _mapRoot.transform.position + Vector3.up * (_layer * _cellSize));
            if (!plane.Raycast(ray, out float distance) || distance > 10000f) return false;
            cell = WorldToCell(ray.GetPoint(distance));
            cell.y = _layer;
            return true;
        }

        private void ApplyBrush(SetmaMapBlock target, Vector3Int cell)
        {
            if (!ValidateRoot(out var error)) { Notify(error); return; }
            if (target != null && target.transform.parent != _mapRoot.transform) return;
            if (_mode == BrushMode.Build)
            {
                if (GetBlocks().ContainsKey(cell)) return;
                CreateBlock(cell);
            }
            else if (target != null && _mode == BrushMode.Erase)
            {
                // Do not delete gameplay objects added to a geometry block.
                if (target.transform.childCount != 0) { Notify("Блок содержит дочерние объекты. Перенесите их перед удалением."); return; }
                foreach (var component in target.GetComponents<Component>())
                    if (!(component is Transform) && !(component is MeshFilter) && !(component is MeshRenderer) && !(component is BoxCollider) && !(component is SetmaMapBlock))
                    { Notify("На блоке есть дополнительные компоненты. Удаление отменено."); return; }
                Undo.DestroyObjectImmediate(target.gameObject);
            }
            else if (target != null && _mode == BrushMode.Paint)
            {
                if (_material == null) { Notify("Для покраски выберите материал."); return; }
                var renderer = target.GetComponent<MeshRenderer>();
                if (renderer == null || renderer.sharedMaterial == _material) return;
                Undo.RecordObject(renderer, "Paint map block");
                renderer.sharedMaterial = _material;
                EditorUtility.SetDirty(renderer);
            }
            else return;
            EditorSceneManager.MarkSceneDirty(_mapRoot.scene);
            Refresh();
        }

        private void OnSceneGUI(SceneView view)
        {
            var evt = Event.current;
            if (!_brushEnabled || !ValidateRoot(out _) || evt.alt) return;
            if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
            {
                _brushEnabled = false;
                CreateGUIAfterClear();
                evt.Use();
                view.Repaint();
                return;
            }
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (evt.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            if (evt.type == EventType.MouseUp && evt.button == 0 && GUIUtility.hotControl == control)
            {
                GUIUtility.hotControl = 0;
                evt.Use();
                return;
            }
            bool found = GetTarget(HandleUtility.GUIPointToWorldRay(evt.mousePosition), out var target, out var cell);
            _hasPreview = found;
            _previewCell = cell;
            if (evt.type == EventType.Repaint && _hasPreview)
            {
                Handles.color = _mode == BrushMode.Erase ? Color.red : _mode == BrushMode.Paint ? Color.yellow : Color.green;
                Handles.DrawWireCube(CellCenter(_previewCell), Vector3.one * _cellSize);
            }
            if (evt.type == EventType.MouseMove) view.Repaint();
            if (!evt.control && !evt.command && !evt.shift && evt.button == 0 && (evt.type == EventType.MouseDown || evt.type == EventType.MouseDrag))
            {
                if (evt.type == EventType.MouseDown) GUIUtility.hotControl = control;
                if (found && (evt.type == EventType.MouseDown || _mode != BrushMode.Build)) ApplyBrush(target, cell);
                evt.Use();
                view.Repaint();
            }
        }

        private void CreateGUIAfterClear() { rootVisualElement.Clear(); CreateGUI(); }

        private void ExportPrefab()
        {
            if (!ValidateRoot(out var error)) { Notify(error); return; }
            string path = EditorUtility.SaveFilePanelInProject("Save map prefab", _mapRoot.name, "prefab", "Choose a new prefab path.");
            if (string.IsNullOrEmpty(path)) return;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) { Notify("Выберите новое имя: инструмент не перезаписывает существующие ассеты."); return; }
            PrefabUtility.SaveAsPrefabAsset(_mapRoot, path, out bool success);
            Notify(success ? $"Карта сохранена: {path}. Материалы хранятся отдельными ассетами." : "Не удалось сохранить prefab.");
        }
    }
}
