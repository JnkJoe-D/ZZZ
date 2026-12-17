using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Numerics;
using System.Threading.Tasks;
using Game.Online.Motion;
using Game.Online.Protocol;

namespace Game.GamePlay.Online
{
    /// <summary>一次地图入场、角色列表、移动输入和动作事件的生命周期。</summary>
    internal sealed class OnlineWorldSession : IDisposable
    {
        private readonly OnlineSession _control;
        private readonly OnlineWorldCompatibility _compatibility;
        private readonly Func<int, OnlineMotionCatalog> _selectRoleMotion;
        private readonly bool _enablePrediction;
        private OnlineMovePrediction _prediction;
        private OnlineMotionCatalog _motion;
        private readonly Dictionary<long, OnlineWorldActor> _actors = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private WorldNetHandler _handler;
        private int _entryVersion;
        private double _joinDeadline;
        private double _sendInterval;
        private double _nextSend;
        private ulong _lastSnapshot;
        private double _lastSnapshotAt;
        private uint _lastInput;
        private uint _lastStrikeInput;
        private uint _lastEvadeInput;
        private uint _moveGeneration;
        private bool _movePressed;
        private string _pendingFailure;
        public event Action<int[], OnlineRoster> PartyRoster;
        public event Action<WorldPartyActionState> PartyAction;
        public event Action<WorldChainState> ChainChanged;
        private WorldChainState _chain;
        private ulong _latestWindow;
        private long _chainRemainingUs;
        public bool ChainChoicePending { get; private set; }
        public bool HasChainWindow => _chain != null;
        public WorldChainState ChainWindow => _chain?.Clone();

        // UI 每帧读取剩余量，延迟快照不能把倒计时拨回去。只有服务端结果会关闭窗口。
        public long ChainRemainingUs
        {
            get
            {
                if (_chain == null) return 0;
                long remaining = (long)_chain.DeadlineTick * WorldActionMotor.StepUs - PartyTimeUs;
                return _chainRemainingUs = Math.Clamp(remaining, 0L, _chainRemainingUs);
            }
        }

        public bool TryChooseChain(ulong windowId, int? role)
        {
            if (!IsInWorld || _handler == null || _chain == null || _chain.WindowId != windowId ||
                ChainChoicePending || ChainRemainingUs <= 0 ||
                (role.HasValue && !_chain.Candidates.Contains(role.Value))) return false;
            var request = new WorldChainChoice { WindowId = windowId, EnemyEntity = _chain.EnemyEntity };
            if (role.HasValue) request.Role = role.Value;
            else request.Decline = true;
            _handler.SendChainChoice(request);
            ChainChoicePending = true;
            return true;
        }

        private void ReceiveChain(WorldChainState state)
        {
            if (!IsInWorld || state.OwnerEntity != LocalEntityId || state.EnemyEntity <= 0) return;
            if (state.Status == ChainStatus.Opened)
            {
                if (state.WindowId <= _latestWindow || state.DeadlineTick <= state.StartTick ||
                    state.DeadlineTick > (ulong)(long.MaxValue / WorldActionMotor.StepUs)) return;
                _latestWindow = state.WindowId;
                _chain = state.Clone();
                _chainRemainingUs = (long)(state.DeadlineTick - state.StartTick) * WorldActionMotor.StepUs;
            }
            else
            {
                if (_chain == null || state.WindowId != _chain.WindowId || state.EnemyEntity != _chain.EnemyEntity)
                    return;
                if (state.Status is ChainStatus.Selected or ChainStatus.Declined or ChainStatus.Expired)
                    _chain = null;
                else if (state.Status != ChainStatus.Rejected) return;
            }
            ChainChoicePending = false;
            ChainChanged?.Invoke(state);
        }

        public event Action<ulong, WorldPose> PartyPose;
        public event Action<long> PartyLeft;
        public event Action<OnlineCombatHit> CombatHit;
        public void Submit(WorldPartyActionIntent action) => _handler?.SendPartyAction(action);
        public void Submit(WorldPartyInput input) => _handler?.SendPartyInput(input);
        public void Submit(WorldPartyPoseSample pose) => _handler?.SendPartyPose(pose);
        public void ReportPartyFailure(string message) => _pendingFailure ??= message;

