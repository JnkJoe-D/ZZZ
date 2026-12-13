using Game.Framework;
using UnityEngine;
using cfg.ZZZ;

namespace Game.GamePlay 
{
    /// <summary>
    /// 数值计算与生命周期结算过滤器（计算伤害、属性变更、致死判定）
    /// </summary>
    public class DamageCalculationPipe : IHitPipe
    {
        public string PipeName => "DamageCalculationPipe";
        public int Priority => 300;

        public void Process(HitPipelineContext ctx)
        {
            if (ctx.IsAborted || ctx.HitEffectConfig == null || ctx.HitEffectConfig.Effects == null)
                return;

            float excess = VoltageExcess(ctx);
            foreach (var effect in ctx.HitEffectConfig.Effects)
            {
                if (effect == null) continue;

                // 1. 触发概率过滤
                if (effect.Chance < 1f && Random.value > effect.Chance) continue;

                // 2. 首段按片段过滤，施放收益在有效命中后按攻击者的播放实例结算。
                if (effect.TriggerPolicy == EffectTriggerPolicy.FirstHitOnly && ctx.CurrentHitIndex > 0) continue;

                if (effect.TriggerPolicy == EffectTriggerPolicy.OncePerAction)
                {
                    if (effect.EffectType == HitEffectType.ModifyAttribute && effect.EffectTarget == EffectTarget.Attacker)
                        ctx.Attacker?.StatusModule?.Attributes.GrantOncePerAction(
                            (AttributeId)effect.AttrId, effect.Value, ctx.PlaybackId);
                    continue;
                }

                if (effect.TriggerPolicy == EffectTriggerPolicy.OncePerStrike)
                {
                    if (effect.EffectType == HitEffectType.ModifyAttribute && effect.EffectTarget == EffectTarget.Attacker)
                        ctx.Attacker?.StatusModule?.Attributes.GrantOncePerStrike(
                            (AttributeId)effect.AttrId, effect.Value, ctx.PlaybackId,
                            ctx.RawHitData.sourceClipId, ctx.RawHitData.detectionRound, ctx.CurrentHitIndex);
                    continue;
                }

                // 3. 作用目标分发
                CharacterEntity targetEntity = effect.EffectTarget == EffectTarget.Attacker
                    ? ctx.Attacker
                    : ctx.Victim;

                if (targetEntity == null || targetEntity.StatusModule == null) continue;

                switch (effect.EffectType)
                {
                    case HitEffectType.Damage:
                        ApplyDamage(ctx, targetEntity, effect.Value, 1f + excess * 0.01f);
                        break;

                    case HitEffectType.ModifyAttribute:
                        float amount = effect.Value;
                        if (effect.EffectTarget == EffectTarget.Victim && (AttributeId)effect.AttrId == AttributeId.Daze)
                            amount *= 1f + excess * 0.005f;
                        ApplyModifyAttribute(targetEntity, (AttributeId)effect.AttrId, amount);
                        break;

                    case HitEffectType.ApplyBuff:
                        if (effect.BuffId > 0)
                        {
                            GLog.Info(LogTags.Combat, $"命中触发施加 Buff ID: {effect.BuffId} -> {targetEntity.name}");
                            targetEntity.StatusModule?.Buffs?.AddBuff(effect.BuffId, new BuffApplyContext { Instigator = ctx.Attacker });
                        }
                        break;
                }
            }
        }

        private static float VoltageExcess(HitPipelineContext ctx)
        {
            // 突刺和收招的受击动作不同，但共享起手时的电压快照。
            int effect = ctx.HitEffectConfig.Id;
            if ((effect != 1050080 && effect != 1050081) ||
                !(ctx.Attacker?.DataModule?[typeof(ActionRuntimeData)] is ActionRuntimeData data)) return 0f;
            return Mathf.Clamp(data.VoltageSpent - 75f, 0f, 25f);
        }

        private void ApplyDamage(HitPipelineContext ctx, CharacterEntity target, float dmgMultipier, float bonus)
        {
            var attributes = target.StatusModule?.Attributes;
            if (attributes == null) return;

            float atk = 0f;
            float def = 0f;

            if (ctx.Attacker?.StatusModule?.Attributes != null && ctx.Attacker.StatusModule.Attributes.Has(AttributeId.ATK))
            {
                atk = ctx.Attacker.StatusModule.Attributes.GetCurrent(AttributeId.ATK);
            }

            if (attributes.Has(AttributeId.DEF))
            {
                def = attributes.GetCurrent(AttributeId.DEF);
            }

            float damage = Mathf.Max(1f, dmgMultipier * atk - def) * bonus;
            ctx.FinalDamage += damage;

            if (attributes.Has(AttributeId.HP))
            {
                attributes.Modify(AttributeId.HP, -damage);
                ctx.ResultFlags |= HitResultFlags.Damaged;

                GLog.Info(LogTags.Combat, $"命中成功: {ctx.Attacker?.name} → {target.name} | 造成伤害: {damage:F0} (倍率: {dmgMultipier}) | 目标剩余HP: {attributes.GetCurrent(AttributeId.HP):F0}");

                // 致死判定与通用生命周期结算
                var targetLifecycle = target.DataModule?.Get<LifecycleRuntimeData>();
                if (attributes.GetCurrent(AttributeId.HP) <= 0f && (targetLifecycle == null || !targetLifecycle.IsDead))
                {
                    ctx.ResultFlags |= HitResultFlags.Killed;
                    target.LifecycleComponent?.Die(ctx.Attacker);
                }
            }
        }

        private void ApplyModifyAttribute(CharacterEntity target, AttributeId attrId, float value)
        {
            var attributes = target.StatusModule?.Attributes;
            if (attributes != null && attributes.Has(attrId))
            {
                attributes.Modify(attrId, value);
            }
        }
    }
}
