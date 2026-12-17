// 复制来源：Team/Pipeline/Pipes/OutgoingHandlingPipe.cs；只适配新动作与输入出口。
using Game.Framework;
using ATEditor;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Party
{
    /// <summary>
    /// 切出角色输入剥离与自动退场生命周期托管过滤器
    /// （核心解决在动作时间轴反复手拼退场事件的痛点）
    /// </summary>
    public class ActionOutgoingHandlingPipe : ISwitchPipe
    {
        public string PipeName => "ActionOutgoingHandlingPipe";
        public int Priority => 300;

        // 只有攻击的切人捕获已开放、执行尚未开放，才需要让后台动作继续自动衔接。
        private static bool DelaysAttackExit(RoleEntity role)
        {
            var controller = (role as ActionRoleEntity)?.Player?.Controller;
            var timeline = controller?.CurrentSession?.Timeline;
            if (timeline == null) return false;
            bool attack = false, captured = false;
            float time = controller.CurrentTime;
            foreach (var group in timeline.Groups)
            foreach (var track in group.tracks)
            {
                if (!group.isEnabled || !track.isEnabled || track.isMuted) continue;
                foreach (var clip in track.clips)
                {
                    if (!clip.isEnabled) continue;
                    if (clip is HitClip) attack = true;
                    if (clip is not RouteWindowClip { routewindow: ExecuteRouteWindow window } ||
                        time < clip.StartTime || time > clip.EndTime) continue;
                    if (window.Tag == "SwitchExecute") return false;
                    if (window.Tag == "SwitchCapture") captured = true;
                }
            }
            return attack && captured;
        }

        public void Process(SwitchPipelineContext ctx)
        {
            if (ctx.IsAborted || ctx.OutgoingEntity == null) return;

            RoleEntity outEntity = ctx.OutgoingEntity;
            PartyMember outMember = ctx.OutgoingMember;


            // 1. 切断切出角色的玩家控制输入
            ctx.Manager.SetMemberInput(outEntity, false);

            // 2. 根据退场策略调度生命周期
            if (ctx.Type == SwitchType.ChainAttack)
                ctx.ExitPolicy = DelaysAttackExit(outEntity) ? OutgoingExitPolicy.HideOnExecute : OutgoingExitPolicy.Immediate;
            if (ctx.ExitPolicy == OutgoingExitPolicy.Immediate)
            {
                // 即时退场模式（招架支援/闪避支援）：立即关闭碰撞、隐藏模型、转入待机
                outEntity.Presentation?.SetColliderActive(false);
                outEntity.Presentation?.SetPresentationVisible(false);

                outEntity.DataModule?.Get<SwitchRuntimeData>()?.SetPending(false);

                if (ctx.Manager.ActionAccess != null)
                {
                    ctx.Manager.ActionAccess.ReturnToRoot(outEntity);
                }

                GLog.Info(LogTags.Team, $"Outgoing 即时隐藏退场: {outMember?.Config?.Name}");
            }
            else
            {
                // 动作托管模式 / 存量时间轴事件模式：加入切出队列托管
                ctx.Manager.SwitchExecutor?.EnqueueSwitchOut(outMember, ctx.ExitPolicy);
                if (ctx.ExitPolicy == OutgoingExitPolicy.HideOnExecute) return;

                // 尝试驱动切出动作路由（若配置了 SwitchOut 路由动作则切入，否则继续打完当前后摇）
                var request = ctx.Manager.ActionAccess.RequestEvent(outEntity, RouteEventType.SwitchOut);
                ctx.Manager.SwitchExecutor.ObserveSwitchOutRequest(outEntity, request);

                GLog.Info(LogTags.Team, $"Outgoing 动作托管退场入队: {outMember?.Config?.Name}");
            }
        }
    }
}