        public IReadOnlyDictionary<long, OnlineWorldActor> Actors => _actors;
        public int OnlinePlayerCount
        {
            get
            {
                int count = 0;
                foreach (var actor in _actors.Values)
                    if (actor.PlayerId > 0) count++;
                return count;
            }
        }
        public bool Connecting { get; private set; }
        public bool IsInWorld => LocalEntityId != 0;
        public bool UsesAuthority => _compatibility.UsesAuthority;
        public OnlineCombatTarget CombatTarget { get; private set; }
        // 远端播放延迟一个世界步，为动作确认和方向样本留出时间。缺包时走到最新确认时刻。
        public long RemotePresentationUs => (long)_lastSnapshot * WorldActionMotor.StepUs +
            (long)Math.Clamp((_clock.Elapsed.TotalSeconds - _lastSnapshotAt) * 1_000_000d, 0, WorldActionMotor.StepUs);
        /// <summary>入场和快照给出世界 Tick，用于首次重建已播到中途的成员。</summary>
        public long PartyTimeUs => (long)_lastSnapshot * WorldActionMotor.StepUs +
            (long)(Math.Max(0d, _clock.Elapsed.TotalSeconds - _lastSnapshotAt) * 1000000d);
        public long LocalEntityId { get; private set; }
        public int LocalCharacterDefinitionId { get; private set; }
        public float ArenaHalfSize { get; private set; }
        public string Failure { get; private set; }

        public OnlineWorldSession(OnlineSession control, OnlineWorldCompatibility compatibility,
            OnlineMotionCatalog motion = null, bool enablePrediction = true,
            Func<int, OnlineMotionCatalog> selectRoleMotion = null)
        {
            _control = control;
            _compatibility = compatibility;
            _selectRoleMotion = selectRoleMotion;
            _enablePrediction = enablePrediction;
            SetLocalMotion(motion);
        }

        private void SetLocalMotion(OnlineMotionCatalog motion)
        {
            _motion = motion;
            _prediction = _enablePrediction && motion != null ? new OnlineMovePrediction(motion) : null;
        }

        public bool TryGetPredicted(out OnlineActionFrame frame)
        {
            if (_prediction != null && _handler != null)
                return _prediction.TryGet(_clock.Elapsed.TotalSeconds, _handler.RoundTripMilliseconds, out frame);
            frame = default;
            return false;
        }

        public async Task EnterAsync()
        {
            if (_control.Busy || _control.Roster == null || Connecting || IsInWorld)
                return;

            Connecting = true;
            Failure = null;
            var entry = ++_entryVersion;
            try
            {
                var (endpoint, admissionRoster) = await _control.RequestWorldTicketAsync(_compatibility);
                if (entry != _entryVersion) return;

                ArenaHalfSize = endpoint.ArenaHalfSize;
                if (UsesAuthority && endpoint.TickRate != WorldActionMotor.TickRate)
                    throw new IOException("世界 Tick 频率与联机动作配置不一致。");
                _sendInterval = 1d / endpoint.TickRate;
                _joinDeadline = _clock.Elapsed.TotalSeconds + 5;
                _handler = new WorldNetHandler(endpoint);
                _handler.Joined += Join;
                _handler.PartyRoster += ids => PartyRoster?.Invoke(ids, admissionRoster);
                _handler.ChainState += ReceiveChain;
                _handler.PartyAction += state =>
                {
                    if (!state.PerfectEvade && state.EntityId == LocalEntityId) LocalCharacterDefinitionId = state.ActiveRole;
                    PartyAction?.Invoke(state);
                };
                _handler.PartyPose += (tick, pose) =>
                {
                    if (tick > _lastSnapshot)
                    {
                        _lastSnapshot = tick;
                        _lastSnapshotAt = _clock.Elapsed.TotalSeconds;
                    }
                    PartyPose?.Invoke(tick, pose);
                };
                _handler.ActorJoined += AddActor;
                _handler.ActorLeft += RemoveActor;
                _handler.ActorAction += ApplyAction;
                _handler.ActionStarted += ApplyAuthoritativeAction;
                _handler.CombatHit += ApplyCombatHit;
                _handler.Snapshot += ApplySnapshot;
                _handler.Closed += reason => _pendingFailure ??= reason;
                _handler.Connect();
            }
            catch (OnlineRequestException ex)
            {
                if (entry == _entryVersion) Fail(ex.Message);
            }
            catch (SocketException)
            {
                if (entry == _entryVersion) Fail("无法连接世界服务器。");
            }
            catch (IOException ex)
            {
                if (entry == _entryVersion) Fail(ex.Message);
            }
            catch (OperationCanceledException)
            {
                if (entry == _entryVersion) Leave();
            }
        }

