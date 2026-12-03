using System;
using System.Collections.Generic;
using ATEditor;
using MAnimSystem;
using UnityEngine;

namespace Game.GamePlay.Online
{
    /// <summary>播放联机动作并通过角色控制器提交 Animator 根运动。</summary>
    internal sealed class OnlineAuthorityPlayback : IDisposable
    {
        private const float PhaseSeekThreshold = 0.1f;
        private const float EndPoseMargin = 0.001f;
        private const float PositionTolerance = 0.3f;
        private const float TeleportDistance = 2f;
        private const float MaxPositionCorrection = 0.12f;
        private const float YawTolerance = 15f;
        private const float MaxYawCorrection = 8f;
        private readonly ActionDirector _director;
        private readonly Animator _animator;
        private readonly DefaultTransformHandler _transform;
        private readonly DefaultAnimHandler _animation;
        private readonly OnlineAuthorityActions _actions;
        private readonly (long TimeUs, Vector3 Position, float Yaw)[] _rootHistory = new (long, Vector3, float)[64];
        private DefaultRootMotionHandler _motion;
        private IReadOnlyList<float> _boundaries;
        private ulong _seenInstance;
        private int _actionId;
        private long _startUs;
        private long _elapsedUs;
        private int _historyCount;
        private int _nextSample;
        private long _comparedThroughUs;

        public (int ActionId, ulong Instance)? PresentedAction { get; private set; }

        public OnlineAuthorityPlayback(GameObject owner, Animator animator, OnlineAuthorityActions actions,
            Transform combatTarget, OnlineCombatTarget combatState, float? mapAimRange = null)
        {
            _actions = actions;
            _animator = animator;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // 跨动作保持根运动开启，避免每次装配默认桥时重新初始化 Animator。
            _animator.applyRootMotion = true;
            var prefab = actions.Role.Prefab;
            var capsule = prefab.GetComponent<CharacterController>();
            owner.layer = prefab.layer;
            var controller = owner.AddComponent<CharacterController>();
            controller.height = actions.Role.GroundHeight > 0f ? actions.Role.GroundHeight : 1.6f;
            controller.radius = actions.Role.GroundRadius > 0f ? actions.Role.GroundRadius : 0.3f;
            controller.center = Vector3.up * (controller.height * 0.5f);
            controller.skinWidth = capsule != null ? capsule.skinWidth : 0.015f;
            controller.stepOffset = capsule != null ? capsule.stepOffset : 0.3f;
            controller.slopeLimit = capsule != null ? capsule.slopeLimit : 45f;
            controller.minMoveDistance = 0f;
            // 当前世界允许玩家彼此穿过，客户端仍对场景障碍做碰撞。
            controller.excludeLayers = (1 << owner.layer) | (capsule != null ? (int)capsule.excludeLayers : 0);

            _transform = new DefaultTransformHandler(owner);
            var movement = prefab.GetComponent<MovementComponent>();
            if (movement != null) _transform.TurnSpeed = movement.TurnSpeed;
            if (combatTarget != null && combatState != null)
                _transform.TargetFinder = new CombatTargetFinder(combatTarget, combatState, mapAimRange ?? actions.CombatAimRange);

            _director = owner.GetComponent<ActionDirector>() ?? owner.AddComponent<ActionDirector>();
            _director.PlayOnEnable = false;
            _director.UpdateAutomatically = false;
            _director.ApplyRootMotion = false;
            _director.PresentationTimeScale = 1f;
            var animation = animator.GetComponent<AnimComponent>() ?? animator.gameObject.AddComponent<AnimComponent>();
            _animation = new DefaultAnimHandler(animation, manuallyDriven: true);
            _director.ServiceProvider = (type, _) =>
            {
                if (type == typeof(IAnimationHandler)) return _animation;
                if (type == typeof(ITransformHandler)) return _transform;
                return null;
            };
        }

