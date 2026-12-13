using System;
using System.Collections.Generic;
using ActionSystem;
using ATEditor;
using Game.GamePlay.ActionSystemIntegration.Role;
using EvadeRuntimeData = Game.GamePlay.EvadeRuntimeData;
using SkillCostOperation = Game.GamePlay.ActionSystemIntegration.SkillCostOperation;
using Game.Online.Protocol;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.App
{
    /// <summary>旁听已装配的角色。胜出路由与完成回流各自保留原系统的来源相位和顺序。</summary>
    internal sealed class OnlinePartyMemberLink : IDisposable
    {
        internal sealed class Transition
        {
            public OnlinePartyMemberLink Member;
            public WorldPartyInput Input;
            public WorldPartyInput OriginatingInput;
            public OnlinePartyThreats.Observation ObservedThreat;
            public string SwitchInput;
            public WorldPartyPoseSample SourcePose;
            public ActionSession Source;
            public ActionSession Target;
            public string Trigger;
            public string RouteKey = "";
            public uint Phase;
            public int SourceUs;
            public int? Timing;
            public string WindowTag;
            public long DecisionTimeUs;
            public bool Committed;
            public cfg.ZZZ.Skill CostSkill;
            public bool EvadeStarted;
        }

        private readonly OnlinePartyCatalog _catalog;
        private readonly ActionDirector _director;
        private readonly List<Transition> _ordered;
        private readonly Dictionary<ActionRequest, Transition> _executing = new();
        private readonly Dictionary<ActionSession, Transition> _starts = new();
        private readonly AS.ActionController _controller;
        private readonly Queue<(AS.InputSignal Signal, WorldPartyInput Input)> _inputHistory = new();
        private readonly Func<OnlinePartyThreats.Observation> _observeSwitchThreat;
        private readonly Func<bool> _predictingSwitch;
        private AS.ActionInputRuntime _input;
        private AS.InputDefinition _switchNext, _switchPrevious;
        private Func<AS.InputSignal, bool> _previousInputFilter;
        private Func<AS.InputSignal, bool> _inputFilter;
        private ActionSession _last;
        private float _lastPhase;
        private bool _reconciling;
        private readonly EvadeRuntimeData _evade;
        private uint _evadeSequence;
        public readonly int Definition;
        public readonly ActionRoleEntity Role;
        public ulong Instance { get; set; }
        public ulong ConfirmedInstance { get; set; }
        public uint PlacementGeneration { get; private set; }
        public bool Visible { get; set; }
        public bool ExitPlaying { get; set; }
        public bool Ready => _controller.CurrentSession != null;
#if UNITY_EDITOR
        internal OnlinePartyMotionTrace MotionTrace { get; set; }
#endif

        public OnlinePartyMemberLink(int definition, ActionRoleEntity role, OnlinePartyCatalog catalog, List<Transition> ordered,
            Func<OnlinePartyThreats.Observation> observeSwitchThreat, Func<bool> predictingSwitch, Func<long> worldTimeMs)
        {
            Definition = definition;
            Role = role;
            _evade = role.DataModule.Get<EvadeRuntimeData>();
            _evade.BindWorldClock(worldTimeMs);
            _catalog = catalog;
            _ordered = ordered;
            _observeSwitchThreat = observeSwitchThreat;
            _predictingSwitch = predictingSwitch;
            _controller = role.Player.Controller;
            _director = role.GetComponent<ActionDirector>();
            _last = _controller.CurrentSession;
            _controller.RequestExecuting += OnExecuting;
            _controller.RequestExecuted += OnExecuted;
            _controller.Started += OnStarted;
            role.Player.InputRuntimeChanged += BindInput;
            BindInput(role.Player.InputRuntime);
        }

        private void BindInput(AS.ActionInputRuntime input)
        {
            if (_input != null)
            {
                _input.Receiving -= OnInput;
                _input.StateChanged -= OnPhysical;
                if (_input.SubmissionFilter == _inputFilter)
                    _input.SubmissionFilter = _previousInputFilter;
            }
            _input = input;
            if (input == null) return;
            input.Receiving += OnInput;
            input.StateChanged += OnPhysical;
            var access = new Game.GamePlay.ActionSystemIntegration.Generated.InputAccess(input);
            access.TryGetSwitchNext(out _switchNext);
            access.TryGetSwitchPre(out _switchPrevious);
            _previousInputFilter = input.SubmissionFilter;
            _inputFilter = FilterRouteInput;
            input.SubmissionFilter = _inputFilter;
        }

        private bool FilterRouteInput(AS.InputSignal signal)
        {
            if (_previousInputFilter?.Invoke(signal) == false) return false;
            if (signal.Definition != _switchNext && signal.Definition != _switchPrevious) return true;
            // 队伍输入进入联机入口，不再同时触发角色动作里的切人路由。
            OnInput(signal);
            return false;
        }

        private void OnInput(AS.InputSignal signal)
        {
            string switchInput = signal.Phase != AS.InputPhase.Started ? null :
                signal.Definition == _switchPrevious ? "SwitchPre" : signal.Definition == _switchNext ? "SwitchNext" : null;
            var sample = RecordInput(signal.Definition, (uint)signal.Phase, signal.IsPressed, signal.Value, signal.Timestamp, switchInput);
            if (sample == null) return;
            sample.SampledPose = CapturePose();
            if (_inputHistory.Count == 128) _inputHistory.Dequeue();
            _inputHistory.Enqueue((signal, sample));
        }
        private void OnPhysical(AS.InputPhysicalState state) =>
            RecordInput(state.Definition, state.IsBaseline ? 5u : 4u, state.IsPressed, state.Value, state.Timestamp);

        private WorldPartyInput RecordInput(AS.InputDefinition definition, uint phase, bool pressed, Vector2 raw, double timestamp,
            string switchInput = null)
        {
            if (Instance == 0 || _reconciling || !_catalog.TryId(definition, out var id)) return null;
            var sample = new WorldPartyInput
            {
                Role = Definition, DefinitionGuid = id, Phase = phase,
                Pressed = pressed, RawX = raw.x, RawY = raw.y, SampledTimeUs = (long)(timestamp * 1000000d), SampledPhaseUs = Micros(_controller.CurrentTime)
            };
            _ordered.Add(new Transition
            {
                Member = this, Committed = true, Input = sample, SwitchInput = switchInput,
                ObservedThreat = switchInput == null ? null : _observeSwitchThreat()
            });
            return sample;
        }

        private void OnExecuting(ActionRequest request, RouteCandidate candidate, float phase)
        {
            if (_reconciling || _predictingSwitch()) return;

            string trigger = request.Kind switch
            {
                RouteRequestKind.Input => "input:" + _catalog.Id(request.Input.Definition),
                RouteRequestKind.SystemEvent => "event:" + _catalog.Id(request.Event),
                RouteRequestKind.Automatic => "auto",
                RouteRequestKind.DirectAsset => "direct",
                _ => throw new ArgumentOutOfRangeException()
            };
            var transition = new Transition
            {
                Member = this, Source = request.SourceSession,
                SourcePose = CapturePose(), DecisionTimeUs = (long)(Time.realtimeSinceStartupAsDouble * 1000000d),
                Timing = request.Kind == RouteRequestKind.Automatic ? (int)request.Timing : null,
                WindowTag = candidate.RequiredWindow?.Tag,
                Trigger = trigger, RouteKey = _catalog.RouteKey(candidate.SourceRoute),
                Phase = (uint)request.Input.Phase, SourceUs = Micros(phase),
                CostSkill = OnlinePartyResources.CostOf(candidate)
            };
            if (request.Kind == RouteRequestKind.Input)
                foreach (var recorded in _inputHistory)
                    if (recorded.Signal.Definition == request.Input.Definition && recorded.Signal.Phase == request.Input.Phase &&
                        recorded.Signal.Timestamp == request.Input.Timestamp)
                    {
                        transition.OriginatingInput = recorded.Input;

                    }
            _executing.Add(request, transition);
            _ordered.Add(transition);
        }

        private void OnExecuted(ActionExecutionResult result)
        {
            if (!_executing.TryGetValue(result.Request, out var transition)) return;
            _executing.Remove(result.Request);
            transition.Committed = result.Status == ActionExecutionStatus.Executed || result.Status == ActionExecutionStatus.Started;
            transition.Target = result.Session;
            transition.EvadeStarted = result.Status == ActionExecutionStatus.Started &&
                SkillCostOperation.IsEvadePress(result.Request.Kind, result.Request.Input);
            if (result.Session != null && _starts.TryGetValue(result.Session, out var duplicate))
            {
                duplicate.Committed = false;
                _starts.Remove(result.Session);
            }
        }

        private void OnStarted(ActionSession session)
        {
            var source = _last;
            _last = session;
            if (_reconciling || _predictingSwitch() || source == null) return;
            bool completed = session.CompletionSourceTime.HasValue;
            int sourceUs = Micros(session.CompletionSourceTime ?? _lastPhase);
            // 交接位姿在新动作第一次 Animator 采样前记录，仍属于来源实例。
            var sourcePose = completed ? CapturePose() : null;
            var transition = new Transition
            {
                Member = this, Source = source, Target = session,
                Trigger = completed ? "complete" : session.Action == _controller.DefaultAction ? "return-root" : "direct",
                SourceUs = sourceUs, SourcePose = sourcePose,
                Committed = true
            };
            _starts.Add(session, transition);
            _ordered.Add(transition);
        }

        internal WorldPartyPoseSample CapturePose()
        {
            _lastPhase = _controller.CurrentTime;
            var origin = Role.transform;
            var position = origin.position;
            return new WorldPartyPoseSample
            {
                Role = Definition, X = position.x, Z = position.z,
                Yaw = origin.eulerAngles.y, PlacementGeneration = PlacementGeneration
            };
        }

        internal void EvadeSent(uint sequence) => _evadeSequence = sequence;

        internal void ApplyEvade(WorldPartyActionState state)
        {
            // 每份权威回执都包含该角色的完整计数。旧回执不能覆盖下一次已起手的本机预测。
            if (!state.HasEvadeResetWorldMs || state.Sequence < _evadeSequence) return;
            foreach (var edge in _ordered)
                if (edge.Member == this && edge.Committed && edge.EvadeStarted) return;
            _evadeSequence = state.Sequence;
            _evade.ApplyAuthority(state.EvadeCount, state.EvadeResetWorldMs);
        }

        public void ApplyPlacement(WorldPartyPlacement placement, bool keepPredictedPosition = false)
        {
            if (placement == null || placement.Generation <= PlacementGeneration) return;
            PlacementGeneration = placement.Generation;
            if (keepPredictedPosition) return;
            Role.MovementComponent?.ResetAnimationSample();
            var origin = Role.transform;
            origin.rotation = Quaternion.Euler(0f, placement.Yaw, 0f);
            var position = new Vector3(placement.X, origin.position.y, placement.Z);
            var motor = _director.GetRunner()?.Context?.GetService<ITransformHandler>();
            if (motor != null) motor.SetPosition(position);
            else origin.position = position;
        }

        public void Flushed() => _starts.Clear();

        public void RestoreAction(WorldPartyActionState state, AS.ActionConfigAsset asset, long worldUs,
            AS.ActionTransitionItem transition = null)
        {
            Instance = state.Instance;
            Visible = state.Visible;
            _reconciling = true;
            try
            {
                float age = (state.EntryUs + state.SkippedUs + Math.Max(0L, worldUs - (long)state.Tick * Game.Online.Motion.WorldActionMotor.StepUs)) / 1000000f;
                float duration = asset.Timeline.Duration;
                float phase = asset.Timeline.isLoop && duration > 0f ? age % duration : Mathf.Min(age, Mathf.Max(0f, duration - 0.00001f));
                if (phase > 0f) Role.MovementComponent?.ResetAnimationSample();
                var blend = transition != null && transition.BlendDuration >= 0f
                    ? new TimelineTransitionParameters(transition.BlendDuration) : null;
                var restored = _controller.ForcePlay(asset, blend, new TimelineTimeParameters(phase));
#if UNITY_EDITOR
                MotionTrace?.Record($"restore seq={state.Sequence} rejected={state.Rejected} target={asset.name} start={phase:F3} result={restored?.State} playback={restored?.PlaybackId} error={restored?.Error?.Message}");
#endif
                _lastPhase = phase;
            }
            finally { _reconciling = false; }
        }

        private static int Micros(float time) => (int)Math.Min(int.MaxValue, Math.Max(0d, (double)time * 1000000d + 0.5d));

        public void Dispose()
        {
#if UNITY_EDITOR
            MotionTrace?.Dispose();
            MotionTrace = null;
#endif
            _evade.BindWorldClock(null);
            Role.Player.InputRuntimeChanged -= BindInput;
            BindInput(null);
            _controller.RequestExecuting -= OnExecuting;
            _controller.RequestExecuted -= OnExecuted;
            _controller.Started -= OnStarted;
            _starts.Clear();
            _executing.Clear();
        }
    }
}
