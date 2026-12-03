using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Game.GamePlay.ActionSystemIntegration.Generated;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>明确声明安装了新动作装配的角色；Prefab 提供静态入口，实体提供就绪任务。</summary>
    public interface IActionPartyMember
    {
        AS.ActionConfigAsset RootAction { get; }
        ActorActionBridge ActionBridge { get; }
        Task Initialization { get; }
    }

    /// <summary>每队伍的动作适配；预载仍交给既有 Host，不拥有另一套播放／输入／缓存。</summary>
    public sealed class PartyActionAccess : IPartyActionAccess
    {
        private readonly AS.ActionSystemHost _host;
        private readonly Dictionary<RoleEntity, ActorActionBridge> _members = new();
        private readonly HashSet<RoleEntity> _released = new();
        private bool _disposed;
        private static readonly Dictionary<RouteEventType, Func<InputAccess, AS.EventDefinition>> Events = new()
        {
            { RouteEventType.SwitchIn, access => access.SwitchIn },
            { RouteEventType.SwitchOut, access => access.SwitchOut },
            { RouteEventType.ParryAidStart, access => access.ParryAidStart },
            { RouteEventType.FallbackEvasionIn, access => access.FallbackEvasionIn },
            { RouteEventType.EvasionAidStart, access => access.EvasionAidStart },
            { RouteEventType.ChainAttack, access => access.ChainAttack },
            { RouteEventType.QuickAid, access => access.QuickAid }
        };

        public PartyActionAccess(AS.ActionSystemHost host) =>
            _host = host != null ? host : throw new ArgumentNullException(nameof(host));

        public Task PreloadAsync(IReadOnlyList<CharacterConfigAsset> configurations)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PartyActionAccess));
            var roots = new HashSet<AS.ActionConfigAsset>();
            foreach (var config in configurations)
            {
                var member = config?.Prefab != null ? config.Prefab.GetComponent<IActionPartyMember>() : null;
                if (member == null || member.RootAction == null)
                    throw new InvalidOperationException("队伍成员缺少动作装配或根动作：" + config?.name);
                foreach (var action in ActionCatalog.Collect(config, member.RootAction)) roots.Add(action);
            }
            var entries = new AS.ActionConfigAsset[roots.Count]; roots.CopyTo(entries);
            return _host.PreloadAsync(entries);
        }

        public async Task WaitUntilReadyAsync(RoleEntity role)
        {
            var member = role != null ? role.GetComponent<IActionPartyMember>() : null;
            if (_disposed || member?.Initialization == null)
                throw new InvalidOperationException("新队伍成员没有动作初始化任务。");
            await member.Initialization;
            if (_disposed || role == null || _released.Contains(role) || member.ActionBridge?.IsReady != true)
                throw new OperationCanceledException("队伍／角色已退出或动作桥未就绪。");
            _members[role] = member.ActionBridge;
            member.ActionBridge.Player.InputEnabled = false;
        }

        private ActorActionBridge Find(RoleEntity role) => !_disposed && role != null &&
            _members.TryGetValue(role, out var bridge) ? bridge : null;
        public bool IsReady(RoleEntity role) => Find(role)?.IsReady == true;
        public void SetInputEnabled(RoleEntity role, bool enabled)
        {
            var bridge = Find(role);
            if (bridge != null) bridge.Player.InputEnabled = enabled && bridge.IsReady && role.IsControlActive;
        }

        public bool ReturnToRoot(RoleEntity role)
        {
            var bridge = Find(role);
            if (bridge?.IsReady != true) return false;
            var current = bridge.Player.Controller.CurrentSession;
            if (current?.Action == bridge.Player.Controller.DefaultAction &&
                (current.State == AS.ActionSessionState.Playing || current.State == AS.ActionSessionState.Paused)) return true;
            var session = bridge.ReturnToRoot();
            return session != null && session.PlaybackId != 0 &&
                (session.State == AS.ActionSessionState.Playing || session.State == AS.ActionSessionState.Paused);
        }

        public void ReleaseMember(RoleEntity role)
        {
            if (role == null) return;
            _released.Add(role);
            if (!_members.TryGetValue(role, out var bridge))
            {
                // 也覆盖角色已生成、Player 仍在异步装配的窗口。
                bridge = role.GetComponent<IActionPartyMember>()?.ActionBridge;
                if (bridge == null) return;
            }
            _members.Remove(role);
            bridge.Player.InputEnabled = false;
            bridge.Player.Shutdown();
            bridge.Dispose();
        }

        private bool TryEvent(RoleEntity role, RouteEventType signal, out ActorActionBridge bridge,
            out AS.EventDefinition definition, out string reason)
        {
            bridge = Find(role); definition = null;
            if (bridge?.IsReady != true) { reason = "新动作角色尚未就绪／已死亡。"; return false; }
            var input = bridge.Player.InputRuntime;
            if (input == null || input.IsDisposed || !Events.TryGetValue(signal, out var resolve))
            { reason = "缺少事件连接或未登记此队伍事件。"; return false; }
            try { definition = resolve(new InputAccess(input)); }
            catch (InvalidOperationException error) { reason = error.Message; return false; }
            if (definition == null) { reason = "当前输入连接未提供所需事件。"; return false; }
            reason = null; return true;
        }

        public bool CanRequestEvent(RoleEntity role, RouteEventType signal, out string reason) =>
            TryEvent(role, signal, out var bridge, out var definition, out reason) &&
            bridge.Player.Controller.CanSignalEvent(definition, out reason);

        public IPartyActionRequest RequestEvent(RoleEntity role, RouteEventType signal, float? startTime = null)
        {
            if (!TryEvent(role, signal, out var bridge, out var definition, out string reason))
                return new Observation(new ActorActionRequest { Reason = reason });
            Observation observation = null;
            var request = bridge.SignalEvent(definition, startTime, _ => observation?.NotifyResolved());
            observation = new Observation(request);
            return observation;
        }

        public long GetPlaybackId(RoleEntity role) =>
            Timeline.PlaybackStateAccess.GetPlaybackIdentity(Find(role)?.Player);

        public bool IsPlaybackActive(RoleEntity role, long playbackId)
        {
            var session = Find(role)?.Player.Controller?.CurrentSession;
            return playbackId != 0 && session?.PlaybackId == playbackId &&
                (session.State == AS.ActionSessionState.Playing || session.State == AS.ActionSessionState.Paused);
        }

        public void Dispose()
        {
            if (_disposed) return;
            var roles = new List<RoleEntity>(_members.Keys);
            foreach (var role in roles) ReleaseMember(role);
            _disposed = true;
            _members.Clear();
        }

        private sealed class Observation : IPartyActionRequest
        {
            private readonly ActorActionRequest _request;
            public Observation(ActorActionRequest request) => _request = request;
            public bool Accepted => _request.Accepted;
            public bool IsResolved => !Accepted || _request.Execution.HasValue;
            public bool Started => _request.Execution?.Status == AS.ActionExecutionStatus.Started;
            public long PlaybackId => _request.Session?.PlaybackId ?? 0;
            public string Reason => _request.Reason;
            public event Action<IPartyActionRequest> Resolved;
            public void NotifyResolved() => Resolved?.Invoke(this);
        }
    }
}