        public void Render(OnlineActionFrame frame, OnlineWorldActor actor)
        {
            var state = frame.Action;
            var direction = new Vector3((float)frame.MoveX, 0f, (float)frame.MoveZ);
            if (state.Instance != _seenInstance || state.ActionId != _actionId)
            {
                float remainingOldAction = (OnlineActionFrame.StartUs(state) - _startUs - _elapsedUs) / 1_000_000f;
                if (_director.IsPlaying && state.Instance == _seenInstance + 1 &&
                    remainingOldAction > 0f && remainingOldAction <= PhaseSeekThreshold)
                    Advance(remainingOldAction);

                _transform.InputDirection = direction;
                Start(frame);
            }
            else
            {
                _startUs = OnlineActionFrame.StartUs(state);
                _transform.InputDirection = direction;
                if (_director.IsPlaying && frame.ElapsedUs != _elapsedUs)
                {
                    float advance = (frame.ElapsedUs - _elapsedUs) / 1_000_000f;
                    _elapsedUs = frame.ElapsedUs;
                    if (advance < 0f || advance > PhaseSeekThreshold)
                    {
                        _director.Seek(Phase(_director.Timeline, (state.EntryUs + frame.ElapsedUs) / 1_000_000d));
                        _animation.Tick(0f);
                    }
                    else
                    {
                        Advance(advance);
                    }
                }
            }

            RecordRoot(frame.WorldUs);
            CorrectRoot(actor, frame.WorldUs);
        }

        private void RecordRoot(long worldUs)
        {
            if (_historyCount > 0)
            {
                int last = (_nextSample + _rootHistory.Length - 1) % _rootHistory.Length;
                if (worldUs == _rootHistory[last].TimeUs) return;
                // 从预测切回已确认动作时，显示时钟可能回退。
                if (worldUs < _rootHistory[last].TimeUs)
                    _historyCount = 0;
            }
            _rootHistory[_nextSample] = (worldUs, _transform.GetPosition(), _transform.GetRotation().eulerAngles.y);
            _nextSample = (_nextSample + 1) % _rootHistory.Length;
            _historyCount = Math.Min(_historyCount + 1, _rootHistory.Length);
        }

        private void CorrectRoot(OnlineWorldActor actor, long worldUs)
        {
            long stamp = actor.PoseUs;
            if (stamp <= _comparedThroughUs || stamp > worldUs) return;
            _comparedThroughUs = stamp;

            var newer = _rootHistory[(_nextSample + _rootHistory.Length - 1) % _rootHistory.Length];
            for (int i = 0; i < _historyCount; i++)
            {
                var older = _rootHistory[(_nextSample + _rootHistory.Length - 1 - i) % _rootHistory.Length];
                if (older.TimeUs > stamp)
                {
                    newer = older;
                    continue;
                }
                float weight = newer.TimeUs > older.TimeUs
                    ? (float)(stamp - older.TimeUs) / (newer.TimeUs - older.TimeUs) : 0f;
                var position = Vector3.Lerp(older.Position, newer.Position, weight);
                float yaw = Mathf.LerpAngle(older.Yaw, newer.Yaw, weight);
                var error = new Vector3(actor.Pose.X - position.x, 0f, actor.Pose.Z - position.z);
                float yawError = Mathf.DeltaAngle(yaw, actor.Pose.Yaw);
                if (error.sqrMagnitude <= PositionTolerance * PositionTolerance && Mathf.Abs(yawError) <= YawTolerance)
                    return;

                // 比较同一世界时刻的位姿，再把误差修到现在。预测领先期间不重复修同一次偏差。
                _comparedThroughUs = worldUs;
                if (error.sqrMagnitude >= TeleportDistance * TeleportDistance)
                    _transform.SetPosition(_transform.GetPosition() + error);
                else if (error.sqrMagnitude > PositionTolerance * PositionTolerance)
                    _transform.Move(Vector3.ClampMagnitude(error, MaxPositionCorrection));
                if (Mathf.Abs(yawError) > YawTolerance)
                    _transform.SetRotation(Quaternion.AngleAxis(Mathf.Clamp(yawError, -MaxYawCorrection, MaxYawCorrection),
                        Vector3.up) * _transform.GetRotation());
                return;
            }
        }

