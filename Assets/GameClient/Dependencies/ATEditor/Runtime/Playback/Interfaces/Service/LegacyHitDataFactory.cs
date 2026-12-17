using UnityEngine;

namespace ATEditor
{
    /// <summary>旧 HitClip/HitData 的兼容转换；通用 AttackObservation 不持有这些业务字段。</summary>
    public static class LegacyHitDataFactory
    {
        public static HitData Create(GameObject owner, Vector3 center, Collider[] targets, DetectConfig config,
            HitDirectionMode direction = HitDirectionMode.AttackerToTarget, Vector2 customDirection = default,
            Vector3 customWorldDirection = default)
        {
            config = config ?? new DetectConfig();
            var data = new HitData
            {
                deployer = owner, hitBoxCenter = center, targetsCollilders = targets, hitEffectId = config.hitEffectId,
                hitDirectionMode = direction, customHitDirection = customDirection, customWorldDirection = customWorldDirection,
                hitMode = config.hitMode, multiHitCount = config.multiHitCount, multiHitDuration = config.multiHitDuration,
            };
            data.ApplyStrike(config);
            if (config.EffectiveHitCount > 1 && config.lastHitEffectId > 0)
            {
                var legacy = HitSequence.FromLegacy(new AttackDetectionPolicy { detects = new[] { config } });
                SetSequence(ref data, legacy, 0);
            }
            return data;
        }

        public static void SetSequence(ref HitData data, HitSequence sequence, int index)
        {
            var row = sequence.rounds[index];
            int count = row.strikes.Length;
            data.detectionRound = index;
            data.hitMode = count > 1 ? HitMode.Times : HitMode.Once;
            data.multiHitCount = count;
            data.multiHitDuration = row.customTiming ? row.StrikeTime(count - 1) : row.duration;
            data.strikes = new StrikeSettings[count];
            data.strikeOffsets = new float[count];
            var defaults = row.defaults.Resolve(sequence.defaults);
            for (int i = 0; i < count; i++)
            {
                data.strikes[i] = row.strikes[i].Resolve(defaults);
                data.strikeOffsets[i] = row.StrikeTime(i);
            }
            data.ApplyStrike(data.strikes[0]);
        }
    }
}
