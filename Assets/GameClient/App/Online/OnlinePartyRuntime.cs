using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ActionSystem;
using Game.Framework;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Party;
using Game.GamePlay.ActionSystemIntegration.Role;
using Game.GamePlay.Online;
using Game.Online.Motion;
using Game.Online.Protocol;
using Game.Presentation;
using Game.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.App
{
    /// <summary>本机复用正式角色、队伍及其业务服务。联机层仅观察输入、裁决和 Animator 产生的根位姿。</summary>
    internal sealed class OnlinePartyRuntime : IDisposable
    {
        private readonly GameObject _owner;
        private readonly OnlineWorldSession _world;
        private readonly OnlinePartyCatalog _catalog;
        private ActionSystemHost _host;
        private AudioManager _audio;
        private FSMManager _fsm;
        private OnlinePartyReplicas _replicas;
        private OnlineChainSelection _selection;
        private readonly DamageNumberGraphic _damage;
        private readonly Camera _sceneCamera;
        private TimeClock _chainClock;
        private TimeClock _slowedClock;
        private readonly OnlinePartyThreats _threats;
        private TeamConfigAsset _team;
        private readonly Dictionary<int, OnlinePartyMemberLink> _members = new();
        private readonly Dictionary<int, WorldPartyActionState> _latest = new();
        private readonly List<OnlinePartyMemberLink.Transition> _ordered = new();
        // 同一枚选人按键可能在旧角色按下、新角色松开。
        private readonly HashSet<ActionSystem.InputDefinition> _chainHeld = new();
        private Task _spawning;
        private GameObject _target;
        private GameObject _arenaWalls;
        private long _enemyEntity;
        private bool _targetLocked;
        private Transform _effectiveTarget;
        private float _enemyDaze;
        private long _stunEndUs;
        private int _generation;
        private bool _services;
        private bool _closed;
        private bool _acceptsInput;
        private readonly OnlinePartyResources _resources = new();
        private uint _inputSequence, _sequence, _sample;
        private double _nextSample;
        private bool _predictingSwitch;
        private uint _pendingSwitch;
        private PartySwitchOutcome _predictedOutcome;
        private int _predictedIncoming;
#if UNITY_EDITOR
        private FileLogHandler _parryTrace;
        private readonly Dictionary<string, string> _parrySymbols = new();
        private double _parryTraceUntil;
#endif

        public OnlinePartyRuntime(GameObject owner, OnlinePartySettings settings, OnlineWorldSession world,
            Camera sceneCamera = null, DamageNumberGraphic damage = null)
        {
            _owner = owner;
            _sceneCamera = sceneCamera;
            _damage = damage;
            _world = world;
            _catalog = new OnlinePartyCatalog(settings);
            _threats = new OnlinePartyThreats(EnemyView);
#if UNITY_EDITOR
            var traceDirectory = System.IO.Path.Combine(Application.dataPath, "..", ".tmp", "online-combat-regression", "parry-trace");
            if (System.IO.File.Exists(System.IO.Path.Combine(traceDirectory, "enabled")))
            {
                _parryTrace = new FileLogHandler(traceDirectory, maxArchiveFiles: 60, enableInEditor: true);
                foreach (var item in settings.Semantics)
                    if (item.Asset.name is "SwitchNext" or "SwitchPre" or "ParryAidStart" or "ParryAid")
                        _parrySymbols[item.AssetGuid] = item.Asset.name;
                TraceParry("session-start");
            }
#endif
        }

        public async Task PrepareAsync()
        {
            if (ActionSystemHost.Current != null) throw new InvalidOperationException("正式队伍已被另一个动作总控占用。");
            _services = true;
            _ = TimeManager.Instance;
            GlobalPoolManager.Initialize();
            _fsm = FSMManager.Instance;
            _fsm.Initialize();
            await ConfigManager.Instance.InitializeAsync();
            if (_closed) return;
            _host = _owner.AddComponent<ActionSystemHost>();
            await _host.InitializeAsync(_catalog.Settings.ActionSystem, new ATAssetLoader());
            if (_closed) return;
            var actionEntries = _catalog.Settings.Characters.SelectMany(r => r.Actions);
            if (_catalog.Settings.Enemy?.Config != null)
                actionEntries = actionEntries.Concat(_catalog.Settings.Enemy.Actions);
            await _host.PreloadAsync(actionEntries.Select(a => a.Asset).Distinct().ToArray());
            if (_closed) return;
            _audio = AudioManager.Instance;
            _audio.Initialize();
            InputManager.Instance.Initialize();
            GameCameraManager.Instance.Initialize();
            TeamCameraPresenter.Instance.Initialize();
            Game.Presentation.VFX.CrossFlash.CrossFlashManager.Instance.Initialize();
            _arenaWalls = CreateArenaWalls(_owner.transform, _catalog.Settings.Arena);
            var team = TeamManager.Instance;
            team.Initialize();
            team.ConfigureActionAccess(new PartyActionAccess(_host), ActionPartyPipeline.Create());
            team.SwitchExecutor.WaitForSwitchAuthority = true;

            _replicas = new OnlinePartyReplicas(_catalog, _host,
                (entity, instance, parameters) => _threats.FilterFlash(entity, instance, _world.PartyTimeUs, parameters));
            _world.PartyRoster += BeginParty;
            PerfectEvadeFeedback.Prepare();
            _world.PartyAction += OnAction;
            _world.ChainChanged += OnChainChanged;
            _world.PartyPose += OnPose;
            _world.PartyLeft += RemoveReplica;
        }

        private static GameObject CreateArenaWalls(Transform parent, Rect arena)
        {
            int layer = LayerMask.NameToLayer("Wall");
            if (layer < 0) throw new InvalidOperationException("联机场地缺少 Wall 碰撞层。");
            var root = new GameObject("Online arena collision");
            root.transform.SetParent(parent, true);
            void Wall(string name, float x, float z, float width, float depth)
            {
                var wall = new GameObject(name) { layer = layer };
                wall.transform.SetParent(root.transform, true);
                wall.transform.position = new Vector3(x, 0, z);
                wall.AddComponent<BoxCollider>().size = new Vector3(width, 100f, depth);
            }
            Wall("West", arena.xMin - .5f, arena.center.y, 1f, arena.height + 2f);
            Wall("East", arena.xMax + .5f, arena.center.y, 1f, arena.height + 2f);
            Wall("South", arena.center.x, arena.yMin - .5f, arena.width, 1f);
            Wall("North", arena.center.x, arena.yMax + .5f, arena.width, 1f);
            Physics.SyncTransforms();
            return root;
        }

        private void BeginParty(int[] allowed, OnlineRoster roster)
        {
            EndParty();
            _world.CombatHit += OnCombatHit;
            _spawning = SpawnAsync(allowed, roster, _generation);
        }

        private async Task SpawnAsync(int[] allowed, OnlineRoster roster, int generation)
        {
            var ids = new HashSet<int>(allowed);
            var levels = roster.Characters.Where(character => ids.Contains(character.DefinitionId))
                .ToDictionary(character => character.DefinitionId, character => character.Level);
            if (levels.Count != ids.Count || levels.Values.Any(level => level < 1))
                throw new InvalidOperationException("队伍准入角色与入场档案的等级不一致。");

            _team = Object.Instantiate(_catalog.Settings.Team);
            _team.hideFlags = HideFlags.DontSave;
            var members = _team.BuildRuntimeMembers().Where(m => ids.Contains(_catalog.Definition(m))).ToArray();
            int active = Array.FindIndex(members, m => _catalog.Definition(m) == _world.LocalCharacterDefinitionId);
            if (active < 0 || members.Length != ids.Count) throw new InvalidOperationException("地图准入角色与正式队伍配置不一致。");
            _team.Members = members;
            _team.InitialSlotIndex = active;
            var pose = _world.Actors[_world.LocalEntityId].Pose;
            await TeamManager.Instance.InitializePartyAsync(_team, new Vector3(pose.X, 0, pose.Z),
                Quaternion.Euler(0, pose.Yaw, 0), config => levels[_catalog.Definition(config)]);
            if (_closed || generation != _generation) return;
            if (_catalog.Settings.Enemy?.Config == null && _world.CombatTarget is { } target)
            {
                _target = new GameObject("World practice target");
                _target.transform.position = new Vector3(target.X, target.Y, target.Z);
                var view = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                view.transform.SetParent(_target.transform, false);
                view.transform.localScale = new Vector3(2f * target.Radius, target.HalfHeight, 2f * target.Radius);
                // 命中由权威地图裁定。客户端无需注册本地伤害碰撞体。
                view.GetComponent<Collider>().enabled = false;
                var body = _target.AddComponent<CharacterController>();
                body.enabled = false;
                body.skinWidth = .001f;
                body.radius = target.Radius - body.skinWidth;
                body.height = 2f * target.HalfHeight;
            }
            ((RoleTargetFinder)TeamManager.Instance.TeamContext.TargetFinder).BindWorldTarget(FindWorldTarget);
            foreach (var member in TeamManager.Instance.PartyMembers)
            {
                int id = _catalog.Definition(member.Config);
                var link = new OnlinePartyMemberLink(id, (ActionRoleEntity)member.Entity, _catalog, _ordered,
                    () => _threats.Capture(member.Entity, _world.PartyTimeUs),
                    () => _predictingSwitch || _pendingSwitch != 0, () => _world.PartyTimeUs / 1000, _chainHeld);
                link.SetChoosingChain(_world.HasChainWindow);
                _members.Add(id, link);
#if UNITY_EDITOR
                if (_parryTrace != null) link.MotionTrace = new OnlinePartyMotionTrace(link, TraceMotion);
#endif
                if (_latest.TryGetValue(id, out var state)) ApplyLocal(link, state, true);
            }
            _host.InputSource.SynchronizeState();
            UIManager.Instance.Open<StatusPanelModule>();
            UIManager.Instance.Open<SkillBtnModule>();
            if (_catalog.Settings.ChainSelection)
                _selection = new OnlineChainSelection(_world, _catalog.Settings, _sceneCamera);
            SetChainClock(_world.HasChainWindow);
        }

        private Transform FindWorldTarget(CharacterEntity actor)
        {
            var view = EnemyView(_enemyEntity);
            var target = view != null ? view : _target;
            if (target == null || !target.activeInHierarchy || _world.CombatTarget?.Hp <= 0)
            {
                _targetLocked = false;
                return null;
            }
            var delta = target.transform.position - actor.transform.position;
            var cfg = _team.TargetLockerConfig;
            float range = _targetLocked ? Mathf.Max(cfg.LoseRadius, cfg.LockRadius) : cfg.LockRadius;
            _targetLocked = delta.x * delta.x + delta.z * delta.z <= range * range;
            return _targetLocked ? target.transform : null;
        }

        public void Tick(bool inputEnabled)
        {
            if (_closed || _replicas == null) return;
            if (!_world.IsInWorld)
            {
                if (_team != null) EndParty();
                return;
            }
            if (_spawning != null && _spawning.IsCompleted)
            {
                var task = _spawning;
                _spawning = null;
                if (task.IsFaulted || task.IsCanceled)
                {
                    string reason = task.Exception?.GetBaseException().Message ?? "队伍装配已取消";
                    _world.ReportPartyFailure(reason);
                    GLog.Error(LogTags.Network, reason);
                    return;
                }
            }
            _acceptsInput = inputEnabled && _members.Count != 0;
            var active = TeamManager.Instance.LocalCharacter;
            _selection?.Tick(_acceptsInput);
            bool showQuickAid = _acceptsInput && !_world.HasChainWindow && _pendingSwitch == 0 && active != null &&
                HasQuickAid(_catalog.Definition(active.Config));
            UIManager.Instance.Get<SkillBtnModule>()?.SetQuickAidAvailable(showQuickAid);
            if (active is ActionRoleEntity role && role.Player != null && role.Player.InputEnabled != _acceptsInput)
                TeamManager.Instance.SetInputEnable(_acceptsInput);
            // 同一帧的碰撞查询和远端展示使用同一根位置。
            _replicas.Tick(_world.PartyTimeUs);
            _threats.Tick(_world.PartyTimeUs, TeamManager.Instance.TargetFinder);
            TimeManager.Instance.Update();
            EventCenter.FlushPending();
            // 每帧推进锁定迟滞，转向、镜头和 HUD 共享同一个生效目标。
            _effectiveTarget = TeamManager.Instance.TargetFinder?.GetEffectiveTarget();
            GameCameraManager.Instance.Update(Time.unscaledDeltaTime * TimeManager.Instance.FinalUIScale);
            FlushTransitions();
            if (Time.unscaledTimeAsDouble < _nextSample) return;
            _nextSample = Time.unscaledTimeAsDouble + 1d / 20d;
            foreach (var member in _members.Values)
            {
                if (member.Instance == 0 || (!member.Visible && member.Role != TeamManager.Instance.LocalCharacter)) continue;
                var pose = member.CapturePose();
                StampPose(member, pose);
                _world.Submit(pose);
            }
        }

        private void StampPose(OnlinePartyMemberLink member, WorldPartyPoseSample pose)
        {
            pose.Sequence = ++_sample;
            pose.Instance = member.Instance;
        }

        private void FlushTransitions()
        {
            if (_pendingSwitch != 0) return;
            OnlinePartyMemberLink.Transition switchEdge = null;
            foreach (var edge in _ordered)
            {
                var member = edge.Member;
                bool canSend = edge.Committed && member.Instance != 0 &&
                    (member.Visible || member.Role == TeamManager.Instance.LocalCharacter);
#if UNITY_EDITOR
                string semantic = null;
                if (_parryTrace != null)
                {
                    if (edge.Input != null && edge.Input.Phase == (uint)InputPhase.Started)
                        _parrySymbols.TryGetValue(edge.Input.DefinitionGuid, out semantic);
                    else if (edge.Trigger != null)
                    {
                        int separator = edge.Trigger.IndexOf(':');
                        if (separator >= 0) _parrySymbols.TryGetValue(edge.Trigger.Substring(separator + 1), out semantic);
                    }
                    if (semantic != null)
                    {
                        _parryTraceUntil = Time.realtimeSinceStartupAsDouble + 8;
                        if (!canSend)
                            TraceParry($"not-sent semantic={semantic} role={member.Definition} instance={member.Instance} committed={edge.Committed} visible={member.Visible} active={member.Role == TeamManager.Instance.LocalCharacter}");
                    }
                }
#endif
                if (!canSend) continue;
                if (edge.Input != null)
                {
                    edge.Input.Sequence = ++_inputSequence;
                    edge.Input.Instance = member.Instance;
                    if (edge.Input.SampledPose != null) StampPose(member, edge.Input.SampledPose);
#if UNITY_EDITOR
                    if (semantic != null)
                        TraceParry($"pressed semantic={semantic} input={edge.Input.Sequence} role={member.Definition} instance={member.Instance} sampledUs={edge.Input.SampledTimeUs} phaseUs={edge.Input.SampledPhaseUs}");
#endif
                    _world.Submit(edge.Input);
                    if (edge.SwitchInput != null && member.Role == TeamManager.Instance.LocalCharacter)
                        switchEdge = edge;
                    continue;
                }
                if (edge.SourcePose != null) StampPose(member, edge.SourcePose);
                var intent = new WorldPartyActionIntent
                {
                    Role = member.Definition, Sequence = ++_sequence, SourceInstance = member.Instance,
                    SourcePhaseUs = edge.SourceUs, TargetGuid = edge.Target == null ? "" : _catalog.Id(edge.Target.Action),
                    RouteKey = edge.RouteKey, Phase = edge.Phase, Trigger = edge.Trigger,
                    InputSequence = edge.OriginatingInput?.Sequence ?? 0, SourcePose = edge.SourcePose,
                    DecisionTimeUs = edge.DecisionTimeUs
                };
                if (edge.Timing.HasValue) { intent.WindowTiming = edge.Timing.Value; intent.WindowTag = edge.WindowTag ?? ""; }
#if UNITY_EDITOR
                if (semantic != null)
                    TraceParry($"intent semantic={semantic} seq={intent.Sequence} input={intent.InputSequence} role={intent.Role} instance={intent.SourceInstance} phaseUs={intent.SourcePhaseUs} decisionUs={intent.DecisionTimeUs} route={intent.RouteKey} target={intent.TargetGuid}");
#endif
                _world.Submit(intent);
                if (edge.EvadeStarted) member.EvadeSent(_sequence);
                _resources.Sent(member.Definition, edge.CostSkill, _sequence);
                if (edge.Target != null) member.AdvancePrediction(edge.Target);
            }
            _ordered.Clear();
            foreach (var member in _members.Values) member.Flushed();
            if (switchEdge != null) BeginSwitch(switchEdge);
        }

        private void BeginSwitch(OnlinePartyMemberLink.Transition edge)
        {
            var team = TeamManager.Instance;
            var role = edge.Member.Role;
            int slot = edge.SwitchInput == "SwitchPre" ? RouteEventBindings.ResolvePreviousSlot(role) : -1;
            var next = slot >= 0 ? team.PartyMembers[slot] : team.GetNextPartyMember(role);
            if (next?.Entity == null) return;

            var observation = edge.ObservedThreat;
            _pendingSwitch = ++_sequence;
            var intent = new WorldPartyActionIntent
            {
                Role = edge.Member.Definition, Sequence = _pendingSwitch, SourceInstance = edge.Input.Instance,
                SourcePhaseUs = edge.Input.SampledPhaseUs, Trigger = "party-switch", InputSequence = edge.Input.Sequence,
                DecisionTimeUs = edge.Input.SampledTimeUs, SwitchThreat = observation?.Key,
                SwitchPressTick = observation?.PressTick ?? 0
            };
            _world.Submit(intent);

            var marker = observation?.Marker;
            bool canParry = marker != null && marker.SignalType == ATEditor.WarningSignalType.Yellow_Parryable &&
                Game.GamePlay.ActionSystemIntegration.Timeline.TimelineAttackWarningHandler.CanPayParry(next.Entity, marker.ParryWeight);
            var type = marker == null ? SwitchType.NormalSwitch : canParry ? SwitchType.ParryAid : SwitchType.FallbackEvasion;
            _predictedOutcome = marker == null ? PartySwitchOutcome.Normal :
                canParry ? PartySwitchOutcome.Parry : PartySwitchOutcome.Evasion;
            _predictedIncoming = _catalog.Definition(next.Entity.Config);
            bool quickAid = edge.SwitchInput == "SwitchNext" && HasQuickAid(edge.Member.Definition);
            // 首次激活后台角色时，动画与表现资源的初始化可能跨过接刀结算点。
            // 仍在场的队员也等服务器区分合轴续播和重新切入，避免先改写原动作和位置。
            var incoming = _members[_predictedIncoming];
            bool firstDefense = marker != null && next.ActivationVersion == 0;
            if (quickAid || firstDefense || (marker == null && incoming.Visible))
            {
                _predictedOutcome = PartySwitchOutcome.None;
            }
            else
            {
                _predictingSwitch = true;
                try
                {
                    if (!team.SwitchExecutor.PredictSwitch(type, role, slot, marker))
                        _predictedOutcome = PartySwitchOutcome.None;
                }
                finally { _predictingSwitch = false; }
            }

#if UNITY_EDITOR
            TraceParry($"switch-intent seq={intent.Sequence} input={intent.InputSequence} role={intent.Role} predicted={_predictedOutcome} pressTick={intent.SwitchPressTick} enemy={intent.SwitchThreat?.SourceEntityId}/{intent.SwitchThreat?.SourceInstance}");
#endif
        }

        private bool HasQuickAid(int role) =>
            _latest.TryGetValue(role, out var state) && state.ActiveRole == role &&
            _members.TryGetValue(role, out var member) && state.Instance == member.Instance &&
            (long)state.QuickAidUntilTick * WorldActionMotor.StepUs > _world.PartyTimeUs;

        private void OnChainChanged(WorldChainState state)
        {
            foreach (var link in _members.Values) link.SetChoosingChain(_world.HasChainWindow);
            SetChainClock(_world.HasChainWindow);
            _selection?.Refresh();
        }

        // 独立父节点与角色自身顿帧叠乘，不覆盖角色时钟或全队时钟。
        private void SetChainClock(bool enabled)
        {
            var clock = enabled && _members.Count != 0 ? TeamManager.Instance.LocalCharacter?.Clock : null;
            if (clock == _slowedClock) return;
            if (_chainClock != null)
            {
                if (_slowedClock.Parent == _chainClock)
                {
                    if (_chainClock.Parent != null) _chainClock.Parent.AddChild(_slowedClock);
                    else _chainClock.RemoveChild(_slowedClock);
                }
                _chainClock.Detach();
                _chainClock = null;
            }
            _slowedClock = clock;
            if (clock == null) return;
            _chainClock = new TimeClock("ChainSelection", clock.Parent)
            {
                LocalScale = _catalog.Settings.ChainEnemyScalePermille / 1000f
            };
            _chainClock.AddChild(clock);
        }

        private readonly Dictionary<int, ulong> _evadeInstances = new();

        private void OnAction(WorldPartyActionState state)
        {
            bool own = state.EntityId == _world.LocalEntityId;
            if (state.PerfectEvade)
            {
                if (!own) _replicas?.QueueEvade(state);
                else if (_members.TryGetValue(state.Role, out var evader) && evader.Role &&
                         (!_evadeInstances.TryGetValue(state.Role, out ulong last) || last < state.Instance))
                {
                    _evadeInstances[state.Role] = state.Instance;
                    if (state.Instance == evader.ConfirmedInstance)
                        evader.Role.DataModule.Get<EvadeRuntimeData>().ConfirmPerfectEvade(
                            ((long)state.Tick * WorldActionMotor.StepUs / 1000) / 1000d);
                    PerfectEvadeFeedback.Confirm(new PerfectEvadeTriggeredEvent(evader.Role, null));
                }
                return;
            }
            // 队员延迟已经写入远端位姿。仅本机走角色时钟，通知不参与预测确认和资源回写。
            if (state.HitStop is { } stop)
            {
                if (own && stop.DurationUs > 0 && _members.TryGetValue(state.Role, out var target) &&
                    target.Role != null && target.Role.Clock != null)
                {
                    TimeManager.Instance.RegisterNetworkHitStop(target.Role.Clock, stop.DurationUs / 1_000_000f, stop.Scale);
#if UNITY_EDITOR
                    target.MotionTrace?.Record($"hit-stop role={state.Role} instance={state.Instance} durationUs={stop.DurationUs} scale={stop.Scale:F3} effective={target.Role.Clock.EffectiveScale:F3}");
#endif
                }
                return;
            }
            bool chain = own && state.SwitchIncoming?.SwitchOutcome == PartySwitchOutcome.ChainAttack;
            bool completesSwitch = own && _pendingSwitch != 0 && state.Sequence == _pendingSwitch &&
                (state.SwitchIncoming != null || state.Rejected);
            bool matched = completesSwitch && state.SwitchIncoming is { } accepted &&
                accepted.Role == _predictedIncoming && accepted.SwitchOutcome == _predictedOutcome;
            if (chain || completesSwitch)
            {
                _pendingSwitch = 0;
                TeamManager.Instance.SwitchExecutor.Reset();
            }
            ApplyActionState(state, matched, chain || completesSwitch);
            if (state.SwitchIncoming is { } incoming) ApplyActionState(incoming, matched, chain || completesSwitch);
            else if (completesSwitch && state.Rejected)
            {
                if (_members.TryGetValue(_predictedIncoming, out var predicted) && _latest.TryGetValue(_predictedIncoming, out var confirmed))
                    ApplyLocal(predicted, confirmed, false, applyResources: false);
                RestoreControlledMember(state.ActiveRole, confirmedPlacement: true);
            }
        }

        private void ApplyActionState(WorldPartyActionState state, bool keepPrediction, bool switchReconciled)
        {
            if (!_world.Actors.ContainsKey(state.EntityId)) return;
            if (state.EntityId != _world.LocalEntityId)
            {
                _replicas.Apply(state, _world.PartyTimeUs);
                if (_catalog.IsEnemy(state.Role))
                {
                    bool joining = _enemyEntity != state.EntityId;
                    if (joining && _damage) _damage.Clear();
                    _enemyEntity = state.EntityId;
                    UpdateEnemyDaze(state, joining);
                    if (_world.CombatTarget?.EntityId != _enemyEntity && state.Resources.TryGetValue((int)AttributeId.HP, out double hp))
                    {
                        var config = _catalog.Settings.Enemy;
                        var body = config.Config.Prefab.GetComponent<CharacterController>();
                        float radius = body != null ? body.radius : .5f;
                        float halfHeight = body != null ? body.height * .5f : .9f;
                        _world.SetPartyCombatTarget(new OnlineCombatTarget(_enemyEntity, state.Pose.X, halfHeight,
                            state.Pose.Z, radius, halfHeight, (float)hp, config.Health, 0));
                    }
                }
                return;
            }
            _latest[state.Role] = state;
            if (!_members.TryGetValue(state.Role, out var member)) return;
#if UNITY_EDITOR
            if (state.RequestedReactionGuid.Length != 0)
                member.MotionTrace?.Hit(state.Sequence, state.Instance, state.RequestedReactionGuid);
            if (state.Rejected)
                member.MotionTrace?.Record($"server-rejected seq={state.Sequence} serverInstance={state.Instance} serverAction={state.ActionGuid}");
#endif
            if (_pendingSwitch == 0 || state.Sequence >= _pendingSwitch)
                ApplyLocal(member, state, false, keepPrediction, switchReconciled: switchReconciled);
            else
                ApplyResources(member, state);
#if UNITY_EDITOR
            if (_parryTrace != null)
            {
                if (state.Threat is { } warning)
                    TraceParry($"warning enemy={warning.SourceEntityId}/{warning.SourceInstance} clip={warning.ClipId} closed={warning.Closed} signal={warning.Signal} impact={warning.ImpactTick} expires={warning.ExpiresTick}");
                else if (Time.realtimeSinceStartupAsDouble <= _parryTraceUntil)
                {
                    var action = member.Role.Player.Controller.CurrentSession?.Action;
                    var controlled = TeamManager.Instance.LocalCharacter;
                    TraceParry($"state seq={state.Sequence} role={state.Role} active={state.ActiveRole} localActive={controlled?.Config?.ID} switch={state.SwitchOutcome} rejected={state.Rejected} instance={state.Instance} action={state.ActionGuid} localAction={action?.name} entryUs={state.EntryUs} startTick={state.Tick} placement={state.Placement?.Generation} visible={state.Visible} exiting={state.ExitPlaying} hp={state.Resources[10]} assist={state.Resources[300]} reaction={state.RequestedReactionGuid}");
                }
            }
#endif
            if (state.Threat != null)
                _threats.Apply(state.Threat, _world.PartyTimeUs);
            if (state.GrantedEventGuid.Length > 0 && member.Instance == state.Instance &&
                _catalog.TryEvent(state.GrantedEventGuid, out var signal))
                member.Role.Player.Controller.SignalEvent(signal);
            if (state.RequestedReactionGuid.Length > 0 && state.Instance == member.Instance &&
                member.Role.HitReactionComponent is ActionRoleHitReactionComponent receiver)
            {
                if (state.Pose != null)
                {
                    var forward = Quaternion.Euler(0f, state.Pose.YawDegrees, 0f) * Vector3.forward;
                    member.Role.MovementComponent?.FaceToImmediately(forward);
                }
                var request = receiver.RequestReaction(_catalog.Action(state.Role, state.RequestedReactionGuid));
#if UNITY_EDITOR
                member.MotionTrace?.Record($"hit-request seq={state.Sequence} id={request?.RequestId} target={request?.Target.name} accepted={request?.Accepted} result={request?.Execution?.Status} reason={request?.Reason}");
#endif
            }
        }

        private void ApplyLocal(OnlinePartyMemberLink member, WorldPartyActionState state, bool joining,
            bool keepPrediction = false, bool applyResources = true, bool switchReconciled = false)
        {
            // Instance 在发送预测请求时就会递增，演出必须按服务器已确认的实例独立去重。
            bool firstConfirmation = !state.Rejected && state.Instance > member.ConfirmedInstance;
            if (firstConfirmation) member.ConfirmedInstance = state.Instance;
            bool newPlacement = state.Placement != null && state.Placement.Generation > member.PlacementGeneration;
            member.ApplyPlacement(state.Placement, keepPrediction);
            bool switchConfirmed = state.SwitchOutcome != PartySwitchOutcome.None && state.Role == state.ActiveRole;
            if (switchConfirmed && state.SwitchOutcome is PartySwitchOutcome.ChainAttack or PartySwitchOutcome.QuickAid)
            {
                // 先交接索敌主体，首帧 Target 转向才能从切入点计算，且不继承上次招架目标。
                RestoreControlledMember(state.ActiveRole, confirmedPlacement: true);
                member.Role.TargetFinder?.ClearCombatContextTarget();
            }
            else if (switchConfirmed && _threats.Attacker(state.SwitchThreat) is { } attacker)
                member.Role.TargetFinder?.SetCombatContextTarget(attacker);
            if (member.Visible != state.Visible || state.Rejected || switchConfirmed || switchReconciled)
                member.Role.Presentation?.SetPresentationVisible(state.Visible);
            if (member.Visible != state.Visible || member.ExitPlaying != state.ExitPlaying || joining ||
                state.Rejected || switchConfirmed || switchReconciled)
                member.Role.Presentation?.SetColliderActive(state.Visible && !state.ExitPlaying);
            // 联机切出由世界调度，不创建第二份本地退场任务。后台尚未进入退场的成员仍需评估合轴自动路由。
            var switchData = member.Role.DataModule?[typeof(SwitchRuntimeData)] as SwitchRuntimeData;
            bool pending = state.Visible && state.Role != state.ActiveRole && !state.ExitPlaying;
            switchData?.SetPending(pending, state.SwitchOutcome == PartySwitchOutcome.ChainAttack);
            member.Visible = state.Visible;
            member.ExitPlaying = state.ExitPlaying;
            if (applyResources) ApplyResources(member, state, joining);
            if (state.Rejected)
                GLog.Warning(LogTags.Network, $"动作请求被世界拒绝，序号 {state.Sequence}，角色 {state.Role}，确认实例 {state.Instance}，动作 {state.ActionGuid}。{state.RejectionDetail}");
            var confirmed = _catalog.Action(state.Role, state.ActionGuid);
            var current = member.Role.Player.Controller.CurrentSession?.Action;
            var parryStart = member.Role.Config?.AssistConfig?.ParryStartAction;
            if (keepPrediction && current == confirmed)
                member.Instance = state.Instance;
            else if (joining || state.Instance > member.Instance || (switchConfirmed && newPlacement) ||
                ((state.Rejected || state.Instance == member.Instance) && (state.Instance != member.Instance || confirmed != current)))
            {
                // 连携结束时同步释放模型补偿，权威打断也要遵守来源动作的过渡配置。
                var transition = current != confirmed && (switchConfirmed || state.ExitPlaying || current == parryStart ||
                    _catalog.IsChainAttack(state.Role, current))
                    ? current?.GetTransition(confirmed) : null;
                member.RestoreAction(state, confirmed, _world.PartyTimeUs, transition);
            }
            if ((switchConfirmed || state.Rejected) && state.Role == state.ActiveRole)
                RestoreControlledMember(state.ActiveRole, confirmedPlacement: true);

            // 切入交接完成后再通知，以免副标被换位快照清掉。普通切人和招架起手不算支援攻击。
            if (!joining && firstConfirmation && switchConfirmed && member.Visible &&
                member.Role == TeamManager.Instance.LocalCharacter &&
                state.SwitchOutcome is PartySwitchOutcome.ChainAttack or PartySwitchOutcome.QuickAid)
            {
                EventCenter.Publish(new DecibelFeedbackEvent
                {
                    PlayerId = member.Role.GetInstanceID(),
                    Kind = state.SwitchOutcome == PartySwitchOutcome.ChainAttack ? DecibelFeedback.Chain : DecibelFeedback.Assist,
                    Count = 1
                });
            }

            // 只放行本机前台的新确认实例。时间轴负责片段起止与采样，重连基线和拒绝不触发。
            if (state.Instance != member.Instance) return;
            if (member.Role != TeamManager.Instance.LocalCharacter || !member.Visible || state.Role != state.ActiveRole ||
                (state.Resources.TryGetValue((int)AttributeId.HP, out var hp) && hp <= 0))
            {
                member.SetCinematicAllowed(false);
                return;
            }
            if (!joining && firstConfirmation && confirmed != null &&
                member.Role.Player.Controller.CurrentSession?.Action == confirmed)
                member.SetCinematicAllowed(true);
        }

        private void RestoreControlledMember(int activeRole, bool confirmedPlacement)
        {
            var team = TeamManager.Instance;
            if (!_members.TryGetValue(activeRole, out var active) || active.Role == team.LocalCharacter) return;
            var slot = team.FindPartyMember(active.Role);
            if (slot == null) return;
            team.SwitchExecutor.Reset();
            foreach (var other in _members.Values)
            {
                if (other == active) continue;
                team.SetMemberInput(other.Role, false);
                other.Role.Presentation?.SetCameraActive(false);
                if (_latest.TryGetValue(other.Definition, out var last))
                {
                    other.Role.Presentation?.SetPresentationVisible(last.Visible);
                    other.Role.Presentation?.SetColliderActive(last.Visible && !last.ExitPlaying);
                }
            }
            team.ActivatePartyMember(slot, active.Role.transform.position, active.Role.transform.rotation,
                resolvePlacement: !confirmedPlacement);
            team.SetMemberInput(active.Role, _acceptsInput);
        }

        private void ApplyResources(OnlinePartyMemberLink member, WorldPartyActionState state, bool joining = false)
        {
            member.ApplyEvade(state);
            _resources.Apply(member.Definition, member.Role.AttributeResolver, state, _ordered, joining);
        }

        private void UpdateEnemyDaze(WorldPartyActionState state, bool joining)
        {
            var enemy = _catalog.Settings.Enemy;
            state.Resources.TryGetValue((int)AttributeId.Daze, out double daze);
            _enemyDaze = Mathf.Clamp01((float)daze / enemy.MaxDaze);
            // 失衡期间也会播放普通受击动作，不能由当前动作推断失衡是否已结束。
            var clock = state.Pose?.EnemyClock;
            if (clock != null)
            {
                _stunEndUs = clock.StunEndUs > 0
                    ? (long)clock.ObservedTick * WorldActionMotor.StepUs + clock.StunEndUs - clock.ClockUs
                    : 0;
                return;
            }
            var stun = enemy.Config.stunConfig;
            var action = _catalog.Action(state.Role, state.ActionGuid);
            if (stun == null || (action != stun.StunStart && action != stun.StunLoop))
            {
                _stunEndUs = 0;
                return;
            }

            // 中途入场收到的是剩余比例。正常起手使用权威起始 Tick，切入循环时沿用截止时间。
            if (joining || _stunEndUs == 0)
            {
                long startUs = joining ? _world.PartyTimeUs : (long)state.Tick * WorldActionMotor.StepUs;
                _stunEndUs = startUs + (long)(_enemyDaze * stun.DefaultStunDuration * 1_000_000d);
            }
        }

        private bool DamageVisible => _world.IsInWorld && _catalog.Settings.ShowDamageNumbers &&
            !_world.HasChainWindow && !BattleCinematic.OwnsViewport;

        private void OnCombatHit(OnlineCombatHit hit)
        {
            // 会话已按目标和修订去重。每条正伤害独立投递，致死一击不能被零血过滤。
            bool local = hit.Attacker == _world.LocalEntityId;
            if (local && hit.AppliedAnomaly && _members.TryGetValue(hit.SourceRoleId, out var owner) &&
                owner.Role != null && owner.Role == TeamManager.Instance.LocalCharacter)
                EventCenter.Publish(new DecibelFeedbackEvent
                {
                    PlayerId = owner.Role.GetInstanceID(), Kind = DecibelFeedback.Anomaly, Count = 1
                });
            if (!_damage || !DamageVisible) return;
            if (!local && !_catalog.Settings.ShowRemoteDamageNumbers) return;
            var target = _world.CombatTarget;
            if (target == null || target.EntityId != hit.Target) return;

            // 记录命中当下的世界位置，不持有敌人对象，避免数字跟随击退或复用后的模型。
            Vector3 anchor;
            if (_catalog.Settings.Enemy?.Config == null)
                anchor = new Vector3(target.X, target.Y, target.Z);
            else
            {
                if (hit.Target != _enemyEntity) return;
                var view = EnemyView(hit.Target);
                if (!view) return;
                anchor = OnlineEnemyGauge.LockPoint(view.transform.position, target.HalfHeight);
            }
            var title = hit.AnomalyKind switch
            {
                AnomalyDamageKind.Shatter => DamageTitle.Shatter,
                AnomalyDamageKind.Disorder => DamageTitle.Disorder,
                _ when hit.AppliedAnomaly => hit.DamageElement == cfg.ZZZ.ElementType.Ice
                    ? DamageTitle.Freeze : DamageTitle.Shock,
                _ => DamageTitle.None
            };
            _damage.Show(anchor, hit.Damage, local, Time.unscaledTime, hit.DamageElement, hit.Critical, title);
        }

        public void RefreshEnemyHud(OnlineWorldHud hud, Camera camera)
        {
            _selection?.Draw(camera, _members, _replicas);
            // 敌人血条关闭后仍要让已提交的飘字完成退场。
            if (_damage)
            {
                if (DamageVisible) _damage.Present(camera, Time.unscaledTime, _catalog.Settings.ShowRemoteDamageNumbers);
                else _damage.Clear();
            }
            var target = _world.CombatTarget;
            var view = EnemyView(_enemyEntity);
            if (!_world.IsInWorld || view == null || !view.activeInHierarchy || target == null ||
                target.EntityId != _enemyEntity || target.Hp <= 0 || target.MaxHp <= 0)
            {
                hud.HideEnemy();
                return;
            }

            bool locked = _effectiveTarget != null &&
                          (_effectiveTarget == view.transform || _threats.IsSource(_enemyEntity, _effectiveTarget));
            float daze = _enemyDaze;
            bool stunned = _stunEndUs > 0;
            if (_replicas.TryReadDaze(_enemyEntity, _catalog.Settings.Enemy.Config.ID, out var ratio, out var sampledStun, out var clock))
            {
                daze = ratio;
                stunned = sampledStun;
            }
            else if (stunned)
            {
                float duration = _catalog.Settings.Enemy.Config.stunConfig.DefaultStunDuration;
                long remaining = _stunEndUs - (_world.PartyTimeUs - OnlinePartyThreats.RenderDelayUs);
                daze = duration > 0 ? Mathf.Clamp01(remaining / (duration * 1_000_000f)) : 0;
            }
            hud.ShowEnemy(camera, view.transform.position, target.HalfHeight,
                target.Hp / target.MaxHp, daze, stunned, locked, clock?.IceBuildup ?? 0, clock?.ElectricBuildup ?? 0,
                clock?.ActiveAnomaly ?? 0,
                (cfg.ZZZ.ElementType)(clock?.LastDamageElement ?? 0));
        }

        private void OnPose(ulong tick, WorldPose pose)
        {
            if (pose.EntityId != _world.LocalEntityId) _replicas.ApplyPose(tick, pose);
        }

        private GameObject EnemyView(long entity) => _catalog.Settings.Enemy?.Config == null || entity == 0
            ? null : _replicas.View(entity, _catalog.Settings.Enemy.Config.ID);

        private void RemoveReplica(long entity)
        {
            _threats.Remove(entity);
            _replicas.Remove(entity);
            if (entity != _enemyEntity) return;
            _enemyEntity = 0;
            _targetLocked = false;
            _world.SetPartyCombatTarget(null);
        }

#if UNITY_EDITOR
        internal void DrawChainDiagnostics()
        {
            if (_members.Count == 0 || !_sceneCamera) return;
            var role = TeamManager.Instance.LocalCharacter;
            if (!role) return;
            var root = role.transform;
            var animator = role.GetComponentInChildren<Animator>();
            Vector3 p = root.position + Vector3.up;
            Debug.DrawRay(p, root.forward * 2f, Color.blue);
            if (_effectiveTarget) Debug.DrawRay(p, Vector3.ProjectOnPlane(_effectiveTarget.position - root.position, Vector3.up).normalized * 1.9f, Color.green);
            if (animator)
            {
                var visual = animator.transform;
                while (visual.parent && visual.parent != root && visual != root) visual = visual.parent;
                Debug.DrawRay(p + Vector3.up * .1f, visual.forward * 1.8f, Color.yellow);
                if (animator.transform.Find("Bip001") is { } bone)
                    Debug.DrawRay(bone.position, bone.forward, Color.red);
            }
            var angles = _sceneCamera.transform.eulerAngles;
            UnityEditor.Handles.Label(p + Vector3.up, $"相机 {angles.y:F1}° / {angles.x:F1}°  FOV {_sceneCamera.fieldOfView:F1}°\n{_selection?.FocusDiagnostics}");
        }

        internal void SampleMotionTrace()
        {
            if (_parryTrace == null || !_world.IsInWorld || _members.Count == 0) return;
            var controlled = TeamManager.Instance.LocalCharacter;
            foreach (var member in _members.Values)
                member.MotionTrace?.Sample(member.Role == controlled);
        }

        private void TraceMotion(string message)
        {
            _parryTrace?.Handle(new LogEntry(LogLevel.Info, LogTags.Network,
                $"[MotionTrace] entity={_world.LocalEntityId} worldUs={_world.PartyTimeUs} frame={Time.frameCount} {message}",
                DateTime.Now, nameof(OnlinePartyMotionTrace), 0));
        }

        private void TraceParry(string message)
        {
            _parryTrace?.Handle(new LogEntry(LogLevel.Info, LogTags.Network,
                $"[ParryTrace] entity={_world.LocalEntityId} worldEstimateUs={_world.PartyTimeUs} frame={Time.frameCount} {message}",
                DateTime.Now, nameof(OnlinePartyRuntime), 0));
        }
#endif

        private void EndParty()
        {
            _evadeInstances.Clear();
            CombatFeedbackLens.Cancel();
            ++_generation;
            _world.CombatHit -= OnCombatHit;
            if (_damage) _damage.Clear();
            SetChainClock(false);
            _selection?.Dispose();
            _selection = null;
            UIManager.Instance.Close<SkillBtnModule>();
            UIManager.Instance.Close<StatusPanelModule>();
            _threats.Dispose();
            if (_target != null) Object.Destroy(_target);
            _target = null;
            _enemyEntity = 0;
            _targetLocked = false;
            _acceptsInput = false;
            if (_team != null) SpawnObjectManager.EndSession();
            foreach (var member in _members.Values)
            {
                if (member.Role != null) TimeManager.Instance.ClearNetworkHitStops(member.Role.Clock);
                member.Dispose();
            }
            _members.Clear();
            _chainHeld.Clear();
            _latest.Clear();
            _ordered.Clear();
            _sequence = _sample = _inputSequence = _pendingSwitch = 0;
            _resources.Clear();
            if (_team != null)
            {
                TeamManager.Instance.UnpossessCurrentCharacter();
                Object.Destroy(_team);
                _team = null;
            }
            _spawning = null;
            _replicas?.Dispose();
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _world.PartyRoster -= BeginParty;
            _world.PartyAction -= OnAction;
            _world.ChainChanged -= OnChainChanged;
            _world.PartyPose -= OnPose;
            if (_replicas != null) _world.PartyLeft -= RemoveReplica;
            EndParty();
#if UNITY_EDITOR
            TraceParry("session-end");
            _parryTrace?.Dispose();
#endif
            if (_arenaWalls != null) Object.Destroy(_arenaWalls);
            if (!_services) return;
            TeamManager.Instance.SwitchExecutor.WaitForSwitchAuthority = false;
            TeamManager.Instance.Shutdown();
            Game.Presentation.VFX.CrossFlash.CrossFlashManager.Instance.Shutdown();
            TeamCameraPresenter.Instance.Shutdown();
            InputManager.Instance.Shutdown();
            GameCameraManager.Instance.Shutdown();
            if (_audio != null) _audio.Shutdown();
            _host?.Shutdown();
            if (_fsm != null) _fsm.Shutdown();
            GlobalPoolManager.DisposeAll();
        }
    }
}
