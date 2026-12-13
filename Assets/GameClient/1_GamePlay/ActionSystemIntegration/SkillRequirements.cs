using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>从 SkillCostOperation 提取的只读技能要求；供路由提交和支援预警共用，不扣费。</summary>
    internal static class SkillRequirements
    {
        public static bool Check(IAttributeResolver resolver, cfg.ZZZ.Skill skill)
        {
            if (resolver == null || skill == null || skill.Condition == null || skill.Cost == null) return false;
            foreach (var condition in skill.Condition)
            {
                var id = (AttributeId)condition.AttrId;
                if (!resolver.HasAttribute(id)) return false;
                float current = resolver.GetAttribute(id);
                bool pass = condition.Op switch
                {
                    cfg.ZZZ.CompareOp.GreaterEqual => current >= condition.Value,
                    cfg.ZZZ.CompareOp.Greater => current > condition.Value,
                    cfg.ZZZ.CompareOp.LessEqual => current <= condition.Value,
                    cfg.ZZZ.CompareOp.Less => current < condition.Value,
                    cfg.ZZZ.CompareOp.Equal => Mathf.Approximately(current, condition.Value),
                    _ => false
                };
                if (!pass) return false;
            }
            foreach (var cost in skill.Cost)
            {
                if (Mathf.Abs(cost.Amount) <= 0.0001f) continue;
                // 不按 Cost 另外推导释放条件；仅检查当前提交实现是否支持该费用和属性。
                if (!resolver.HasAttribute((AttributeId)cost.AttrId)) return false;
                if (cost.CostType != cfg.ZZZ.CostType.FixedValue &&
                    (cost.CostType != cfg.ZZZ.CostType.PercentCurrent || cost.Amount < 0f || cost.Amount > 100f))
                    return false;
            }
            return true;
        }
    }
}
