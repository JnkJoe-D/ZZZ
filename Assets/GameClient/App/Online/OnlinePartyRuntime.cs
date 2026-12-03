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
using Game.Online.Protocol;
using Game.Presentation;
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
        private readonly OnlinePartyThreats _threats = new();
        private TeamConfigAsset _team;
        private readonly Dictionary<int, OnlinePartyMemberLink> _members = new();
        private readonly Dictionary<int, WorldPartyActionState> _latest = new();
        private readonly List<OnlinePartyMemberLink.Transition> _ordered = new();
        private Task _spawning;
        private GameObject _target;
        private GameObject _arenaWalls;
        private long _enemyEntity;
        private bool _targetLocked;
        private int _generation;
        private bool _services;
        private bool _closed;
        private bool _acceptsInput;
        private uint _inputSequence, _sequence, _sample, _lastTeamCost;
        private double _nextSample;

        public OnlinePartyRuntime(GameObject owner, OnlinePartySettings settings, OnlineWorldSession world)
        {
            _owner = owner;
            _world = world;
            _catalog = new OnlinePartyCatalog(settings);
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

            _replicas = new OnlinePartyReplicas(_catalog, _host);
            _world.PartyRoster += BeginParty;
            _world.PartyAction += OnAction;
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

        private void BeginParty(int[] allowed)
        {
            EndParty();
            _spawning = SpawnAsync(allowed, _generation);
        }

        private async Task SpawnAsync(int[] allowed, int generation)
        {
            var ids = new HashSet<int>(allowed);
            _team = Object.Instantiate(_catalog.Settings.Team);
            _team.hideFlags = HideFlags.DontSave;
            var members = _team.BuildRuntimeMembers().Where(m => ids.Contains(_catalog.Definition(m))).ToArray();
            int active = Array.FindIndex(members, m => _catalog.Definition(m) == _world.LocalCharacterDefinitionId);
            if (active < 0 || members.Length != ids.Count) throw new InvalidOperationException("地图准入角色与正式队伍配置不一致。");
            _team.Members = members;
            _team.InitialSlotIndex = active;
            var pose = _world.Actors[_world.LocalEntityId].Pose;
            await TeamManager.Instance.InitializePartyAsync(_team, new Vector3(pose.X, 0, pose.Z), Quaternion.Euler(0, pose.Yaw, 0));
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
                var link = new OnlinePartyMemberLink(id, (ActionRoleEntity)member.Entity, _catalog, _ordered);
                _members.Add(id, link);
                if (_latest.TryGetValue(id, out var state)) ApplyLocal(link, state, true);
            }
            _host.InputSource.SynchronizeState();
        }

        private Transform FindWorldTarget(CharacterEntity actor)
        {
            var view = EnemyView(_enemyEntity);
            var target = view != null ? view : _target;
            if (target == null || (view == null && _world.CombatTarget?.Hp <= 0)) return null;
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
            if (active is ActionRoleEntity role && role.Player != null && role.Player.InputEnabled != _acceptsInput)
                TeamManager.Instance.SetInputEnable(_acceptsInput);
            // 同一帧的碰撞查询和远端展示使用同一根位置。
            _replicas.Tick(_world.PartyTimeUs);
            _threats.Tick();
            TimeManager.Instance.Update();
            EventCenter.FlushPending();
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
            foreach (var edge in _ordered)
            {
                if (!edge.Committed || edge.Member.Instance == 0) continue;
                var member = edge.Member;
                if (!member.Visible && member.Role != TeamManager.Instance.LocalCharacter) continue;
                if (edge.Input != null)
                {
                    edge.Input.Sequence = ++_inputSequence;
                    edge.Input.Instance = member.Instance;
                    if (edge.Input.SampledPose != null) StampPose(member, edge.Input.SampledPose);
                    _world.Submit(edge.Input);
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
                _world.Submit(intent);
                if (edge.CommitsResources) _lastTeamCost = member.LastCostSequence = _sequence;
                if (edge.Target != null) member.Instance++;
            }
            _ordered.Clear();
            foreach (var member in _members.Values) member.Flushed();
        }


        private void OnAction(WorldPartyActionState state)
        {
            if (!_world.Actors.ContainsKey(state.EntityId)) return;
            if (state.EntityId != _world.LocalEntityId)
            {
                _replicas.Apply(state, _world.PartyTimeUs);
                if (_catalog.IsEnemy(state.Role) && _enemyEntity != state.EntityId)
                {
                    _enemyEntity = state.EntityId;
                    if (_world.CombatTarget?.EntityId != _enemyEntity && state.Resources.TryGetValue(10, out double hp))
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
            ApplyLocal(member, state, false);
            if (state.Threat != null)
                _threats.Apply(state.Threat, _world.PartyTimeUs, EnemyView(state.Threat.SourceEntityId));
            if (state.GrantedEventGuid.Length > 0 && member.Instance == state.Instance &&
                _catalog.TryEvent(state.GrantedEventGuid, out var signal))
                member.Role.Player.Controller.SignalEvent(signal);
            if (state.RequestedReactionGuid.Length > 0 && state.Instance == member.Instance &&
                member.Role.HitReactionComponent is ActionRoleHitReactionComponent receiver)
                receiver.RequestReaction(_catalog.Action(state.Role, state.RequestedReactionGuid));
        }

        private void ApplyLocal(OnlinePartyMemberLink member, WorldPartyActionState state, bool joining)
        {
            member.ApplyPlacement(state.Placement);
            member.Visible = state.Visible;
            ApplyResources(member, state);
            if (state.Rejected)
                GLog.Warning(LogTags.Network, $"动作请求被世界拒绝，序号 {state.Sequence}，角色 {state.Role}，确认实例 {state.Instance}，动作 {state.ActionGuid}。");
            var confirmed = _catalog.Action(state.Role, state.ActionGuid);
            if (joining || state.Rejected || state.Instance > member.Instance ||
                (state.Instance == member.Instance && confirmed != member.Role.Player.Controller.CurrentSession?.Action))
            {
                member.RestoreAction(state, confirmed, _world.PartyTimeUs);
                member.Role.Presentation?.SetPresentationVisible(state.Visible);
                if (state.Rejected && _members.TryGetValue(state.ActiveRole, out var active) &&
                    active.Role != TeamManager.Instance.LocalCharacter)
                {
                    var team = TeamManager.Instance;
                    var slot = team.FindPartyMember(active.Role);
                    if (slot != null)
                    {
                        team.SwitchExecutor.Reset();
                        foreach (var other in _members.Values)
                        {
                            if (other == active) continue;
                            team.SetMemberInput(other.Role, false);
                            other.Role.Presentation?.SetCameraActive(false);
                            if (_latest.TryGetValue(other.Definition, out var last))
                            {
                                other.Role.Presentation?.SetPresentationVisible(last.Visible);
                                other.Role.Presentation?.SetColliderActive(last.Visible);
                            }
                        }
                        team.ActivatePartyMember(slot, active.Role.transform.position, active.Role.transform.rotation);
                        team.SetMemberInput(active.Role, _acceptsInput);
                    }
                }
            }
        }

        private void ApplyResources(OnlinePartyMemberLink member, WorldPartyActionState state)
        {
            var attributes = member.Role.AttributeResolver;
            foreach (var pair in state.Resources)
            {
                var id = (AttributeId)pair.Key;
                bool shared = AttributeScopeRegistry.GetScope(id) == AttributeScope.Team;
                // 后发预测仍有扣费时，等待含它的确认。支援点的确认序号跨角色比较。
                if (state.Sequence < (shared ? _lastTeamCost : member.LastCostSequence) ||
                    _ordered.Any(t => t.Committed && t.CommitsResources && (shared || t.Member == member))) continue;
                if (!attributes.HasAttribute(id))
                    throw new InvalidOperationException($"联机角色 {member.Definition} 缺少权威属性 {id}。");
                float delta = (float)pair.Value - attributes.GetAttribute(id);
                if (delta != 0f) attributes.ModifyAttribute(id, delta);
            }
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

        private void EndParty()
        {
            ++_generation;
            _threats.Dispose();
            if (_target != null) Object.Destroy(_target);
            _target = null;
            _enemyEntity = 0;
            _targetLocked = false;
            _acceptsInput = false;
            foreach (var member in _members.Values) member.Dispose();
            _members.Clear();
            _latest.Clear();
            _ordered.Clear();
            _sequence = _sample = _inputSequence = _lastTeamCost = 0;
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
            _world.PartyPose -= OnPose;
            if (_replicas != null) _world.PartyLeft -= RemoveReplica;
            EndParty();
            if (_arenaWalls != null) Object.Destroy(_arenaWalls);
            if (!_services) return;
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
