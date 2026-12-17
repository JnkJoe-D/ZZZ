using UnityEngine;
using cfg.ZZZ;
using ATEditor;

namespace Game.GamePlay
{
    /// <summary>
    /// 招架拼刀预裁决纯数据上下文
    /// 伴随 ParryClashContract 生命周期闭环，纯 POCO 对象，零 GC。
    /// </summary>
    public class ParryPrecomputedData
    {
        public bool IsValid;
        public bool WillInterrupt;              // 数值比对结果：怪物是否会被打断
        public global::ActionSystem.ActionConfigAsset TargetHitAction;
        public HitReactionType ReactionType;    // 命中效果配置的受击反馈类型
        public float HitStopDuration;
        public float HitStopScale;
        public Vector3 ClashPosition;           // 空间拼刀吸附锚点

        public void Reset()
        {
            IsValid = false;
            WillInterrupt = false;
            TargetHitAction = null;
            ReactionType = HitReactionType.None;
            HitStopDuration = default;
            HitStopScale = default;
            ClashPosition = Vector3.zero;
        }
    }

    /// <summary>
    /// 招架契约预裁决器：专职在契约建立（RegisterContract）后至相撞前，
    /// 仅对该契约绑定的单体怪物攻击进行纯数值打断力比对与受击动作预解析。
    /// </summary>
    public static class ParryPreArbitrator
    {
        public static void Precompute(ParryClashContract contract)
        {
            if (contract == null || contract.Attacker == null || contract.ParryRole == null) return;

            var data = contract.PrecomputedData ??= new ParryPrecomputedData();
            data.Reset();

            CharacterEntity monster = contract.Attacker;
            CharacterEntity player = contract.ParryRole;

            // 1. 预裁决与实际反制读取同一条 HitEffect，不从当前动作或预警强度推测打断力。
            var role = player as RoleEntity;
            var parryWeight = contract.Marker != null ? contract.Marker.ParryWeight : ParryWeight.Heavy;
            var parryEntry = role?.Config?.AssistConfig?.GetParryEntry(parryWeight);
            var hitEffect = parryEntry != null
                ? ConfigManager.Instance?.GetHitEffect(parryEntry.HitEffectId)
                : null;
            var reactionEffect = ActionResilienceHelper.GetHitReactionEffect(hitEffect);
            int parryInterruptLevel = ActionResilienceHelper.GetInterruptLevel(hitEffect);

            // 2. 怪物总抗打断韧性只含基础属性和 Buff 修正。
            int monsterTotalResilience = ActionResilienceHelper.GetTotalResilience(monster);

            // 3. 保持原比较规则：打断力 > 0 且大于等于怪物总韧性。
            bool willInterrupt = parryInterruptLevel > 0 && parryInterruptLevel >= monsterTotalResilience;
            data.WillInterrupt = willInterrupt;
            data.HitStopDuration = parryEntry?.HitStopDuration ?? 0f;
            data.HitStopScale = parryEntry?.HitStopScale ?? 1f;
            data.ReactionType = reactionEffect != null ? reactionEffect.HitReaction : HitReactionType.None;

            // 4. 若打断成立，预先根据相对受击方位解析受击动作
            if (willInterrupt && monster.Config?.hitReactionConfig != null)
            {
                Vector3 faceDir = (player.transform.position - monster.transform.position);
                faceDir.y = 0f;
                float signedAngle = faceDir.sqrMagnitude > 0.0001f 
                    ? Vector3.SignedAngle(monster.transform.forward, faceDir.normalized, Vector3.up) 
                    : 0f;

                monster.Config.hitReactionConfig.TryResolveHitAction(data.ReactionType, signedAngle, 0f, out data.TargetHitAction);
            }

            // 5. 空间拼刀锚点
            if (contract.Marker != null)
            {
                data.ClashPosition = monster.transform.position + monster.transform.rotation * contract.Marker.ClashPositionOffset;
            }

            data.IsValid = true;
        }
    }
}
