using System;
using UnityEngine;
using AS = global::ActionSystem;
using WarningRequirement = global::Game.GamePlay.ActionSystemIntegration.Conditions.CombatWarningCondition;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>检查预警，并且只在胜出提交时写入原业务匹配上下文；不缓存候选到共享配置。</summary>
    [Serializable, AS.SubclassDisplayName("匹配并记录战斗预警"), AS.SelectionCategory("战斗预警")]
    public sealed class CombatWarningOperation : AS.IRouteCommitOperation
    {
        [Tooltip("仅配置一次预警类型和覆盖要求；无需再在额外条件重复添加同一预警判断。")]
        public WarningRequirement Requirement = new();

        public bool CanCommit(in AS.RouteEvaluationContext context, AS.ActionConfigAsset targetAction) =>
            TryMatch(context.Services, out _, out _);

        public void Commit(AS.RouteExecutionContext context)
        {
            if (!TryMatch(context.Services, out var data, out var marker))
                throw new InvalidOperationException("[ActionSystemIntegration] 提交时预警已失效或原动作运行数据尚未装配。");
            data.Set(nameof(ActionRuntimeData.MatchedWarningMarker), marker);
        }

        private bool TryMatch(IServiceProvider services, out ActionRuntimeData data, out AttackWarningMarker marker)
        {
            data = null;
            marker = null;
            var actionServices = services?.GetService(typeof(ActionServices)) as ActionServices;
            if (Requirement == null || actionServices?.Actor is not RoleEntity role) return false;
            // 借用已注册的状态，不在评估或提交时偷偷创建第二份运行数据。
            data = actionServices.RuntimeData[typeof(ActionRuntimeData)] as ActionRuntimeData;
            if (data == null) return false;
            marker = Requirement.FindMatch(role);
            return marker != null;
        }
    }
}
