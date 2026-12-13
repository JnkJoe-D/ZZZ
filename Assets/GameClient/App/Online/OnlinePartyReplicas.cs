using System;
using System.Collections.Generic;
using ActionSystem;
using ATEditor;
using Game.Online.Protocol;
using Game.GamePlay;
using MAnimSystem;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.App
{
    /// <summary>远端成员只消费服务端确认。队伍交接期间切入和切出各有独立的图、位姿与生命周期。</summary>
    internal sealed class OnlinePartyReplicas : IDisposable
    {
        private readonly OnlinePartyCatalog _catalog;
        private readonly ActionSystemHost _host;
        private readonly Func<long, ulong, CrossFlashParameters, CrossFlashParameters?> _enemyFlash;
        private readonly Dictionary<(long, int), Replica> _members = new();
        private readonly Dictionary<ActionConfigAsset, ActionTimeline> _timelines = new();

        public OnlinePartyReplicas(OnlinePartyCatalog catalog, ActionSystemHost host,
            Func<long, ulong, CrossFlashParameters, CrossFlashParameters?> enemyFlash)
        {
            _catalog = catalog;
            _host = host;
            _enemyFlash = enemyFlash;
        }

        public void Apply(WorldPartyActionState state, long worldUs)
        {
            var key = (state.EntityId, state.Role);
            if (!_members.TryGetValue(key, out var member))
            {
                if (!state.Visible) return;
                var enemy = _catalog.IsEnemy(state.Role) ? _catalog.Settings.Enemy.Config : null;
                member = new Replica(_catalog.Model(state.Role), state.EntityId, state.Role, enemy, _enemyFlash);
                _members.Add(key, member);
            }
            if (state.Instance < member.LatestInstance) return;
            if (!state.Visible)
            {
                member.Dispose();
                _members.Remove(key);
                return;
            }
            var action = _catalog.Action(state.Role, state.ActionGuid);
            if (!_timelines.TryGetValue(action, out var timeline))
            {
                var prepared = _host.ResolvePreparedTimeline(action);
                if (prepared == null) throw new InvalidOperationException("远端动作尚未准备：" + action.name);
                timeline = Object.Instantiate(prepared);
                timeline.hideFlags = HideFlags.DontSave;
                timeline.beforePlayEvents.Clear();
                timeline.onCompleteEvents.Clear();
                // 观察端根节点只由位姿缓冲写入。保留播放和模型层的视觉补偿。
                foreach (var group in timeline.Groups)
                    foreach (var track in group.tracks)
                        track.clips.RemoveAll(c => !(c is ATEditor.AnimationClip || c is ATEditor.AudioClip ||
                            c is VFXClip || c is CrossFlashClip || c is VisualFadingClip || c is VisualOffsetClip ||
                            c is VisualRotationOffsetClip || c is VisualOffsetRecoverClip));
                _timelines.Add(action, timeline);
            }
            member.Accept(state, action, timeline, worldUs);
        }

        public GameObject View(long entity, int role) =>
            _members.TryGetValue((entity, role), out var member) ? member.View : null;

        public void ApplyPose(ulong tick, WorldPose pose)
        {
            if (_members.TryGetValue((pose.EntityId, pose.PartyRole), out var member))
                member.ApplyPose(tick, pose);
        }

        public void Tick(long worldUs)
        {
            bool moved = false;
            foreach (var member in _members.Values) moved |= member.Tick(worldUs);
            if (moved) Physics.SyncTransforms();
        }

        public void Remove(long entity)
        {
            var obsolete = new List<(long, int)>();
            foreach (var entry in _members)
                if (entry.Key.Item1 == entity) { entry.Value.Dispose(); obsolete.Add(entry.Key); }
            foreach (var key in obsolete) _members.Remove(key);
        }

        public void Dispose()
        {
            foreach (var member in _members.Values) member.Dispose();
            _members.Clear();
            foreach (var timeline in _timelines.Values) Object.Destroy(timeline);
            _timelines.Clear();
        }

        private sealed class EnemyFlashHandler : ICrossFlashHandler
        {
            private readonly ATCrossFlashHandler _effect = new(null);
            private readonly Func<CrossFlashParameters, CrossFlashParameters?> _filter;

            public EnemyFlashHandler(Func<CrossFlashParameters, CrossFlashParameters?> filter) => _filter = filter;

            public void TriggerCrossFlash(Vector3 worldPosition, Transform target, Vector3 offset, in CrossFlashParameters parameters)
            {
                if (_filter(parameters) is { } visible)
                    _effect.TriggerCrossFlash(worldPosition, target, offset, visible);
            }
        }

        private sealed class Replica : IDisposable
        {
            public ulong LatestInstance { get; private set; }
            private ulong _instance;
            public GameObject View => _root;
            private readonly GameObject _root;
            private readonly DefaultAnimHandler _animation;
            private readonly ActionDirector _director;
            private ActionConfigAsset _action;
            private const int StepUs = Game.Online.Motion.WorldActionMotor.StepUs;
            private const int BufferSize = 8;
            private const int RenderDelayUs = OnlinePartyThreats.RenderDelayUs;
            private readonly List<PoseFrame> _poses = new(BufferSize);
            private readonly Queue<(WorldPartyActionState State, ActionConfigAsset Action, ActionTimeline Timeline)> _actions = new();
            private uint _placementGeneration;
            private long _renderedUs, _timelineUs;
            private int _skippedUs;

            private readonly struct PoseFrame
            {
                public readonly long TimeUs;
                public readonly Vector3 Position;
                public readonly Quaternion Facing;
                public readonly ulong Instance;
                public readonly int SkippedUs;

                public PoseFrame(long timeUs, float x, float z, float yaw, ulong instance, int skippedUs)
                {
                    TimeUs = timeUs;
                    Position = new Vector3(x, 0f, z);
                    Facing = Quaternion.Euler(0f, yaw, 0f);
                    Instance = instance;
                    SkippedUs = skippedUs;
                }
            }

            public Replica(GameObject prefab, long entity, int role, MonsterConfigAsset enemy,
                Func<long, ulong, CrossFlashParameters, CrossFlashParameters?> enemyFlash)
            {
                _root = new GameObject($"Remote {entity} / {role}");
                if (enemy != null && enemy.Prefab.TryGetComponent<CharacterController>(out var body))
                {
                    // 仅交给物理查询和本地移动。命中、受击和 AI 仍由世界负责。
                    _root.layer = body.gameObject.layer;
                    var contact = _root.AddComponent<CapsuleCollider>();
                    contact.center = body.center;
                    contact.radius = body.radius;
                    contact.height = body.height;
                }
                var model = Object.Instantiate(prefab, _root.transform, false);
                model.tag = "Untagged";
                if (enemy != null)
                {
                    // 只标记模型渲染节点。远端角色和怪物根节点的碰撞层保持不变。
                    int layer = LayerMask.NameToLayer("EnemyVisual");
                    foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                        renderer.gameObject.layer = layer;
                }
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                var animator = model.GetComponentInChildren<Animator>(true);
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                // 保留根运动提取，避免根轨迹留在骨架姿势中。世界位姿只由快照写入。
                var rootMotion = animator.GetComponent<AnimatorRootMotionBridge>() ??
                                 animator.gameObject.AddComponent<AnimatorRootMotionBridge>();
                rootMotion.DiscardRootMotion = true;
                animator.applyRootMotion = true;
                var graph = animator.GetComponent<AnimComponent>() ?? animator.gameObject.AddComponent<AnimComponent>();
                graph.Initialize();
                _animation = new DefaultAnimHandler(graph, manuallyDriven: true, ownsGraph: false);
                var motor = new DefaultTransformHandler(_root);
                _director = _root.AddComponent<ActionDirector>();
                _director.PlayOnEnable = false;
                _director.ApplyRootMotion = false;
                _director.UpdateAutomatically = false;
                ICrossFlashHandler flash = enemy == null ? new ATCrossFlashHandler(null) :
                    new EnemyFlashHandler(parameters => enemyFlash(entity, _instance, parameters));
                _director.ServiceProvider = (type, owner) => type == typeof(IAnimationHandler) ? _animation :
                    type == typeof(ITransformHandler) ? motor : type == typeof(ICrossFlashHandler) ? flash : null;
            }

            public void Accept(WorldPartyActionState state, ActionConfigAsset action, ActionTimeline timeline, long worldUs)
            {
                var placement = state.Placement;
                bool joining = LatestInstance == 0;
                if (joining || placement != null && placement.Generation > _placementGeneration)
                {
                    _placementGeneration = placement?.Generation ?? 0;
                    long time = Math.Max(_renderedUs, worldUs - RenderDelayUs);
                    var pose = state.Pose;
                    var frame = new PoseFrame(time, joining ? pose.X : placement.X, joining ? pose.Z : placement.Z,
                        joining ? pose.YawDegrees : placement.Yaw, state.Instance, state.SkippedUs);
                    _poses.Clear();
                    _poses.Add(frame);
                    _root.transform.SetPositionAndRotation(frame.Position, frame.Facing);
                    _actions.Clear();
                    if (state.Instance != _instance) Play(state, action, timeline, time);
                }
                else if (state.Instance > LatestInstance)
                    _actions.Enqueue((state, action, timeline));
                LatestInstance = state.Instance;
            }

            private void Play(WorldPartyActionState state, ActionConfigAsset next, ActionTimeline timeline, long renderUs)
            {
                var edge = _action?.GetTransition(next);
                long startUs = (long)state.Tick * StepUs;
                long age = Math.Max(0L, renderUs - startUs);
                float phase = PlaybackPhase(timeline, state.EntryUs + state.SkippedUs + age);
                float? blend = _instance == 0 ? 0f : edge != null && edge.BlendDuration >= 0f ? edge.BlendDuration : (float?)null;
                _instance = state.Instance;
                if (!_director.PlayRequest(new TimelinePlaybackRequest(timeline,
                        new TimelineTransitionParameters(blend), new TimelineTimeParameters(phase))))
                    throw new InvalidOperationException("远端动作启动失败：" + next.name);
                _timelineUs = Math.Max(startUs, renderUs);
                _skippedUs = state.SkippedUs;
                _action = next;
            }

            private static float PlaybackPhase(ActionTimeline timeline, long timeUs)
            {
                float phase = timeUs / 1_000_000f;
                return timeline.isLoop && timeline.Duration > 0f
                    ? phase % timeline.Duration : Mathf.Clamp(phase, 0f, Mathf.Max(0f, timeline.Duration - 0.00001f));
            }

            public void ApplyPose(ulong tick, WorldPose pose)
            {
                if (pose.PlacementGeneration != _placementGeneration) return;
                long timeUs = (long)tick * StepUs;
                if (timeUs <= _renderedUs) return;
                int index = _poses.Count;
                while (index > 0 && _poses[index - 1].TimeUs > timeUs) index--;
                if (index > 0 && _poses[index - 1].TimeUs == timeUs) return;
                _poses.Insert(index, new PoseFrame(timeUs, pose.X, pose.Z, pose.YawDegrees, pose.PartyInstance, pose.PartySkippedUs));
                if (_poses.Count > BufferSize) _poses.RemoveAt(0);
            }

            public bool Tick(long worldUs)
            {
                if (_poses.Count == 0) return false;
                long nextUs = Math.Max(_renderedUs, Math.Min(worldUs - RenderDelayUs, _poses[_poses.Count - 1].TimeUs));
                while (_actions.Count > 0 && (long)_actions.Peek().State.Tick * StepUs <= nextUs)
                {
                    var next = _actions.Dequeue();
                    long start = (long)next.State.Tick * StepUs;
                    AdvanceAnimation(start);
                    Play(next.State, next.Action, next.Timeline, Math.Max(start, _renderedUs));
                }
                AdvanceAnimation(nextUs);
                _renderedUs = nextUs;
                while (_poses.Count >= 2 && _poses[1].TimeUs <= nextUs) _poses.RemoveAt(0);
                var from = _poses[0];
                var to = _poses.Count > 1 ? _poses[1] : from;
                if (from.TimeUs <= nextUs && from.Instance == _instance && from.SkippedUs > _skippedUs &&
                    _director.IsPlaying && _director.Timeline != null)
                {
                    // 只重现服务器确认的有意跳段。自然回卷仍由 Runner 推进。
                    _director.Seek(PlaybackPhase(_director.Timeline,
                        (long)(_director.CurrentTime * 1_000_000f) + from.SkippedUs - _skippedUs));
                    _skippedUs = from.SkippedUs;
                }
                float t = to.TimeUs > from.TimeUs ? (nextUs - from.TimeUs) / (float)(to.TimeUs - from.TimeUs) : 0f;
                var position = Vector3.Lerp(from.Position, to.Position, t);
                var rotation = Quaternion.Slerp(from.Facing, to.Facing, t);
                var root = _root.transform;
                if (root.position == position && root.rotation == rotation) return false;
                root.SetPositionAndRotation(position, rotation);
                return true;
            }

            private void AdvanceAnimation(long timeUs)
            {
                if (timeUs <= _timelineUs) return;
                float delta = (timeUs - _timelineUs) / 1_000_000f;
                _animation.Tick(delta);
                _director.Tick(delta);
                _timelineUs = timeUs;
            }

            public void Dispose()
            {
                if (_director != null)
                {
                    _director.Stop();
                    _director.ServiceProvider = null;
                }
                _animation.Dispose();
                if (_root == null) return;
                _root.SetActive(false);
                Object.Destroy(_root);
            }
        }
    }
}
