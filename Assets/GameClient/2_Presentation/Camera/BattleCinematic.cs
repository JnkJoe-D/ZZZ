using System;
using ActionSystem;
using Cinemachine;
using Game.Framework;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Game.Presentation
{
    /// <summary>本地确认后接管视口。动作系统始终独占角色 Animator，导演控制机位、背景与独立演出骨架。</summary>
    public sealed class BattleCinematic : MonoBehaviour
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
        private bool _ownsCamera;
        private ActionSession _session;
        private float _end;

        // 仅识别帧零单引用演出。双引用旧片段仍由 AT 的通用相机进程处理。
        internal static BattleCinematic Begin(Transform actor, ActionSession session, float phase)
        {
            if (session?.Timeline == null) return null;
            foreach (var group in session.Timeline.Groups)
            {
                if (!group.isEnabled) continue;
                foreach (var track in group.tracks)
                {
                    if (!(track is ATEditor.CameraTrack) || !track.isEnabled || track.isMuted || !track.CanPlay) continue;
                    foreach (var item in track.clips)
                    {
                        if (!(item is ATEditor.CameraAnimationClip clip) || !clip.isEnabled ||
                            clip.timelineAsset != null || clip.cameraPrefab == null || clip.StartTime != 0 ||
                            phase >= clip.EndTime || !clip.cameraPrefab.TryGetComponent<BattleCinematic>(out var source))
                            continue;

                        var manager = GameCameraManager.Instance;
                        if (manager.MainCamera == null || manager.Brain == null || source._rig == null) return null;
                        var instance = Instantiate(source, actor, false);
                        try
                        {
                            instance._session = session;
                            instance._end = clip.EndTime;
                            instance.Bind(actor, manager);
                            instance.Sample(phase);
                            return instance;
                        }
                        catch (Exception e)
                        {
                            instance.Release();
                            GLog.Warning(LogTags.Camera, $"演出绑定失败，保留战斗视角。{e}");
                            return null;
                        }
                    }
                }
            }
            return null;
        }

        private void Bind(Transform actor, GameCameraManager manager)
        {
            if (_rig.playableAsset == null || _actorTrack == null || _stageTrack == null ||
                _screen == null || _flash == null || _backdrop == null ||
                _actorTrack.timelineAsset != _rig.playableAsset || _stageTrack.timelineAsset != _rig.playableAsset)
                throw new InvalidOperationException("演出资产缺失或轨道与导演不匹配");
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
            visual.avatar = actor.GetComponent<Animator>().avatar;
            visual.applyRootMotion = false;
            visual.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.gameObject.layer = layer;
                skin.updateWhenOffscreen = true;
            }
            _director.SetGenericBinding(_actorTrack, visual);
            bool hasCuts = false;
            foreach (var output in _director.playableAsset.outputs)
            {
                if (!(output.sourceObject is CinemachineTrack cuts)) continue;
                _director.SetGenericBinding(cuts, manager.Brain);
                hasCuts = true;
            }
            if (!hasCuts) throw new InvalidOperationException("缺少机位切换轨道");
            foreach (var lens in _director.GetComponentsInChildren<CinemachineVirtualCamera>(true))
                lens.m_Priority = -100;
            _camera = manager.MainCamera;
            _mask = _camera.cullingMask;
            _clearFlags = _camera.clearFlags;
            manager.BeginInstantCut();
            _ownsCamera = true;
            _camera.cullingMask = 1 << layer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            gameObject.SetActive(true);
            _director.Play();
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

        internal void Refresh(Transform active, ActionSession session, float phase)
        {
            if (active != transform.parent || _session != session || phase >= _end || _camera == null ||
                _director == null || !gameObject.activeInHierarchy)
            {
                Release();
                return;
            }
            Sample(phase);
        }

        private void Sample(float phase)
        {
            // 以动作当前相位求值，确认延迟、变速和暂停均不再叠加第二份 dt。
            _director.time = phase;
            _director.Evaluate();
        }

        internal void Release()
        {
            Restore();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable() => Restore();

        private void Restore()
        {
            if (!_ownsCamera) return;
            _ownsCamera = false;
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