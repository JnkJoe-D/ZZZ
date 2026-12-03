// 复制来源：Team/Pipeline/Pipes/ActionAndInvincibleTriggerPipe.cs；保留身位结果、预警与契约，只改动作请求出口。
using Game.Framework;
using System.Collections;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Party
{
    /// <summary>
    /// 切入专属动作派发与起手无敌保护过滤器
    /// </summary>
    public class ActionIncomingTriggerPipe : ISwitchPipe
    {
        public string PipeName => "ActionIncomingTriggerPipe";
        public int Priority => 600;

        public static bool TryGetEvent(SwitchType type, out RouteEventType signal)
        {
            switch (type)
            {
                case SwitchType.NormalSwitch: signal = RouteEventType.SwitchIn; return true;
                case SwitchType.ParryAid: signal = RouteEventType.ParryAidStart; return true;
                case SwitchType.FallbackEvasion: signal = RouteEventType.FallbackEvasionIn; return true;
                case SwitchType.EvasionAid: signal = RouteEventType.EvasionAidStart; return true;
                case SwitchType.ChainAttack: signal = RouteEventType.ChainAttack; return true;
                case SwitchType.QuickAid: signal = RouteEventType.QuickAid; return true;
                default: signal = default; return false;
            }
        }

        private static void Dispatch(SwitchPipelineContext context, RouteEventType signal, float? startTime = null,
            ParryClashContract contract = null, bool wasParrying = false)
        {
            var role = context.IncomingEntity;
            var member = context.IncomingMember;
            int activation = member.ActivationVersion;
            var request = context.Manager.ActionAccess.RequestEvent(role, signal, startTime);
            void Resolved(IPartyActionRequest result)
            {
                result.Resolved -= Resolved;
                if (result.Started)
                {
                    GLog.Info(LogTags.Team, $"切入动作实际启动：{role.name}，PlaybackId={result.PlaybackId}");
                    return;
                }
                // 只清理本次预建契约；身份已经交接时保持当前控制者，不退款或强播。
                if (contract != null) CombatWarningManager.UnregisterContract(contract);
                if (role != null && member.ActivationVersion == activation && signal == RouteEventType.ParryAidStart)
                {
                    var data = role.DataModule.Get<ParryRuntimeData>();
                    data.Set(nameof(data.IsParrying), wasParrying);
                }
                GLog.Warning(LogTags.Team, "切入请求未启动动作：" + result.Reason);
            }
            if (request.IsResolved) Resolved(request);
            else request.Resolved += Resolved;
            if (!request.Accepted || request.IsResolved && !request.Started)
                context.Abort("切入动作执行失败，控制者保持为已交接角色：" + request.Reason);
        }

        public void Process(SwitchPipelineContext ctx)
        {
            if (ctx.IsAborted || ctx.IncomingEntity == null) return;

            RoleEntity inEntity = ctx.IncomingEntity;
            ParryClashContract contract = null;
            bool wasParrying = inEntity.DataModule?.Get<ParryRuntimeData>()?.IsParrying == true;


            // 0. 处于 Pending 待切出状态切回且非招架支援：角色保持正在执行的动作，不重新播放切入动作
            if (ctx.IsIncomingPendingSwitchOut && ctx.Type != SwitchType.ParryAid)
            {
                GLog.Info(LogTags.Team, $"切入角色 {inEntity.name} 处于 Pending 状态切回，保持当前动作，跳过触发 SwitchIn");
                return;
            }

            // 1. 确保战斗上下文目标注入与预警标记同步
            if (ctx.TargetAttacker != null)
            {
                inEntity.TargetFinder?.SetCombatContextTarget(ctx.TargetAttacker);
            }

            if (ctx.WarningMarker != null && inEntity.DataModule != null)
            {
                var actionData = inEntity.DataModule.Get<ActionRuntimeData>();
                actionData?.Set(nameof(actionData.MatchedWarningMarker), ctx.WarningMarker);

                var parryData = inEntity.DataModule.Get<ParryRuntimeData>();
                var weight = ctx.WarningMarker.ParryWeight != 0 ? ctx.WarningMarker.ParryWeight : ATEditor.ParryWeight.Light;
                parryData?.Set(nameof(parryData.LastParryWeight), weight);
            }

            // 1. 触发切入动作触发源路由事件
            switch (ctx.Type)
            {
                case SwitchType.NormalSwitch:
                    Dispatch(ctx, RouteEventType.SwitchIn);
                    break;

                case SwitchType.ParryAid:
                    var parryData = inEntity.DataModule?.Get<ParryRuntimeData>();
                    if (parryData != null && ctx.WarningMarker != null)
                    {
                        var weight = ctx.WarningMarker.ParryWeight != 0 ? ctx.WarningMarker.ParryWeight : ATEditor.ParryWeight.Light;
                        parryData.Set(nameof(parryData.LastParryWeight), weight);

                        // 临界压哨接刀保护：若快进播放（说明攻击即将或已经到达），提前无缝激活 IsParrying，抹平时间轴与判定帧之间微秒级空窗期
                        if (ctx.CalculatedStartTime > 0f)
                        {
                            parryData.Set(nameof(parryData.IsParrying), true);
                        }
                    }

                    // 预先建立拼刀契约，确保受击管线在极早期或压哨命中时能立刻锁定招架目标
                    if (ctx.WarningMarker != null && ctx.TargetAttacker != null)
                    {
                        contract = new ParryClashContract
                        {
                            Attacker = ctx.TargetAttacker,
                            ParryRole = inEntity,
                            Marker = ctx.WarningMarker,
                            IsResolved = false
                        };
                        CombatWarningManager.RegisterContract(contract);
                    }

                    // 纯数据裁决：统一触发招架起手架势 (ParryAidStart)，并携带动态推导的动作快进偏移
                    float startOffset = ctx.CalculatedStartTime;
                    Dispatch(ctx, RouteEventType.ParryAidStart, startOffset > 0f ? startOffset : (float?)null, contract, wasParrying);
                    GLog.Info(LogTags.Team, $"[Parry] 派发招架起手路由事件: ParryAidStart, StartTime={startOffset:F3}s");
                    break;

                case SwitchType.FallbackEvasion:
                    Dispatch(ctx, RouteEventType.FallbackEvasionIn);
                    break;

                case SwitchType.EvasionAid:
                    Dispatch(ctx, RouteEventType.EvasionAidStart);
                    break;

                case SwitchType.ChainAttack:
                    Dispatch(ctx, RouteEventType.ChainAttack);
                    break;

                case SwitchType.QuickAid:
                    Dispatch(ctx, RouteEventType.QuickAid);
                    break;
            }
            GLog.Info(LogTags.Team, $"提交切入事件（启动结果独立观察）: {ctx.Type}");

        }
    }
}