        public void Tick(float moveX, float moveZ, float rawX, float rawZ)
        {
            if (_handler == null) return;

            _handler.Tick();
            var now = _clock.Elapsed.TotalSeconds;
            if (_pendingFailure != null || (Connecting && now >= _joinDeadline))
            {
                Fail(_pendingFailure ?? "进入世界超时，请重试。");
                return;
            }

            if (!IsInWorld || now < _nextSend)
                return;

            _nextSend = Math.Max(_nextSend + _sendInterval, now + _sendInterval * 0.5);
            if (!UsesAuthority)
                _handler.SendMove(++_lastInput, moveX, moveZ);
            else if (_movePressed)
            {
                _handler.SendMoveDirection(_moveGeneration, ++_lastInput, moveX, moveZ, rawX, rawZ);
                _prediction?.Record(new WorldMoveIntent(WorldMoveIntentKind.Direction, _moveGeneration, _lastInput,
                    moveX, moveZ, new Vector2(rawX, rawZ)),
                    now, _handler.RoundTripMilliseconds);
            }
        }

        public void SendMoveEdge(bool pressed, float x, float z, float rawX = 0f, float rawZ = 0f)
        {
            if (!IsInWorld || !UsesAuthority || _movePressed == pressed) return;

            _movePressed = pressed;
            _lastInput = 0;
            _handler.SendMoveEdge(++_moveGeneration, pressed, x, z, rawX, rawZ);
            _prediction?.Record(new WorldMoveIntent(pressed ? WorldMoveIntentKind.Start : WorldMoveIntentKind.Release,
                _moveGeneration, 0, x, z, new Vector2(rawX, rawZ)), _clock.Elapsed.TotalSeconds, _handler.RoundTripMilliseconds);
        }

        public void SendMoveSemantic(WorldMoveIntentKind kind, float x, float z, float rawX, float rawZ)
        {
            if (!IsInWorld || _selectRoleMotion == null || !_movePressed) return;
            uint phase = kind switch
            {
                WorldMoveIntentKind.Performed => 1u,
                WorldMoveIntentKind.Held => 2u,
                _ => 0u
            };
            // 阶段沿用可靠通道的活动代次，等权威确认后再使用其动作结果。
            if (phase != 0) _handler.SendMoveEdge(_moveGeneration, true, x, z, rawX, rawZ, phase);
        }

        public void SendAction(int actionId)
        {
            if (IsInWorld && !UsesAuthority) _handler.SendAction(actionId);
        }

        public void SendStrike((int ActionId, ulong Instance)? presentedAction)
        {
            if (!IsInWorld || !_compatibility.UsesCombat) return;

            // 首帧尚未播放时使用本机快照。输入不从远端插值队列重新推断来源。
            if (!presentedAction.HasValue && _actors.TryGetValue(LocalEntityId, out var actor) &&
                actor.Pose.Movement is { } checkpoint)
                presentedAction = (checkpoint.Action.ActionId, checkpoint.Action.Instance);

            ulong source = presentedAction is { } action && _motion?.IsStrike(action.ActionId) == true
                ? action.Instance : 0;

            uint sequence = ++_lastStrikeInput;
            if (source == 0) _prediction?.WaitForStrike(sequence);
            _handler.SendStrike(sequence, source);
        }

        public void SendEvade(bool pressed, bool startsAction)
        {
            if (!IsInWorld || !UsesAuthority ||
                (_selectRoleMotion != null && _motion?.SupportsEvade != true)) return;
            uint sequence = ++_lastEvadeInput;
            _prediction?.RecordEvade(sequence, pressed, startsAction, _clock.Elapsed.TotalSeconds,
                _handler.RoundTripMilliseconds);
            _handler.SendEvade(sequence, pressed, startsAction);
        }

        public void SetPartyCombatTarget(OnlineCombatTarget target)
        {
            if (_compatibility.UsesParty) CombatTarget = target;
        }

        private void ApplyCombatHit(OnlineCombatHit hit)
        {
            if (!IsInWorld) return;
            if (_selectRoleMotion != null &&
                (!_actors.TryGetValue(hit.Attacker, out var attacker) || !CanUseAction(attacker, hit.ActionId)))
                return;
            if (CombatTarget?.Apply(hit) == true) CombatHit?.Invoke(hit);
        }

