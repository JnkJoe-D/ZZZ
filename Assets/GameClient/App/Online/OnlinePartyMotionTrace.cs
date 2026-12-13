#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using ActionSystem;
using ATEditor;
using Game.GamePlay;
using MAnimSystem;
using UnityEngine;

namespace Game.App
{
    /// <summary>观察本机最终骨骼姿势，并与逻辑时间轴、动画图和顿帧时钟对照。</summary>
    internal sealed class OnlinePartyMotionTrace : IDisposable
    {
        private const double SampleStep = .05;
        private const double PoseHoldThreshold = .30;
        private static readonly string[] BodyParts = { "pelvis", "spine", "head", "upperarm", "forearm", "thigh", "calf" };

        private readonly OnlinePartyMemberLink _member;
        private readonly ActionController _controller;
        private readonly ActionDirector _director;
        private readonly AnimComponent _animation;
        private readonly Transform[] _bones;
        private readonly Quaternion[] _rotations;
        private readonly Vector3[] _positions;
        private readonly Action<string> _write;
        private ActionSession _session;
        private StateBase _animationState;
        private Vector3 _rootPosition;
        private float _timelineTime, _animationTime;
        private double _nextSample, _nextReport, _watchUntil, _poseMovedAt, _timelineMovedAt, _animationMovedAt;
        private bool _hasSample, _poseHeld;

        public OnlinePartyMotionTrace(OnlinePartyMemberLink member, Action<string> write)
        {
            _member = member;
            _write = write;
            _controller = member.Role.Player.Controller;
            _director = member.Role.GetComponent<ActionDirector>();
            _animation = member.Role.GetComponentInChildren<AnimComponent>(true);
            var animator = _animation?.Animator;
            _bones = animator == null ? Array.Empty<Transform>() :
                animator.GetComponentsInChildren<Transform>(true).Where(bone =>
                    BodyParts.Any(part => bone.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0))
                    .Take(24).ToArray();
            _rotations = new Quaternion[_bones.Length];
            _positions = new Vector3[_bones.Length];
            Record($"attached bones={_bones.Length} animator={animator?.name}");
            _controller.Started += Started;
            _controller.Completed += Ended;
            _controller.Interrupted += Ended;
            _controller.Failed += Ended;
            _controller.RequestExecuted += RequestExecuted;
            Record($"attached animator={animator?.name} bones={string.Join(",", _bones.Select(bone => bone.name))}");
        }

        public void Hit(uint sequence, ulong instance, string action)
        {
            _watchUntil = Time.realtimeSinceStartupAsDouble + 8;
            Record($"hit seq={sequence} serverInstance={instance} target={action} source={_controller.CurrentSession?.Action.name}");
        }

        public void Record(string detail) => _write($"role={_member.Definition} instance={_member.Instance} {detail}");

        public void Sample(bool controlled)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool watching = now < _watchUntil;
            if (!controlled && !watching)
            {
                _hasSample = _poseHeld = false;
                return;
            }
            if (now < _nextSample) return;
            _nextSample = now + SampleStep;

            var session = _controller.CurrentSession;
            float phase = _director != null ? _director.CurrentTime : _controller.CurrentTime;
            bool graphValid = _animation != null && _animation.Graph.IsValid();
            var state = graphValid && _animation.LayerCount > 0 ? _animation.GetCurrentState() : null;
            float clipTime = state?.Time ?? 0;
            float boneAngle = 0, boneDistance = 0;
            for (int i = 0; i < _bones.Length; i++)
            {
                var rotation = _bones[i].localRotation;
                var position = _bones[i].localPosition;
                if (_hasSample)
                {
                    boneAngle = Mathf.Max(boneAngle, Quaternion.Angle(rotation, _rotations[i]));
                    boneDistance = Mathf.Max(boneDistance, Vector3.Distance(position, _positions[i]));
                }
                _rotations[i] = rotation;
                _positions[i] = position;
            }