        private void Start(OnlineActionFrame frame)
        {
            var state = frame.Action;
            float age = frame.ElapsedUs / 1_000_000f;
            float blend = 0f;
            bool continuous = _director.IsPlaying && state.Instance == _seenInstance + 1 &&
                _actions.TryGetBlend(_actionId, state.ActionId, out blend) && age <= Mathf.Max(PhaseSeekThreshold, blend);

            _seenInstance = state.Instance;
            _actionId = state.ActionId;
            _startUs = OnlineActionFrame.StartUs(state);
            _elapsedUs = frame.ElapsedUs;
            if (!_actions.TryGet(_actionId, out var timeline))
            {
                PresentedAction = null;
                _director.Stop();
                Debug.LogError($"联机表现未配置权威动作 {_actionId}。", _director);
                return;
            }

            _boundaries = _actions.GetPlaybackBoundaries(_actionId);
            long startUs = continuous ? state.EntryUs : state.EntryUs + frame.ElapsedUs;
            using var prepared = _director.PrepareRequest(new TimelinePlaybackRequest(timeline,
                new TimelineTransitionParameters(continuous ? blend : 0f),
                new TimelineTimeParameters(Phase(timeline, startUs / 1_000_000d))));
            if (prepared == null) return;
            _motion = (DefaultRootMotionHandler)prepared.Context.GetService<IMotionWindowHandler>();
            if (!prepared.Start()) return;
            PresentedAction = (state.ActionId, state.Instance);

            // 新图先建立时间基线。停留、入场及 Seek 的取样不提交根运动。
            _animation.Tick(0f);
            if (continuous && age > 0f) Advance(age);
        }

        private void Advance(float remaining)
        {
            var timeline = _director.Timeline;
            float end = timeline.isLoop ? timeline.Duration : Mathf.Max(0f, timeline.Duration - EndPoseMargin);
            while (remaining > 0f && _director.IsPlaying)
            {
                float current = _director.CurrentTime;
                float next = end;
                foreach (float boundary in _boundaries)
                    if (boundary > current && boundary < next) next = boundary;

                float distance = next - current;
                float step = Mathf.Min(remaining, distance);
                if (step <= 0f || remaining - step == remaining) break;
                // 在当前片段生效时采样 Animator。默认桥拦截自动位移，手动图只提交一次。
                _animation.Tick(step);
                _director.ApplyRootMotion = true;
                try { _motion.ApplyRootMotion(_animator.deltaPosition, _animator.deltaRotation); }
                finally { _director.ApplyRootMotion = false; }
                _transform.DeltaTime = step;
                _director.Tick(step);
                remaining -= step;
                if (step == distance && (next < end || timeline.isLoop))
                    _animation.Tick(0f);
            }
        }

        private static float Phase(ActionTimeline timeline, double seconds) => timeline.isLoop
            ? (float)(seconds % timeline.Duration)
            : (float)Math.Clamp(seconds, 0d, Math.Max(0f, timeline.Duration - EndPoseMargin));

        private sealed class CombatTargetFinder : IATTargetFinder
        {
            private readonly Transform _target;
            private readonly OnlineCombatTarget _state;
            private readonly float _rangeSquared;

            public CombatTargetFinder(Transform target, OnlineCombatTarget state, float aimRange)
            {
                _target = target;
                _state = state;
                _rangeSquared = aimRange * aimRange;
            }

            public Transform FindTarget(GameObject owner)
            {
                if (_target == null || _state.Hp <= 0f) return null;
                var offset = _target.position - owner.transform.position;
                offset.y = 0f;
                return offset.sqrMagnitude > 0.000001f && offset.sqrMagnitude <= _rangeSquared ? _target : null;
            }
        }

        public void Dispose()
        {
            if (_director != null)
            {
                _director.Stop();
                _director.ServiceProvider = null;
            }
            _animation.Dispose();
        }
    }
}
