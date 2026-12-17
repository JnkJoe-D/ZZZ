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
        private readonly Dictionary<ActionConfigAsset, (ActionTimeline Timeline, float[] Boundaries, float HalfTurn)> _timelines = new();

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
            if (!_timelines.TryGetValue(action, out var cached))
            {
                var prepared = _host.ResolvePreparedTimeline(action);
                if (prepared == null) throw new InvalidOperationException("远端动作尚未准备：" + action.name);
                var timeline = Object.Instantiate(prepared);
                timeline.hideFlags = HideFlags.DontSave;
                float halfTurn = PairedHalfTurn(timeline);
                timeline.beforePlayEvents.Clear();
                timeline.onCompleteEvents.Clear();
                // 观察端根节点只由位姿缓冲写入。保留播放和模型层的视觉补偿。
                foreach (var group in timeline.Groups)
                    foreach (var track in group.tracks)
                        track.clips.RemoveAll(c => !(c is ATEditor.AnimationClip || c is ATEditor.AudioClip ||
                            c is OutlineClip || c is BuffClip { lifetimeMode: BuffClipLifetimeMode.ManageByClip } ||
                            c is VFXClip || c is CrossFlashClip || c is VisualFadingClip || c is VisualOffsetClip ||
                            c is VisualRotationOffsetClip || c is VisualOffsetRecoverClip));
                cached = (timeline, VisualBoundaries(timeline), halfTurn);
                _timelines.Add(action, cached);
            }
            member.Accept(state, action, cached.Timeline, cached.Boundaries, cached.HalfTurn, worldUs);
        }

        public void CollectVisibleModels(List<GameObject> models)
        {
            foreach (var member in _members.Values)
                if (member.View && member.View.activeInHierarchy) models.Add(member.View);
        }

        internal void QueueEvade(WorldPartyActionState state)
        {
            if (_members.TryGetValue((state.EntityId, state.Role), out var replica))
                replica.QueueEvade(state);
        }

        public GameObject View(long entity, int role) =>
            _members.TryGetValue((entity, role), out var member) ? member.View : null;

        public void ApplyPose(ulong tick, WorldPose pose)
        {
            if (_members.TryGetValue((pose.EntityId, pose.PartyRole), out var member))
                member.ApplyPose(tick, pose);
        }

        public bool TryReadDaze(long entity, int role, out float ratio, out bool stunned, out WorldEnemyClock clock)
        {
            clock = null;
            ratio = 0;
            stunned = false;
            return _members.TryGetValue((entity, role), out var member) && member.TryReadDaze(out ratio, out stunned, out clock);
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
            foreach (var cached in _timelines.Values) Object.Destroy(cached.Timeline);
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

        // 过滤物理轨道前只检查一次。只有同帧、等角的视觉反向补偿需要跨包处理。
        private static float PairedHalfTurn(ActionTimeline timeline)
        {
            float turnAt = -1f, counterAt = -1f;
            foreach (var group in timeline.Groups)
            foreach (var track in group.tracks)
            {
                if (!group.isEnabled || !track.isEnabled || track.isMuted) continue;
                foreach (var clip in track.clips)
                {
                    if (clip is RotationClip { isEnabled: true, referenceDirection: RotationReference.CurrentFacing,
                        updateFrequency: UpdateFrequency.OnceAtEnter, rotationMode: RotationMode.Immediate } turn &&
                        Mathf.Abs(Mathf.DeltaAngle(turn.localRotationOffset.y, 180f)) < .01f)
                        turnAt = turn.StartTime;
                    if (clip is VisualRotationOffsetClip { isEnabled: true, snapRootOnEnter: false,
                        autoRecoverInWindow: false } counter && Mathf.Abs(Mathf.DeltaAngle(counter.initialCounterYaw, 180f)) < .01f)
                        counterAt = counter.StartTime;
                }
            }
            return Mathf.Abs(turnAt - counterAt) < .001f ? turnAt : -1f;
        }

        private static float[] VisualBoundaries(ActionTimeline timeline)
        {
            var times = new SortedSet<float>();
            bool hasOffset = false;
            foreach (var group in timeline.Groups)
            foreach (var track in group.tracks)
            foreach (var clip in track.clips)
            {
                if (!group.isEnabled || !track.isEnabled || track.isMuted || !clip.isEnabled) continue;
                if (clip is VisualOffsetClip || clip is VisualOffsetRecoverClip) hasOffset = true;
                else if (!(clip is ATEditor.AnimationClip)) continue;
                times.Add(clip.StartTime);
                times.Add(clip.EndTime);
            }
            if (!hasOffset) return Array.Empty<float>();
            var result = new float[times.Count];
            times.CopyTo(result);
            return result;
        }

        private sealed class Replica : IDisposable
        {
            public ulong LatestInstance { get; private set; }
            private ulong _instance;
            public GameObject View => _root;
            private readonly GameObject _root;
            private readonly DefaultAnimHandler _animation;
            private readonly Animator _animator;
            private float[] _boundaries = Array.Empty<float>();
            private readonly ActionDirector _director;
            private ActionConfigAsset _action;
            private const int StepUs = Game.Online.Motion.WorldActionMotor.StepUs;
            private const int BufferSize = 8;
            private const int RenderDelayUs = OnlinePartyThreats.RenderDelayUs;
            private readonly List<PoseFrame> _poses = new(BufferSize);
            private readonly Queue<(WorldPartyActionState State, ActionConfigAsset Action, ActionTimeline Timeline, float[] Boundaries, float HalfTurn)> _actions = new();
            private uint _placementGeneration;
            private long _renderedUs, _timelineUs;
            private int _skippedUs;
            private float _halfTurnAt;
            private Quaternion _beforeTurn;
            private bool _hasBeforeTurn;

            private readonly struct PoseFrame
            {
                public readonly long TimeUs;
                public readonly Vector3 Position;
                public readonly Quaternion Facing;
                public readonly ulong Instance;
                public readonly int SkippedUs;
                public readonly long DelayUs;
                public readonly WorldEnemyClock Clock;

                public PoseFrame(long timeUs, float x, float z, float yaw, ulong instance, int skippedUs, WorldEnemyClock clock, long delayUs)
                {
                    TimeUs = timeUs;
                    Position = new Vector3(x, 0f, z);
                    Facing = Quaternion.Euler(0f, yaw, 0f);
                    Instance = instance;
                    SkippedUs = skippedUs;
                    DelayUs = delayUs;
                    Clock = clock;
                }
            }

            // 观察端只申请视觉句柄，不创建战斗状态或执行效果器。
            private sealed class ReplicaBuffVisuals : IBuffHandler, IBuffVisualSampler
            {
                private readonly GameObject _owner;
                private readonly Dictionary<string, BuffConfigAsset.VisualGroup> _active = new();
                internal ReplicaBuffVisuals(GameObject owner) => _owner = owner;
                public void OnBuffEnter(int buffId, string clipId, BuffClipLifetimeMode mode)
                {
                    OnBuffExit(buffId, clipId);
                    if (mode == BuffClipLifetimeMode.ManageByClip)
                        _active[clipId] = BuffConfigAsset.Find(buffId)?.PlayVisuals(_owner);
                }
                public void OnBuffExit(int buffId, string clipId)
                {
                    if (_active.TryGetValue(clipId, out var group)) group?.Dispose();
                    _active.Remove(clipId);
                }
                public void Sample(string clipId, float age, float duration)
                {
                    if (_active.TryGetValue(clipId, out var group)) group?.Sample(age, duration);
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
                var animator = _animator = model.GetComponentInChildren<Animator>(true);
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
                var buffs = new ReplicaBuffVisuals(_root);
                _director.ServiceProvider = (type, owner) => type == typeof(IBuffHandler) ? buffs :
                    type == typeof(IAnimationHandler) ? _animation :
                    type == typeof(ITransformHandler) ? motor : type == typeof(ICrossFlashHandler) ? flash : null;
            }

            public void Accept(WorldPartyActionState state, ActionConfigAsset action, ActionTimeline timeline, float[] boundaries, float halfTurn, long worldUs)
            {
                var placement = state.Placement;
                bool joining = LatestInstance == 0;
                if (joining || placement != null && placement.Generation > _placementGeneration)
                {
                    _placementGeneration = placement?.Generation ?? 0;
                    long time = Math.Max(_renderedUs, worldUs - RenderDelayUs);
                    var pose = state.Pose;
                    if (pose.EnemyClock != null)
                    {
                        // 中途入场的相位已经采到 observedTick，不能按整段世界时长再追一次。
                        time = (long)pose.EnemyClock.ObservedTick * StepUs;
                        _renderedUs = time;
                    }
                    var frame = new PoseFrame(time, joining ? pose.X : placement.X, joining ? pose.Z : placement.Z,
                        joining ? pose.YawDegrees : placement.Yaw, state.Instance, state.SkippedUs, pose.EnemyClock, pose.PartyDelayUs);
                    _poses.Clear();
                    _poses.Add(frame);
                    _root.transform.SetPositionAndRotation(frame.Position, frame.Facing);
                    _actions.Clear();
                    if (state.Instance != _instance) Play(state, action, timeline, boundaries, halfTurn, time);
                }
                else
                {
                    if (state.Pose?.EnemyClock is { } clock)
                        ApplyPose(clock.ObservedTick, state.Pose, true);
                    if (state.Instance > LatestInstance)
                        _actions.Enqueue((state, action, timeline, boundaries, halfTurn));
                }
                LatestInstance = state.Instance;
            }

            private void Play(WorldPartyActionState state, ActionConfigAsset next, ActionTimeline timeline, float[] boundaries, float halfTurn, long renderUs)
            {
                var edge = _action?.GetTransition(next);
                long startUs = state.Pose?.EnemyClock?.ActionStartUs ?? ((long)state.Tick * StepUs - state.ActionStartDelayUs);
                renderUs = AnimationTime(renderUs);
                long age = Math.Max(0L, renderUs - startUs);
                float phase = PlaybackPhase(timeline, state.EntryUs + state.SkippedUs + age);
                float? blend = _instance == 0 ? 0f : edge != null && edge.BlendDuration >= 0f ? edge.BlendDuration : (float?)null;
                _instance = state.Instance;
                if (!_director.PlayRequest(new TimelinePlaybackRequest(timeline,
                        new TimelineTransitionParameters(blend), new TimelineTimeParameters(phase))))
                    throw new InvalidOperationException("远端动作启动失败：" + next.name);
                _boundaries = boundaries;
                if (_boundaries.Length != 0) _animation.Tick(0f);
                _timelineUs = Math.Max(startUs, renderUs);
                _skippedUs = state.SkippedUs;
                _action = next;
                _halfTurnAt = halfTurn;
                _hasBeforeTurn = false;
            }

            private static float PlaybackPhase(ActionTimeline timeline, long timeUs)
            {
                float phase = timeUs / 1_000_000f;
                return timeline.isLoop && timeline.Duration > 0f
                    ? phase % timeline.Duration : Mathf.Clamp(phase, 0f, Mathf.Max(0f, timeline.Duration - 0.00001f));
            }

            public void ApplyPose(ulong tick, WorldPose pose, bool reliable = false)
            {
                if (pose.PlacementGeneration != _placementGeneration) return;
                long timeUs = (long)tick * StepUs;
                if (timeUs < _renderedUs || (timeUs == _renderedUs && !reliable)) return;
                int index = _poses.Count;
                while (index > 0 && _poses[index - 1].TimeUs > timeUs) index--;
                var frame = new PoseFrame(timeUs, pose.X, pose.Z, pose.YawDegrees, pose.PartyInstance,
                    pose.PartySkippedUs, pose.EnemyClock, pose.PartyDelayUs);
                if (index > 0 && _poses[index - 1].TimeUs == timeUs)
                {
                    // 开窗、关窗和动作变更可能在同一 tick，可靠消息按发送顺序覆盖。
                    if (reliable) _poses[index - 1] = frame;
                    return;
                }
                _poses.Insert(index, frame);
                if (_poses.Count > BufferSize) _poses.RemoveAt(0);
            }

            private ulong _lastEvade;
            private readonly Queue<WorldPartyActionState> _evades = new();
            private BuffConfigAsset.VisualGroup _success;
            private float _age, _duration;

            public void QueueEvade(WorldPartyActionState state)
            {
                if (state.Instance <= _lastEvade) return;
                _lastEvade = state.Instance;
                _evades.Enqueue(state);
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
                    Play(next.State, next.Action, next.Timeline, next.Boundaries, next.HalfTurn, Math.Max(start, _renderedUs));
                }
                AdvanceAnimation(nextUs);
                _renderedUs = nextUs;
                while (_evades.Count > 0 && (long)_evades.Peek().Tick * StepUs <= nextUs)
                {
                    _evades.Dequeue();
                    _success?.Dispose();
                    _age = 0;
                    _success = PerfectEvadeFeedback.Remote(_root, out _duration);
                }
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
                var rotation = InterpolateFacing(from, to, t);
                var root = _root.transform;
                if (root.position == position && root.rotation == rotation) return false;
                root.SetPositionAndRotation(position, rotation);
                return true;
            }

            private Quaternion InterpolateFacing(PoseFrame from, PoseFrame to, float t)
            {
                // 位姿包与片段进入可能相差几个采样。把两端先放到同一侧，再按本帧动画相位还原转身。
                if (_halfTurnAt < 0f || from.Instance != _instance || to.Instance != _instance)
                    return Quaternion.Slerp(from.Facing, to.Facing, t);
                float offset = _director.CurrentTime - _halfTurnAt;
                if (offset < -.15f)
                {
                    _beforeTurn = from.Facing;
                    _hasBeforeTurn = true;
                }
                if (!_hasBeforeTurn || offset < -.15f || offset > .15f)
                    return Quaternion.Slerp(from.Facing, to.Facing, t);
                var halfTurn = Quaternion.Euler(0f, 180f, 0f);
                Quaternion Unwrap(Quaternion q) => Quaternion.Angle(_beforeTurn, q) > 90f ? q * halfTurn : q;
                var continuous = Quaternion.Slerp(Unwrap(from.Facing), Unwrap(to.Facing), t);
                return offset >= 0f ? continuous * halfTurn : continuous;
            }

            // 位置按世界时刻插值，动画与失衡条在相同两份位姿之间读取怪物时钟。
            // 两个锚点的时差已经包含倍率，不能对播放步长再次应用减速。
            private long AnimationTime(long worldUs)
            {
                int i = _poses.Count - 1;
                if (i < 0) return worldUs;
                while (i > 0 && _poses[i].TimeUs > worldUs) i--;
                var from = _poses[i];
                long dt = Math.Max(0, worldUs - from.TimeUs);
                if (from.Clock == null)
                {
                    // 队员独立慢放。跨动作保留累计扣时，位置插值和网络缓冲仍取世界时间。
                    long delay = from.DelayUs;
                    if (i + 1 < _poses.Count)
                    {
                        var to = _poses[i + 1];
                        delay += (to.DelayUs - from.DelayUs) * dt / (to.TimeUs - from.TimeUs);
                    }
                    return worldUs - delay;
                }
                if (i + 1 < _poses.Count && _poses[i + 1].Clock is { } next)
                {
                    long duration = _poses[i + 1].TimeUs - from.TimeUs;
                    long elapsed = next.ClockUs - from.Clock.ClockUs;
                    // 如果丢包跨过自然截止点，按截止点分段。提前选择则服从实际时差。
                    long slowUs = (long)from.Clock.SlowUntilTick * StepUs - from.TimeUs;
                    if (slowUs > 0 && slowUs < duration)
                    {
                        long slowed = slowUs * from.Clock.ScalePermille / 1000;
                        if (elapsed == slowed + duration - slowUs)
                            return from.Clock.ClockUs + (dt <= slowUs
                                ? dt * from.Clock.ScalePermille / 1000
                                : slowed + dt - slowUs);
                    }
                    return from.Clock.ClockUs + (long)Math.Round(elapsed * (dt / (double)duration));
                }
                return from.Clock.ClockUs;
            }

            public bool TryReadDaze(out float ratio, out bool stunned, out WorldEnemyClock clock)
            {
                clock = null;
                ratio = 0;
                stunned = false;
                if (_poses.Count == 0 || _poses[0].Clock == null) return false;
                clock = _poses[0].Clock;
                stunned = clock.StunEndUs > 0 && clock.StunDurationUs > 0;
                ratio = stunned
                    ? Mathf.Clamp01((clock.StunEndUs - AnimationTime(_renderedUs)) / (float)clock.StunDurationUs)
                    : Mathf.Clamp01(clock.DazeRatio);
                return true;
            }

            private void AdvanceAnimation(long timeUs)
            {
                timeUs = AnimationTime(timeUs);
                if (timeUs <= _timelineUs) return;
                float delta = (timeUs - _timelineUs) / 1_000_000f;
                CharacterOutlineController.Advance(_root, delta);
                if (_success != null)
                {
                    _age += delta;
                    _success.Sample(_age, _duration);
                    if (_age >= _duration)
                    {
                        _success.Dispose();
                        _success = null;
                    }
                }
                if (_boundaries.Length == 0)
                {
                    _animation.Tick(delta);
                    _director.Tick(delta);
                }
                else AdvanceVisualAnimation(delta);
                _timelineUs = timeUs;
            }

            private void AdvanceVisualAnimation(float remaining)
            {
                // 在窗口切换前先结算上一段，避免低帧率跨过突进首帧或把起手位移带入视觉窗口。
                while (remaining > 0f && _director.IsPlaying)
                {
                    float time = _director.CurrentTime;
                    float step = remaining;
                    foreach (float boundary in _boundaries)
                        if (boundary > time) { step = Mathf.Min(step, boundary - time); break; }
                    if (remaining - step == remaining) break;
                    _animation.Tick(step);
                    if (_director.GetRunner()?.Context?.GetCachedService<IMotionWindowHandler>() is DefaultRootMotionHandler motion)
                        motion.ApplyVisualMotion(_animator.deltaPosition, step);
                    _director.Tick(step);
                    remaining -= step;
                    if (remaining > 0f) _animation.Tick(0f);
                }
            }

            public void Dispose()
            {
                if (_director != null)
                {
                    _director.Stop();
                    _director.ServiceProvider = null;
                }
                _success?.Dispose();
                CharacterOutlineController.Clear(_root);
                _animation.Dispose();
                if (_root == null) return;
                _root.SetActive(false);
                Object.Destroy(_root);
            }
        }
    }
}
