using System;
using Game.GamePlay;
using Cinemachine;
using Game.Framework;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Game.Presentation
{
    /// <summary>本地确认后接管视口。动作系统始终独占角色 Animator，导演控制机位、背景与独立演出骨架。</summary>
    public sealed class BattleCinematic : MonoBehaviour, ATEditor.ICinematicSource, ICinematicPlayback
    {
        [SerializeField] private PlayableDirector _rig;
        [SerializeField] private AnimationTrack _stageTrack;
        [SerializeField] private Mesh _screen;
        [SerializeField] private Material _backdrop;
        [SerializeField] private Material _flash;

        [SerializeField] private AnimationTrack _actorTrack;
        [SerializeField] private string _visualRoot;
        private PlayableDirector _director;
        private Camera _camera;
        private int _mask;
        private CameraClearFlags _clearFlags;
        // 仅运行时接管本地视口的演出参与计数，独立预览不影响战斗画面。
        private static int _viewportOwners;
        internal static bool OwnsViewport => _viewportOwners > 0;

        private bool _ownsCamera;
        private bool _released;

        public PlayableAsset Timeline => _rig != null ? _rig.playableAsset : null;

        public string ValidationError
        {
            get
            {
                if (Timeline == null) return "演出预制体缺少导演或 Timeline";
                if (_actorTrack == null || _stageTrack == null || _actorTrack == _stageTrack ||
                    _actorTrack.timelineAsset != Timeline || _stageTrack.timelineAsset != Timeline)
                    return "角色轨和舞台轨必须是当前 Timeline 的两条不同轨道";
                if (string.IsNullOrWhiteSpace(_visualRoot)) return "未指定演出模型路径";
                if (_screen == null || _flash == null || _backdrop == null) return "演出舞台资源缺失";
                foreach (var output in Timeline.outputs)
                    if (output.sourceObject is CinemachineTrack) return null;
                return "缺少机位切换轨道";
            }
        }

        internal static BattleCinematic Begin(Transform actor, GameObject prefab, float localTime)
        {
            if (prefab == null || !prefab.TryGetComponent<BattleCinematic>(out var source))
            {
                GLog.Warning(LogTags.Camera, "演出预制体根节点缺少 BattleCinematic。");
                return null;
            }

            var manager = GameCameraManager.Instance;
            if (manager.MainCamera == null || manager.Brain == null) return null;
            var instance = Instantiate(source, actor, false);
            try
            {
                instance.Bind(actor, manager.MainCamera, manager.Brain, manager);
                instance.Sample(localTime);
                return instance;
            }
            catch (Exception e)
            {
                instance.Release();
                GLog.Warning(LogTags.Camera, $"演出绑定失败，保留战斗视角。{e}");
                return null;
            }
        }

#if UNITY_EDITOR
        public Action<float> CreatePreview(Transform actor, Transform stage, Camera camera)
        {
            if (Application.isPlaying) throw new InvalidOperationException("请在编辑模式预览镜头");
            var brain = camera.gameObject.AddComponent<CinemachineBrain>();
            brain.m_UpdateMethod = CinemachineBrain.UpdateMethod.ManualUpdate;
            brain.m_DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.Cut, 0f);
            var instance = Instantiate(this, stage, false);
            instance.Bind(actor, camera, brain, null);
            return time =>
            {
                instance._director.time = time;
                instance._director.Evaluate();
                brain.ManualUpdate();
            };
        }
#endif

        private void Bind(Transform actor, Camera camera, CinemachineBrain brain, GameCameraManager manager)
        {
            if (ValidationError is string error) throw new InvalidOperationException(error);
            int layer = LayerMask.NameToLayer("Camera");
            if (layer < 0) throw new InvalidOperationException("未找到 Camera 层");
            var stage = new GameObject("Stage").AddComponent<Animator>();
            stage.transform.SetParent(transform, false);
            stage.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            AddScreen(stage.transform, "Backdrop", _backdrop, layer);
            AddScreen(stage.transform, "Flash", _flash, layer);

            // 在未激活的层级完成所有绑定，避免 Play On Awake 从头播一帧。
            gameObject.SetActive(false);
            _director = Instantiate(_rig, transform, false);
            _director.playOnAwake = false;
            _director.timeUpdateMode = DirectorUpdateMode.Manual;
            _director.SetGenericBinding(_stageTrack, stage);
            // AT 已把根运动交给联机角色。特写使用本地纯视觉骨架，保留采样时的根轨迹，
            // 既不改真实角色层级，也不向其 Animator 写入第二套姿势。
            var model = actor.Find(_visualRoot);
            if (model == null) throw new InvalidOperationException("未找到演出模型 " + _visualRoot);
            var visual = new GameObject("Cinematic Visual").AddComponent<Animator>();
            visual.transform.SetParent(transform, false);
            Instantiate(model.gameObject, visual.transform, false).name = model.name;
            if (!actor.TryGetComponent<Animator>(out var animator))
                throw new InvalidOperationException("演出角色根节点缺少 Animator");
            visual.avatar = animator.avatar;
            visual.applyRootMotion = false;
            visual.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.gameObject.layer = layer;
                skin.updateWhenOffscreen = true;
            }
            _director.SetGenericBinding(_actorTrack, visual);
            foreach (var output in _director.playableAsset.outputs)
            {
                if (!(output.sourceObject is CinemachineTrack cuts)) continue;
                _director.SetGenericBinding(cuts, brain);
            }
            foreach (var lens in _director.GetComponentsInChildren<CinemachineVirtualCamera>(true))
                lens.m_Priority = -100;
            _camera = camera;
            if (manager != null)
            {
                _mask = _camera.cullingMask;
                _clearFlags = _camera.clearFlags;
                manager.BeginInstantCut();
                _ownsCamera = true;
                CombatFeedbackLens.Cancel();
                _viewportOwners++;
            }
            _camera.cullingMask = 1 << layer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            gameObject.SetActive(true);
            if (manager != null) _director.Play();
        }

        private void AddScreen(Transform stage, string node, Material material, int layer)
        {
            var screen = new GameObject(node) { layer = layer };
            screen.transform.SetParent(stage, false);
            screen.AddComponent<MeshFilter>().sharedMesh = _screen;
            var renderer = screen.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Sample(float localTime)
        {
            if (_released || this == null) return;
            if (_camera == null || _director == null || !gameObject.activeInHierarchy)
            {
                Release();
                return;
            }
            _director.time = localTime;
            _director.Evaluate();
        }

        public void Release()
        {
            if (_released || this == null) return;
            _released = true;
            Restore();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable() => Restore();

        private void Restore()
        {
            if (!_ownsCamera) return;
            _ownsCamera = false;
            _viewportOwners--;
            if (_director != null) _director.Stop();
            if (_camera != null)
            {
                _camera.cullingMask = _mask;
                _camera.clearFlags = _clearFlags;
            }
            GameCameraManager.Instance.EndInstantCut();
        }
    }
}