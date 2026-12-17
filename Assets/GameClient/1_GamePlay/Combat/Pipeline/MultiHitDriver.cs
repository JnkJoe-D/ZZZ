using System.Collections;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 攻击端多段打击驱动器（生命周期脱离受击者，由攻击端或全局时钟驱动）
    /// </summary>
    public static class MultiHitDriver
    {
        /// <summary>
        /// 启动多段打击协程
        /// </summary>
        public static void RunMultiHit(
            MonoBehaviour runner,
            HitPipeline pipeline,
            HitPipelineContext ctx,
            float duration,
            int totalHits,
            System.Func<bool> canContinue = null,
            System.Func<int, HitEffectAsset> resolveEffect = null)
        {
            if (runner == null || !runner.gameObject.activeInHierarchy)
            {
                // 无宿主只能同步结算当前时刻的首击，不能把延迟命中提前。
                try
                {
                    var offsets = ctx.RawHitData.strikeOffsets;
                    if ((offsets == null || offsets[0] == 0f) && ctx.HitEffectConfig != null &&
                        (canContinue == null || canContinue())) pipeline.Execute(ctx);
                }
                finally { pipeline.ReleaseContext(ctx); }
                return;
            }

            runner.StartCoroutine(ExecuteMultiHitRoutine(pipeline, ctx, duration, totalHits, canContinue, resolveEffect));
        }

        private static IEnumerator ExecuteMultiHitRoutine(
            HitPipeline pipeline,
            HitPipelineContext ctx,
            float duration,
            int totalHits,
            System.Func<bool> canContinue,
            System.Func<int, HitEffectAsset> resolveEffect)
        {
            try
            {
                if (canContinue != null && !canContinue()) yield break;
                var data = ctx.RawHitData;
                if (data.strikes == null && (totalHits <= 1 || duration <= 0f))
                {
                    pipeline.Execute(ctx);
                    yield break;
                }

                float elapsed = 0f;
                for (int i = 0; i < totalHits; i++)
                {
                    float due = data.strikeOffsets != null ? data.strikeOffsets[i] : duration * i / totalHits;
                    while (elapsed < due)
                    {
                        yield return null;
                        if (canContinue != null && !canContinue()) yield break;
                        if (ctx.Attacker == null || (ctx.Attacker.DataModule?.Get<LifecycleRuntimeData>()?.IsDead ?? false))
                            yield break;
                        elapsed += ctx.Attacker.Clock != null ? ctx.Attacker.Clock.DeltaTime : Time.deltaTime;
                    }
                    if (canContinue != null && !canContinue()) yield break;
                    // 若攻击者已被销毁或死亡，多段打击立即熔断终止
                    if (ctx.Attacker == null || (ctx.Attacker.DataModule?.Get<LifecycleRuntimeData>()?.IsDead ?? false))
                    {
                        yield break;
                    }

                    // 只要受击者还存在引用（即使已死亡），依然可执行鞭尸表现或打击特效
                    if (ctx.Victim == null)
                    {
                        yield break;
                    }

                    ctx.ResetPerHitState();
                    ctx.CurrentHitIndex = i;
                    ctx.TotalHitCount = totalHits;

                    if (data.strikes != null)
                    {
                        data.ApplyStrike(data.strikes[i]);
                        if (data.hitEffectId <= 0) continue;
                        var effect = i == 0 ? ctx.HitEffectConfig : resolveEffect?.Invoke(data.hitEffectId);
                        if (effect == null || effect.Effects == null) continue;
                        ctx.SetStrike(data, effect);
                    }
                    pipeline.Execute(ctx);
                }
            }
            finally
            {
                pipeline.ReleaseContext(ctx);
            }
        }
    }
}
