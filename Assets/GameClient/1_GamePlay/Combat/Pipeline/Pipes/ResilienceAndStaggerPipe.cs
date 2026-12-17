using UnityEngine;
using cfg.ZZZ;

namespace Game.GamePlay
{
    /// <summary>
    /// 命中效果打断力、属性韧性与受击硬直判定过滤器
    /// </summary>
    public class ResilienceAndStaggerPipe : IHitPipe
    {
        public string PipeName => "ResilienceAndStaggerPipe";
        public int Priority => 400;

        public void Process(HitPipelineContext ctx)
        {
            if (ctx.IsAborted || ctx.Victim == null) return;

            // 1. 绝对霸体免疫检测（统一由 StatusModule 状态标签权威判定）
            bool isSuperArmor = ctx.Victim.StatusModule != null && ctx.Victim.StatusModule.IsTagImmune("SuperArmor");

            if (isSuperArmor)
            {
                ctx.ResultFlags |= HitResultFlags.SuperArmor;
                ctx.SelectedReactionType = HitReactionType.None;
                return;
            }

            // 2. 纯数据驱动打断力与总韧性裁决
            // 攻击方打断等级：由本次命中效果提供，不依赖攻击者当前动作
            int interruptLevel = ctx.InterruptLevel;

            // 受击方总韧性：基础韧性 + Buff 属性修正
            int totalResilience = ActionResilienceHelper.GetTotalResilience(ctx.Victim);
            ctx.TargetResilience = totalResilience;

            // 只有打断等级 > 0 且大于等于受击方总韧性时，才产生动作打断
            bool isInterrupted = interruptLevel > 0 && interruptLevel >= totalResilience;
            if (ctx.Victim is MonsterEntity monster && monster.StateMachine?.CurrentState is MonsterStunState stun)
                isInterrupted &= stun.AllowsHitReaction;
            if (isInterrupted)
            {
                ctx.ResultFlags |= HitResultFlags.Interrupted;
                ctx.SelectedReactionType = ActionResilienceHelper.GetHitReactionEffect(ctx.HitEffectConfig)?.HitReaction ?? HitReactionType.None;

                // 同步运行时受击数据
                var hitData = ctx.Victim.DataModule?.Get<HitReactionRuntimeData>();
                if (hitData != null)
                {
                    hitData.Set(nameof(hitData.CurrentHitStunDuration), ctx.HitStunDuration);
                    hitData.SetHitReactionAxis(ctx.ReactionAxis);
                    hitData.Set(nameof(hitData.CurrentReactionType), ctx.SelectedReactionType);
                }
            }
            else
            {
                // 未被打断：霸体硬抗，只受伤害/顿帧，不进入受击动作/硬直
                ctx.ResultFlags |= HitResultFlags.SuperArmor;
                ctx.SelectedReactionType = HitReactionType.None;
            }
        }
    }
}
