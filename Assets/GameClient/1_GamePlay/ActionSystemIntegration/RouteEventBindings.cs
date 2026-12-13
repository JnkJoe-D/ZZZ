using System;
using ATEditor;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration.Generated;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>
    /// 项目执行事件的组合点。旧枚举只用于连接已有资产与领域事件协议；
    /// 新能力可直接扩展 RouteExecutionTarget，不必给接收器添加判断分支。
    /// </summary>
    public static class RouteEventBindings
    {
        public static RouteEventReceiver ForPlayer(CharacterEntity actor, AS.ActionSystemPlayer player,
            Action<ActionRouteExecuteEvent> publish = null)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            var receiver = new RouteEventReceiver();
            BindTimeline(receiver, () => player != null ? player.GetComponent<ActionDirector>() : null);
            if (actor is RoleEntity role) BindRole(receiver, role, publish, () => player.InputRuntime);
            return receiver;
        }

        // 兼容已有 CharacterEntity 组合入口，只在装配时选择角色能力；分发时不再猜测宿主类型。
        internal static void Configure(RouteEventReceiver receiver, CharacterEntity actor,
            Func<ActionDirector> findDirector, Action<ActionRouteExecuteEvent> publish)
        {
            BindTimeline(receiver, findDirector);
            if (actor is RoleEntity role) BindRole(receiver, role, publish);
        }

        /// <summary>Director 仍由 Player 创建；每次使用时查询当前播放上下文。</summary>
        public static void BindTimeline(RouteEventReceiver receiver, Func<ActionDirector> findDirector)
        {
            if (receiver == null) throw new ArgumentNullException(nameof(receiver));
            if (findDirector == null) throw new ArgumentNullException(nameof(findDirector));
            receiver.Register(ExecuteEvent.TimelineRewind,
                () => findDirector()?.GetRunner()?.Context != null,
                () => findDirector().GetRunner().Context.SendTimelineMessage(ExecuteEvent.TimelineRewind.ToString()));
            receiver.Register(ExecuteEvent.TimelineSkip,
                () => findDirector()?.GetRunner()?.Context != null,
                () => findDirector().GetRunner().Context.Flags.Add(ExecuteEvent.TimelineSkip.ToString()));
        }

        /// <summary>绑定原角色领域事件。只发布已有协议，不接管切人／招架规则或订阅者生命周期。</summary>
        public static void BindRole(RouteEventReceiver receiver, RoleEntity role,
            Action<ActionRouteExecuteEvent> publish = null, Func<AS.ActionInputRuntime> findInput = null)
        {
            if (receiver == null) throw new ArgumentNullException(nameof(receiver));
            if (role == null) throw new ArgumentNullException(nameof(role));
            var send = publish ?? (message => EventCenter.Publish(message));

            // 每个注册项绑定同一份可用性和执行能力；未绑定的标识不会被当作可处理事件。
            void Bind(ExecuteEvent signal) => receiver.Register(signal, () => role != null,
                context => PublishRoleEvent(role, signal, send, context, findInput?.Invoke()));
            Bind(ExecuteEvent.SwitchCaptureSucceed);
            Bind(ExecuteEvent.ParryAidStart);
            Bind(ExecuteEvent.FallbackEvasionStart);
            Bind(ExecuteEvent.EvasionAidStart);
            Bind(ExecuteEvent.ChainAttackStart);
            Bind(ExecuteEvent.QuickAidStart);
        }

        private static void PublishRoleEvent(RoleEntity role, ExecuteEvent signal,
            Action<ActionRouteExecuteEvent> publish, AS.RouteExecutionContext context, AS.ActionInputRuntime input)
        {
            var data = role.DataModule?[typeof(ActionRuntimeData)] as ActionRuntimeData;
            var marker = data?.MatchedWarningMarker;
            publish(new ActionRouteExecuteEvent
            {
                SourceEntity = role,
                Event = signal,
                TargetSlotHint = ResolveTargetSlot(role, context, input),
                RequestId = context?.Request.RequestId ?? 0,
                WarningMarker = marker,
                TargetAttacker = marker?.Attacker
            });
        }

        private static int ResolveTargetSlot(RoleEntity role, AS.RouteExecutionContext context, AS.ActionInputRuntime input)
        {
            if (context == null || input == null || input.IsDisposed) return -1;
            var access = new InputAccess(input);
            return access.TryGetSwitchPre(out var previous) && context.Request.Input.Definition == previous
                ? ResolvePreviousSlot(role) : -1;
        }

        internal static int ResolvePreviousSlot(RoleEntity role)
        {
            var team = TeamManager.Instance;
            var member = team.FindPartyMember(role);
            if (member == null || team.PartySize < 2) return -1;
            for (int offset = 1; offset < team.PartySize; offset++)
            {
                int slot = (member.SlotIndex - offset + team.PartySize) % team.PartySize;
                var candidate = team.PartyMembers[slot]?.Entity;
                if (candidate != null && candidate.LifecycleComponent?.IsDead != true) return slot;
            }
            return -1;
        }
    }
}
