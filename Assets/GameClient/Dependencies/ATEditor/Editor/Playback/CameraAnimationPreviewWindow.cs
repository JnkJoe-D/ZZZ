using System;
using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    /// <summary>仅在开发者打开窗口后创建独立预览场景，主场景的相机与角色不参与渲染。</summary>
    internal sealed class CameraAnimationPreviewWindow : EditorWindow
    {
        private static CameraAnimationPreviewWindow _window;
        private PreviewRenderUtility _preview;
        private CameraAnimationClip _clip;
        private GameObject _prefab;
        private Transform _actor;
        private Action<float> _sample;
        private string _error;
        private float _time;

        internal static void Open(CameraAnimationClip clip)
        {
            var window = GetWindow<CameraAnimationPreviewWindow>("镜头演出预览");
            var editors = Resources.FindObjectsOfTypeAll<ATEditorWindow>();
            var target = editors.Length > 0 ? editors[0].prevoewTarget : null;
            window.Load(clip, target != null ? target.transform : null);
        }

        internal static void Follow(CameraAnimationClip clip, Transform actor, float time)
        {
            if (_window == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (_window._clip != clip || _window._actor != actor || _window._prefab != clip.cameraPrefab)
                _window.Load(clip, actor);
            _window._time = time;
            _window.Repaint();
        }

        private void OnEnable()
        {
            _window = this;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Close();
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            if (_window == this) _window = null;
            Clear();
        }

        private void Clear()
        {
            _sample = null;
            _preview?.Cleanup();
            _preview = null;
        }

        private void Load(CameraAnimationClip clip, Transform actor)
        {
            Clear();
            _clip = clip;
            _prefab = clip.cameraPrefab;
            _actor = actor;
            _time = 0f;
            _error = actor == null ? "请在时间轴工作区加载预览角色后重新打开。" : TimelineAuthoring.CinematicError(clip);
            if (_error != null) return;
            try
            {
                _preview = new PreviewRenderUtility();
                var stage = new GameObject("Cinematic Preview") { hideFlags = HideFlags.HideAndDontSave };
                _preview.AddSingleGO(stage);
                var camera = _preview.camera;
                camera.nearClipPlane = 0.008f;
                _sample = _prefab.GetComponent<ICinematicSource>().CreatePreview(actor, stage.transform, camera);
            }
            catch (Exception e)
            {
                Clear();
                _error = e.Message;
            }
        }

        private void OnGUI()
        {
            if (_sample == null || _actor == null || _prefab == null)
            {
                EditorGUILayout.HelpBox(_error ?? "请在镜头演出片段中打开预览。", MessageType.Info);
                return;
            }
            _time = EditorGUILayout.Slider("片段时间（秒）", _time, 0f, _clip.Duration);
            var space = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type != EventType.Repaint || space.width < 2 || space.height < 2) return;
            float width = Mathf.Min(space.width, space.height * 16f / 9f);
            var rect = new Rect(0, 0, width, width * 9f / 16f) { center = space.center };
            try
            {
                _sample(_time);
                _preview.BeginPreview(rect, GUIStyle.none);
                Texture frame;
                try { _preview.Render(allowScriptableRenderPipeline: true, updatefov: false); }
                finally { frame = _preview.EndPreview(); }
                GUI.DrawTexture(rect, frame, ScaleMode.ScaleToFit, false);
            }
            catch (Exception e)
            {
                Clear();
                _error = e.Message;
            }
        }
    }
}
