using UnityEngine;
using cfg.ZZZ;

namespace Game.GamePlay
{
    /// <summary>统一命中效果的打断力与实体属性韧性的读取。</summary>
    public static class ActionResilienceHelper
    {
        /// <summary>
        /// 沿用表内顺序，选择第一条配置受击反馈或打断力的受击方效果。
        /// 打断力和反馈必须来自同一条效果，不混用攻击者自身的回能／Buff 效果。
        /// </summary>
        public static HitEffectEntry GetHitReactionEffect(HitEffectAsset hitEffect)
        {
            if (hitEffect?.Effects == null) return null;
            foreach (var effect in hitEffect.Effects)
            {
                if (effect == null || effect.EffectTarget != EffectTarget.Victim) continue;
                if (effect.HitReaction != HitReactionType.None || effect.InterruptLevel > 0)
                    return effect;
            }
            return null;
        }

        /// <summary>打断力只取本次命中效果；缺失或配置为 0 时不提供保底值。</summary>
        public static int GetInterruptLevel(HitEffectAsset hitEffect)
        {
            var effect = GetHitReactionEffect(hitEffect);
            return effect != null ? Mathf.Max(0, effect.InterruptLevel) : 0;
        }

        /// <summary>总韧性只取属性最终值（基础值与 Buff 修正），不叠加当前动作韧性。</summary>
        public static int GetTotalResilience(CharacterEntity victim)
        {
            var resilience = victim?.StatusModule?.Attributes?.Get(AttributeId.Resilience);
            return Mathf.Max(0, Mathf.RoundToInt(resilience != null ? resilience.FinalValue : 0f));
        }
    }
}
