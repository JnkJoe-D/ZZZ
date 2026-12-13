using System;
using System.Collections.Generic;
using Game.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Editor.UI
{
    /// <summary>仅在隔离预览场景展示四层 UGUI 和实际电压材质，不修改角色配置。</summary>
    public sealed class QingYiVoltagePreview : EditorWindow
    {
        private Stage _stage;
        private float _voltage = 85;
        private float _time;
        private float _flashStart = -10;
        private float _pulse = 0.2f;
        private float _glow = 0.3f;
        private float _sweep = 0.5f;
        private float _waveFreq = 2.1f;
        private bool _play = true;
        private double _lastTick;
        private string _error;

        [MenuItem("Tools/UGUI/青衣闪络电压试排")]
        private static void Open()
        {
            var window = GetWindow<QingYiVoltagePreview>("青衣 · 闪络电压");
            window.minSize = new Vector2(546, 436);
            window.Show();
        }

        private void OnDisable()
        {
            _stage?.Dispose();
            _stage = null;
        }

        private void Update()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastTick < 1.0 / 30) return;
            if (_play && _error == null)
            {
                _time += Mathf.Min((float)(now - _lastTick), 0.1f);
                Repaint();
            }
            _lastTick = now;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("青衣闪络电压    /    四层 UGUI", EditorStyles.boldLabel);
            float next = EditorGUILayout.Slider("电压", _voltage, 0, 100);
            EditorGUILayout.BeginHorizontal();
            foreach (var value in Presets)
                if (GUILayout.Button(value + "%")) next = value;
            if (GUILayout.Button("重播转金"))
            {
                next = Mathf.Max(75, next);
                _flashStart = _time;
                _play = true;
            }
            EditorGUILayout.EndHorizontal();

            if (next < 75) _flashStart = -10;
            else if (_voltage < 75) _flashStart = _time;
            _voltage = next;
            _pulse = EditorGUILayout.Slider("荧光起伏", _pulse, 0, 1);
            _glow = EditorGUILayout.Slider("光晕强度", _glow, 0, 1);
            _sweep = EditorGUILayout.Slider("流光强度", _sweep, 0, 1);
            _waveFreq = EditorGUILayout.Slider("边缘频率", _waveFreq, 0, 10);
            _play = EditorGUILayout.Toggle("播放", _play);
            EditorGUILayout.LabelField("局部 4×", EditorStyles.miniBoldLabel);
            Rect zoom = GUILayoutUtility.GetRect(504, 96);
            EditorGUILayout.LabelField("主位   126 × 24                         副位   63 × 12", EditorStyles.miniBoldLabel);
            Rect native = GUILayoutUtility.GetRect(320, 28);

            if (GUILayout.Button("重新载入正式预制体"))
            {
                OnDisable();
                _error = null;
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (Event.current.type != EventType.Repaint || _error != null) return;
            try
            {
                _stage ??= new Stage();
                var texture = _stage.Draw(_voltage, _time, _flashStart, _pulse, _glow, _sweep, _waveFreq);
                GUI.DrawTexture(new Rect(zoom.x, zoom.y, 504, 96), texture);
                GUI.DrawTexture(new Rect(native.x, native.y, 126, 24), texture);
                GUI.DrawTexture(new Rect(native.x + 185, native.y, 63, 12), texture);
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                OnDisable();
                Repaint();
            }
        }

        private static readonly int[] Presets = { 0, 25, 74, 75, 95, 100 };

        private sealed class Stage : IDisposable
        {
            private const string PrefabPath = "Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/QingYiVoltage.prefab";
            private readonly QingYiVoltageView _view;
            private readonly Scene _scene;
            private readonly List<UnityEngine.Object> _temporary = new();
            private readonly Material _material;
            private readonly Camera _camera;
            private readonly RenderTexture _target;

            public Stage()
            {
                _scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    var canvas = Create("Voltage", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.WorldSpace;
                    var root = (RectTransform)canvas.transform;
                    root.sizeDelta = new Vector2(126, 24);
                    root.localScale = Vector3.one;

                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                    if (!prefab) throw new InvalidOperationException("找不到青衣电压条预制体");
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _scene);
                    var rect = (RectTransform)instance.transform;
                    rect.SetParent(root, false);
                    // 正式挂点的偏移相对于头像，单独观察计数条时把它居中。
                    rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
                    rect.anchoredPosition = Vector2.zero;
                    _view = instance.GetComponent<QingYiVoltageView>();
                    _view.OnInit();
                    _material = Keep(_view.PreviewMaterial);
                    if (!_material.shader || ShaderUtil.ShaderHasError(_material.shader))
                        throw new InvalidOperationException("青衣电压 Shader 未导入或编译出错");

                    _camera = Create("Voltage Camera", typeof(Camera)).GetComponent<Camera>();
                    _camera.enabled = false;
                    _camera.scene = _scene;
                    _camera.transform.position = new Vector3(0, 0, -100);
                    _camera.orthographic = true;
                    _camera.orthographicSize = 12;
                    _camera.clearFlags = CameraClearFlags.SolidColor;
                    _camera.backgroundColor = new Color32(43, 54, 68, 255);
                    _camera.allowHDR = false;
                    _target = Keep(new RenderTexture(504, 96, 24, RenderTextureFormat.ARGB32));
                    _camera.targetTexture = _target;
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            private GameObject Create(string name, params Type[] types)
            {
                var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, types);
                SceneManager.MoveGameObjectToScene(go, _scene);
                return go;
            }

            private T Keep<T>(T obj) where T : UnityEngine.Object
            {
                obj.hideFlags = HideFlags.HideAndDontSave;
                _temporary.Add(obj);
                return obj;
            }

            public RenderTexture Draw(float voltage, float time, float flashStart, float pulse, float glow,
                float sweep, float waveFreq)
            {
                _view.Preview(voltage * 0.01f, time, flashStart);
                _material.SetFloat("_PulseDepth", pulse);
                _material.SetFloat("_GlowStrength", glow);
                _material.SetFloat("_FlowStrength", sweep);
                _material.SetFloat("_WaveFreq", waveFreq);
                Canvas.ForceUpdateCanvases();
                var previous = RenderTexture.active;
                try { _camera.Render(); }
                finally { RenderTexture.active = previous; }
                return _target;
            }

            public void Dispose()
            {
                if (_camera) _camera.targetTexture = null;
                if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
                for (int i = _temporary.Count - 1; i >= 0; i--)
                    if (_temporary[i]) UnityEngine.Object.DestroyImmediate(_temporary[i]);
                _temporary.Clear();
            }
        }
    }
}
