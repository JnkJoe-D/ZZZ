using System;
using Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.Editor.UI
{
    /// <summary>在隔离场景里试播新增格闪光，不访问角色、战斗事件或正在编辑的场景。</summary>
    public sealed class EllenFlashFreezePreview : EditorWindow
    {
        private Stage _stage;
        private int _slot;
        private int _mode;
        private static readonly string[] Slots = { "主位", "副位一", "副位二" };
        private static readonly string[] Modes = { "2 → 3", "5 → 6", "4 → 6", "1 → 4", "0 → 6" };
        private static readonly (int From, int To)[] Gains = { (2, 3), (5, 6), (4, 6), (1, 4), (0, 6) };
        private float _time;
        private double _start;
        private bool _playing;
        private string _error;

        [MenuItem("Tools/UGUI/艾莲急冻充能试排")]
        private static void Open()
        {
            var window = GetWindow<EllenFlashFreezePreview>("艾莲 · 急冻充能");
            window.minSize = new Vector2(552, 482);
            window.Show();
        }

        private void OnDisable() => ReleasePreview();

        private void ReleasePreview()
        {
            _playing = false;
            _stage?.Dispose();
            _stage = null;
        }

        private void Update()
        {
            if (!_playing) return;
            _time = Mathf.Min(1, (float)(EditorApplication.timeSinceStartup - _start));
            if (_time >= 1) _playing = false;
            Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("头像下方    /    原图 UGUI 试排", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("主位原尺寸，两个副位缩至一半。所有新增格同步闪一次，满层不额外播放。", MessageType.Info);
            int slot = GUILayout.Toolbar(_slot, Slots);
            int mode = GUILayout.Toolbar(_mode, Modes);
            if (slot != _slot || mode != _mode)
            {
                _slot = slot;
                _mode = mode;
                _time = 0;
                _playing = false;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("重播", GUILayout.Width(70)))
            {
                _start = EditorApplication.timeSinceStartup;
                _time = 0;
                _playing = true;
            }
            if (GUILayout.Button("峰值", GUILayout.Width(70)))
            {
                _time = Stage.Peak;
                _playing = false;
            }
            EditorGUI.BeginChangeCheck();
            _time = EditorGUILayout.Slider(_time, 0, 1);
            if (EditorGUI.EndChangeCheck()) _playing = false;
            EditorGUILayout.EndHorizontal();

            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
                if (GUILayout.Button("重新加载")) _error = null;
                return;
            }
            var native = GUILayoutUtility.GetRect(512, 132);
            EditorGUILayout.LabelField("局部放大 4×", EditorStyles.miniBoldLabel);
            var detail = GUILayoutUtility.GetRect(480, 144);
            if (Event.current.type != EventType.Repaint) return;
            try
            {
                _stage ??= new Stage();
                var texture = _stage.Render(_slot, _mode, _time);
                GUI.DrawTexture(new Rect(native.x, native.y, 512, 132), texture);
                GUI.DrawTextureWithTexCoords(new Rect(detail.x, detail.y, 480, 144), texture, _stage.Detail);
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                ReleasePreview();
                Repaint();
            }
        }

        internal sealed class Stage : IDisposable
        {
            internal const string Folder = "Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/";
            internal const float Peak = 0.25f;
            private const float Begin = 0.2f;
            private readonly EllenFlashFreezeView _view;
            private Scene _scene;
            private Camera _camera;
            private RenderTexture _target;
            private readonly RectTransform[] _portraits = new RectTransform[3];
            private int _lastSlot = -1;
            private int _lastMode = -1;
            private float _lastTime = -1;
            internal Rect Detail { get; private set; }

            internal Stage()
            {
                _scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    GameObject Spawn(string name)
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
                        if (!prefab) throw new InvalidOperationException("未找到预制体 " + name);
                        return (GameObject)PrefabUtility.InstantiatePrefab(prefab, _scene);
                    }

                    var panel = Spawn("StatusPanel");
                    panel.GetComponent<CanvasScaler>().enabled = false;
                    var canvas = panel.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.WorldSpace;
                    var root = (RectTransform)panel.transform;
                    root.localScale = Vector3.one;
                    root.sizeDelta = new Vector2(1920, 1080);
                    var content = root.Find("View/Content");
                    for (int i = 0; i < _portraits.Length; i++)
                    {
                        var slot = content.Find($"Role0{i + 1}");
                        slot.gameObject.SetActive(true);
                        _portraits[i] = (RectTransform)slot.Find(slot.name);
                    }
                    var meter = (RectTransform)Spawn("EllenFlashFreeze").transform;
                    _view = meter.GetComponent<EllenFlashFreezeView>();

                    var go = EditorUtility.CreateGameObjectWithHideFlags("HUD Preview", HideFlags.HideAndDontSave, typeof(Camera));
                    SceneManager.MoveGameObjectToScene(go, _scene);
                    _camera = go.GetComponent<Camera>();
                    _camera.enabled = false;
                    _camera.scene = _scene;
                    _camera.orthographic = true;
                    _camera.orthographicSize = 66;
                    _camera.clearFlags = CameraClearFlags.SolidColor;
                    _camera.backgroundColor = new Color32(43, 54, 68, 255);
                    _camera.allowHDR = false;
                    _target = new RenderTexture(512, 132, 24, RenderTextureFormat.ARGB32)
                        { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                    _camera.targetTexture = _target;
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal RenderTexture Render(int slot, int mode, float seconds)
            {
                if (_target.IsCreated() && slot == _lastSlot && mode == _lastMode && seconds == _lastTime)
                    return _target;

                if (slot != _lastSlot)
                {
                    var portrait = _portraits[slot];
                    var anchor = portrait.Find("MechanicAnchor");
                    if (!anchor) throw new InvalidOperationException($"位置 {slot + 1} 缺少机制条挂点");
                    var meter = (RectTransform)_view.transform;
                    meter.SetParent(anchor, false);
                    Canvas.ForceUpdateCanvases();
                    var corner = portrait.TransformPoint(new Vector3(portrait.rect.xMin, portrait.rect.yMax, 0));
                    _camera.transform.position = corner + new Vector3(slot == 0 ? 240 : 80, -50, -100);
                    var center = _camera.WorldToViewportPoint(meter.TransformPoint(meter.rect.center));
                    Detail = new Rect(center.x - 60f / 512, center.y - 18f / 132, 120f / 512, 36f / 132);
                }

                var gain = Gains[mode];
                _view.PreviewGain(slot, gain.From, gain.To, seconds - Begin);
                Canvas.ForceUpdateCanvases();
                var previous = RenderTexture.active;
                try
                {
                    _camera.Render();
                    _lastSlot = slot;
                    _lastMode = mode;
                    _lastTime = seconds;
                }
                finally
                {
                    RenderTexture.active = previous;
                }
                return _target;
            }

            public void Dispose()
            {
                if (_camera) _camera.targetTexture = null;
                if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
                if (_target) UnityEngine.Object.DestroyImmediate(_target);
            }
        }
    }
}
