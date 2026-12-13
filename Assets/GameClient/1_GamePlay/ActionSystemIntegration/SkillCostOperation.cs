// 复制改编自 Action/Route/ISkillCostHandler.cs 的 DefaultSkillCostHandler。
using System;
using Game.Framework;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>按实际目标动作 ID 读取技能表；检查与扣费只需配置这一项操作。</summary>
    [Serializable, AS.SubclassDisplayName("配表技能条件与消耗"), AS.SelectionCategory("配表")]
    [MovedFrom(true, sourceNamespace: "Game.GamePlay.ActionSystemIntegration", sourceAssembly: "Assembly-CSharp", sourceClassName: "ZZZSkillCostOperation")]
    public sealed class SkillCostOperation : AS.IRouteCommitOperation
    {
        // 按下时的前后闪及方向变体共享次数。长按巡游和系统事件共用的动作不计次。
        internal static bool IsEvadePress(AS.RouteRequestKind kind, AS.InputSignal signal) =>
            kind == AS.RouteRequestKind.Input && signal.Phase == AS.InputPhase.Started &&
            signal.Definition?.SemanticName == nameof(Generated.InputAccess.Evade);

        public bool CanCommit(in AS.RouteEvaluationContext context, AS.ActionConfigAsset targetAction)
        {
            // 与旧 ActionRoute 一致：没有动作目标的纯事件路由不检查/扣除技能费用。
            if (targetAction == null) return true;
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (IsEvadePress(context.Kind, context.Input) && services?.Actor is RoleEntity role &&
                (services.RuntimeData[typeof(EvadeRuntimeData)] is not EvadeRuntimeData evade ||
                 !evade.CanEvade(role.Config))) return false;
            return TryGetSkill(services, targetAction, out var skill) && SkillRequirements.Check(services.Attributes, skill);
        }

        public void Commit(AS.RouteExecutionContext context)
        {
            if (context.TargetAction == null) return;
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (!TryGetSkill(services, context.TargetAction, out var skill))
                throw new InvalidOperationException($"[ActionSystemIntegration] 目标动作 {context.TargetAction.ID} 的技能配置或属性服务不可用。");

            foreach (var cost in skill.Cost)
            {
                if (Mathf.Abs(cost.Amount) <= 0.0001f) continue;
                var id = (AttributeId)cost.AttrId;
                // 固定费用沿用正扣负回。当前值百分比以 100 为全部，仅在提交时读取。
                float delta = -cost.Amount;
                if (cost.CostType == cfg.ZZZ.CostType.PercentCurrent)
                {
                    delta = -services.Attributes.GetAttribute(id) * (cost.Amount / 100f);
                    if (id == AttributeId.QingYi_Voltage)
                        services.RuntimeData.Get<ActionRuntimeData>().Set(nameof(ActionRuntimeData.VoltageSpent), -delta);
                }
                services.Attributes.ModifyAttribute(id, delta);
                GLog.Info(LogTags.Skill, $"[ActionSystem] 技能 '{skill.Name}'(ID:{skill.Id}) 属性 {cost.AttrId} 变动: {delta}");
            }
        }

        private static bool TryGetSkill(ActionServices services, AS.ActionConfigAsset action, out cfg.ZZZ.Skill skill)
        {
            skill = null;
            if (services?.Attributes == null || action.ID <= 0) return false;
            skill = services.FindSkill(action.ID);
            // 新接入中缺表/缺服务明确拒绝，不能当作免费技能；空 Condition/Cost 是合法无费用条目。
            return skill != null && skill.Condition != null && skill.Cost != null;
        }

    }
}