        private void Join(long localEntity, ulong tick, OnlineWorldActor[] actors, OnlineCombatTarget combatTarget)
        {
            if (!Connecting) return;
            foreach (var actor in actors)
            {
                if (!CanJoinActor(actor)) return;
                _actors.TryAdd(actor.Pose.EntityId, actor);
            }
            if (!_actors.TryGetValue(localEntity, out var local) || local.PlayerId != _control.Roster?.PlayerId)
            {
                _pendingFailure = "入场回包缺少本地角色。";
                return;
            }

            if (_selectRoleMotion != null)
            {
                if (local.CharacterDefinitionId != _control.Roster?.ActiveCharacter?.DefinitionId)
                {
                    _pendingFailure = "入场角色与已选角色不一致。";
                    return;
                }
                SetLocalMotion(_selectRoleMotion(local.CharacterDefinitionId));
            }
            LocalEntityId = localEntity;
            LocalCharacterDefinitionId = local.CharacterDefinitionId;
            CombatTarget = combatTarget;
            _lastSnapshot = tick;
            _lastSnapshotAt = _clock.Elapsed.TotalSeconds;
            if (_selectRoleMotion != null && local.Pose.Movement is { } checkpoint)
                _prediction?.Accept(checkpoint, tick, local.Pose.LastStrikeSequence, local.Pose.LastEvadeSequence,
                    _lastSnapshotAt, ArenaHalfSize);
            Connecting = false;
        }

        private bool CanJoinActor(OnlineWorldActor actor)
        {
            if (_selectRoleMotion == null) return true;
            if (_selectRoleMotion(actor.CharacterDefinitionId) == null)
            {
                _pendingFailure = $"世界返回了未加入地图目录的角色 {actor.CharacterDefinitionId}。";
                return false;
            }

            if (!actor.TryGetPresentation(actor.PoseUs, out var frame))
            {
                _pendingFailure = $"世界未返回实体 {actor.Pose.EntityId} 的初始动作。";
                return false;
            }
            return CanUseAction(actor, frame.Action.ActionId);
        }

        private bool CanUseAction(OnlineWorldActor actor, int actionId)
        {
            if (_selectRoleMotion == null || _selectRoleMotion(actor.CharacterDefinitionId).Definitions.ContainsKey(actionId))
                return true;
            _pendingFailure = $"实体 {actor.Pose.EntityId} 的动作 {actionId} 未在角色 {actor.CharacterDefinitionId} 的目录中发布。";
            return false;
        }

        private void AddActor(OnlineWorldActor actor)
        {
            if (!IsInWorld || _actors.ContainsKey(actor.Pose.EntityId) || !CanJoinActor(actor)) return;
            _actors.Add(actor.Pose.EntityId, actor);
        }

        private void RemoveActor(long entityId)
        {
            if (_actors.Remove(entityId)) PartyLeft?.Invoke(entityId);
        }

        private void ApplyAction(long entityId, int actionId)
        {
            if (IsInWorld && entityId != LocalEntityId && _actors.TryGetValue(entityId, out var actor))
                actor.ApplyAction(actionId);
        }

        private void ApplyAuthoritativeAction(long entityId, OnlineWorldAction action)
        {
            if (IsInWorld && _actors.TryGetValue(entityId, out var actor) && CanUseAction(actor, action.ActionId))
                actor.ApplyAuthoritativeAction(action);
        }

        private void ApplySnapshot(ulong tick, OnlineWorldPose[] poses)
        {
            if (!IsInWorld || tick <= _lastSnapshot)
                return;
            _lastSnapshot = tick;
            _lastSnapshotAt = _clock.Elapsed.TotalSeconds;
            foreach (var pose in poses)
                if (_actors.TryGetValue(pose.EntityId, out var actor))
                {
                    if (pose.Movement is { } actionPose && !CanUseAction(actor, actionPose.Action.ActionId)) return;
                    actor.ApplyPose(pose, tick);
                    if (pose.EntityId == LocalEntityId && pose.Movement is { } checkpoint)
                        _prediction?.Accept(checkpoint, tick, pose.LastStrikeSequence, pose.LastEvadeSequence,
                            _lastSnapshotAt, ArenaHalfSize);
                }
        }

        private void Fail(string message)
        {
            Leave();
            Failure = message;
        }

        public void Leave()
        {
            ++_entryVersion;
            _handler?.Dispose();
            _handler = null;
            _actors.Clear();
            _prediction?.Clear();
            if (_selectRoleMotion != null) SetLocalMotion(null);
            Connecting = false;
            LocalEntityId = 0;
            LocalCharacterDefinitionId = 0;
            CombatTarget = null;
            _lastStrikeInput = 0;
            _lastEvadeInput = 0;
            ArenaHalfSize = 0;
            Failure = null;
            _pendingFailure = null;
            _nextSend = 0;
            _lastInput = 0;
            _moveGeneration = 0;
            _movePressed = false;
            _chain = null;
            _latestWindow = 0;
            _chainRemainingUs = 0;
            ChainChoicePending = false;
            _lastSnapshot = 0;
            _lastSnapshotAt = 0;
        }

        public void Dispose() => Leave();
    }
}