            bool actionChanged = session != _session || state != _animationState;
            if (!_hasSample || boneAngle > .12f || boneDistance > .0002f) _poseMovedAt = now;
            if (!_hasSample || session != _session || Mathf.Abs(phase - _timelineTime) > .0001f) _timelineMovedAt = now;
            if (!_hasSample || state != _animationState || Mathf.Abs(clipTime - _animationTime) > .0001f) _animationMovedAt = now;
            var root = _member.Role.transform.position;
            float rootDistance = _hasSample ? Vector3.Distance(root, _rootPosition) : 0;
            _session = session;
            _animationState = state;
            _timelineTime = phase;
            _animationTime = clipTime;
            _rootPosition = root;
            _hasSample = true;

            bool held = _bones.Length != 0 && now - _poseMovedAt >= PoseHoldThreshold;
            if (!actionChanged && held == _poseHeld && now < _nextReport) return;
            string label = held != _poseHeld ? (held ? "pose-held" : "pose-resumed") : "sample";
            _poseHeld = held;
            _nextReport = now + (watching || held ? .25 : .50);

            var clock = _member.Role.Clock;
            var hitStop = TimeManager.Instance.GetHitStopTrace(clock);
            var animator = _animation?.Animator;
            var layers = new StringBuilder();
            if (graphValid)
                for (int i = 0; i < _animation.LayerCount; i++)
                {
                    var layer = _animation.GetLayer(i);
                    var current = layer.GetCurrentState();
                    var clip = current as AnimState;
                    layers.Append(FormattableString.Invariant(
                        $" [{i}:{clip?.Clip?.name ?? current?.GetType().Name ?? "-"} t={current?.Time:F3}/{clip?.Length:F3} end={clip?.IsDone} speed={current?.Speed:F3} weight={current?.Weight:F3} layerWeight={layer.Weight:F3}]"));
                }

            string playback = FormattableString.Invariant(
                $"{label} action={session?.Action.name} playback={session?.PlaybackId} session={session?.State} phase={phase:F3}/{session?.Timeline.Duration:F3} director={_director?.GetRunner()?.CurrentState} next={session?.Action.CompleteAction?.name}");
            string pose = FormattableString.Invariant(
                $"poseStill={now - _poseMovedAt:F3} timelineStill={now - _timelineMovedAt:F3} clipStill={now - _animationMovedAt:F3} poseAngle={boneAngle:F3} poseDistance={boneDistance:F5} rootDelta={rootDistance:F4}");
            string clocks = FormattableString.Invariant(
                $"roleScale={clock?.EffectiveScale:F3} gameplayScale={TimeManager.Instance.FinalGameplayScale:F3} directorScale={_director?.PresentationTimeScale:F3} unityScale={Time.timeScale:F3} hitStopCount={hitStop.Count} hitStopRemaining={hitStop.Remaining:F3}");
            Record($"{playback} {pose} {clocks} graphPlaying={graphValid && _animation.Graph.IsPlaying()} animatorEnabled={animator?.isActiveAndEnabled} culling={animator?.cullingMode} layers={layers}");
        }

        private void Started(ActionSession session) =>
            Record($"started playback={session.PlaybackId} action={session.Action.name} prev={session.PreviousAction?.name} phase={_controller.CurrentTime:F3}");

        private void Ended(ActionSession session) =>
            Record($"ended playback={session.PlaybackId} action={session.Action.name} result={session.State} exit={session.CompletionSourceTime} error={session.Error?.Message}");

        private void RequestExecuted(ActionExecutionResult result)
        {
            var request = result.Request;
            if (result.Status is ActionExecutionStatus.Started or ActionExecutionStatus.Failed ||
                request.Kind == RouteRequestKind.DirectAsset)
                Record($"route id={request.RequestId} kind={request.Kind} source={request.SourceSession?.Action.name} input={request.Input.Definition?.name} target={result.Session?.Action.name ?? request.RequestedAction?.name} result={result.Status} cause={result.Reason}");
        }

        public void Dispose()
        {
            _controller.Started -= Started;
            _controller.Completed -= Ended;
            _controller.Interrupted -= Ended;
            _controller.Failed -= Ended;
            _controller.RequestExecuted -= RequestExecuted;
        }
    }
}
#endif
