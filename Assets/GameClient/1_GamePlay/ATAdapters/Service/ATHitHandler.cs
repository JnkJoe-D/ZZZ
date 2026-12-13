using System.Collections.Generic;
using UnityEngine;
using ATEditor;


namespace Game.GamePlay
{
    /// <summary>
    /// ATEditor 命中检测适配器（桥接 HitData 与 HitPipeline 管道架构）
    /// </summary>
    public class ATHitHandler : IHitHandler
    {
        private readonly System.Func<int, HitEffectAsset> _resolveEffect;
        private readonly HitPipeline _pipeline;
        private readonly System.Func<long> _playbackIdentity;

        public ATHitHandler(System.Func<int, HitEffectAsset> resolveEffect = null, HitPipeline pipeline = null,
            System.Func<long> playbackIdentity = null)
        {
            _resolveEffect = resolveEffect ?? (id => ConfigManager.Instance?.GetHitEffect(id));
            _pipeline = pipeline ?? HitPipeline.Default;
            _playbackIdentity = playbackIdentity;
        }

        public void OnHitDetect(HitData hitData) => OnHitDetect(hitData, _playbackIdentity?.Invoke() ?? 0);

        internal void OnHitDetect(HitData hitData, long playbackId)
        {
            if (hitData.targetsCollilders == null || hitData.targetsCollilders.Length == 0) return;
            if (hitData.hitEffectId <= 0)
            {
                return;
            }

            var hitEffectConfig = _resolveEffect(hitData.hitEffectId);
            if (hitEffectConfig == null || hitEffectConfig.Effects == null)
            {
                return;
            }

            // 获取攻击者实体
            CharacterEntity attacker = null;
            if (hitData.deployer != null)
            {
                attacker = hitData.deployer.GetComponent<CharacterEntity>();
            }

            // 一次分发独占去重集合，伤害/属性回调中的嵌套命中不会清空外层记录。
            var processedVictims = new HashSet<CharacterEntity>();
                var threatSession = attacker != null ? CombatWarningManager.GetActiveThreatSession(attacker) : null;

                foreach (var collider in hitData.targetsCollilders)
                {
                    if (collider == null) continue;

                    var victim = collider.GetComponentInParent<CharacterEntity>();
                    if (victim == null) continue;

                    // 防止同一个实体身上的多个 Collider 被同时打中导致触发多次重复命中
                    if (!processedVictims.Add(victim)) continue;

                    // 检查该受击者是否已在此攻击威胁会话中被豁免（例如已触发极限闪避）
                    if (threatSession != null && threatSession.HasResolvedFor(victim)) continue;

                // 计算碰撞点和攻击方向
                Vector3 attackerPos = hitData.deployer != null ? hitData.deployer.transform.position : Vector3.zero;
                Vector3 hitBoxPos = hitData.hitBoxCenter;
                Vector3 hitPoint = collider.ClosestPoint(hitBoxPos);

                Vector3 hitDirection = Vector3.forward;
                switch (hitData.hitDirectionMode)
                {
                    case HitDirectionMode.BoxToTarget:
                        hitDirection = (victim.transform.position - hitBoxPos);
                        hitDirection.y = 0f;
                        if (hitDirection.sqrMagnitude < 0.0001f)
                            hitDirection = victim.transform.position - attackerPos;
                        break;

                    case HitDirectionMode.AttackerToTarget:
                        hitDirection = (victim.transform.position - attackerPos);
                        hitDirection.y = 0f;
                        break;

                    case HitDirectionMode.OnEnterCustomRelative:
                        hitDirection = hitData.customWorldDirection;
                        hitDirection.y = 0f;
                        break;
                }

                if (hitDirection.sqrMagnitude < 0.0001f)
                {
                    hitDirection = hitData.deployer != null ? hitData.deployer.transform.forward : Vector3.forward;
                }
                hitDirection.Normalize();

                // 从管道上下文池分配并填充数据
                var pipeline = _pipeline;
                var ctx = pipeline.AllocateContext();

                ctx.Attacker = attacker;
                ctx.Victim = victim;
                ctx.HitCollider = collider;
                ctx.RawHitData = hitData;
                ctx.HitEffectConfig = hitEffectConfig;
                ctx.PlaybackId = playbackId;
                ctx.ThreatSession = threatSession;

                ctx.HitPoint = hitPoint;
                ctx.HitDirection = hitDirection;
                ctx.ReactionAxis = -hitDirection;

                ctx.InterruptLevel = ActionResilienceHelper.GetInterruptLevel(hitEffectConfig);
                ctx.EnableHitStop = hitData.enableHitStop;
                ctx.HitStopDuration = hitData.hitStopDuration;
                ctx.HitStopScale = hitData.hitStopScale;
                ctx.HitVFXPrefab = hitData.hitVFXPrefab;
                ctx.HitVFXScale = hitData.hitVFXScale;
                ctx.HitVFXHeight = hitData.hitVFXHeight;
                ctx.HitVFXFollowTarget = hitData.followTarget;
                ctx.HitAudioClip = hitData.hitAudioClip;
                ctx.HitStunDuration = hitData.hitStunDuration;

                // 多段打击分派驱动（由攻击端驱动；若无有效攻击者宿主则降级单次同步结算）
                if (hitData.hitMode == HitMode.Times && hitData.multiHitCount > 1)
                {
                    MonoBehaviour runner = attacker != null && attacker.gameObject.activeInHierarchy
                        ? (MonoBehaviour)attacker
                        : null;
                    MultiHitDriver.RunMultiHit(runner, pipeline, ctx, hitData.multiHitDuration, hitData.multiHitCount,
                        _playbackIdentity == null ? null : () => playbackId != 0 && _playbackIdentity() == playbackId);
                }
                else
                {
                    ctx.CurrentHitIndex = 0;
                    ctx.TotalHitCount = 1;
                    try { pipeline.Execute(ctx); }
                    finally { pipeline.ReleaseContext(ctx); }
                }
            }
        }

        public void AppendExtraHitTargets(GameObject deployer, List<Collider> outHits)
        {
            // 纯物理命中设计：不再进行任何人工塞入 Collider 的兜底作弊
        }
    }
}
