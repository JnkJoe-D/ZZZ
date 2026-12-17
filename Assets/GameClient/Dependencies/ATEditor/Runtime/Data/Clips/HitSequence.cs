using System;

namespace ATEditor
{
    [Flags]
    public enum StrikeGroup { None = 0, Effect = 1, Stop = 2, Stun = 4, Visual = 8, Audio = 16, All = 31 }

    [Serializable]
    public class StrikeConfig : StrikeSettings
    {
        public float offset;
        public StrikeGroup overrides;

        public StrikeConfig Clone()
        {
            var copy = (StrikeConfig)MemberwiseClone();
            copy.CopyFrom(this);
            return copy;
        }

        public int EffectId(StrikeSettings parent) => (overrides & StrikeGroup.Effect) != 0 ? hitEffectId : parent.hitEffectId;

        public StrikeSettings Resolve(StrikeSettings parent)
        {
            if (overrides == StrikeGroup.None) return parent;
            if (overrides == StrikeGroup.All) return this;
            var settings = new StrikeSettings();
            settings.CopyFrom(parent, StrikeGroup.All & ~overrides);
            settings.CopyFrom(this, overrides);
            return settings;
        }
    }

    [Serializable]
    public class DetectionRound
    {
        public float offset;
        public bool overrideScope, overrideFilter, overrideDirection;
        public HitBoxScopeConfig scope = new HitBoxScopeConfig();
        public DetectionTargets targets = new DetectionTargets();
        public StrikeConfig defaults = new StrikeConfig();
        public bool customTiming;
        public float duration = 0.2f;
        public StrikeConfig[] strikes = { new StrikeConfig() };

        public float StrikeTime(int index) => customTiming ? strikes[index].offset : duration * index / strikes.Length;
        public HitBoxScopeConfig Scope(HitClip clip) => overrideScope ? scope : clip.hitBoxScope;
        public DetectionTargets Filter(HitClip clip) => overrideFilter ? targets : clip.attackPolicy;
        public DetectionTargets Direction(HitClip clip) => overrideDirection ? targets : clip.attackPolicy;

        public DetectionRound Clone()
        {
            var copy = (DetectionRound)MemberwiseClone();
            copy.scope = scope.Clone();
            copy.targets = targets.Copy();
            copy.defaults = defaults.Clone();
            copy.strikes = Array.ConvertAll(strikes, item => item.Clone());
            return copy;
        }
    }

    [Serializable]
    public class HitSequence
    {
        public bool customTiming;
        public StrikeSettings defaults = new StrikeSettings();
        // 空数组只用于识别旧资产。新序列的轮数和击数只取自数组长度。
        public DetectionRound[] rounds = Array.Empty<DetectionRound>();

        public float RoundTime(int index, float duration) =>
            customTiming ? rounds[index].offset : duration * index / rounds.Length;

        public StrikeSettings Resolve(int round, int strike)
        {
            var row = rounds[round];
            return row.strikes[strike].Resolve(row.defaults.Resolve(defaults));
        }

        public HitSequence Clone()
        {
            var copy = new HitSequence { customTiming = customTiming };
            copy.defaults.CopyFrom(defaults);
            copy.rounds = Array.ConvertAll(rounds, row => row.Clone());
            return copy;
        }

        // 只在读取旧格式时展开末项复用。展开后各行独立，查看和发布不写回源资产。
        public static HitSequence FromLegacy(AttackDetectionPolicy policy)
        {
            int count = policy.detectFrequency == Frequency.Once ? 1 : Math.Max(1, policy.times);
            var result = new HitSequence { rounds = new DetectionRound[count] };
            var source = policy.detects;
            for (int i = 0; i < count; i++)
            {
                var old = (source?.Length > 0 ? source[Math.Min(i, source.Length - 1)] : null) ?? new DetectConfig();
                var row = result.rounds[i] = new DetectionRound
                {
                    duration = old.multiHitDuration > 0 ? old.multiHitDuration : 0.2f,
                    strikes = new StrikeConfig[old.EffectiveHitCount]
                };
                if (i == 0) result.defaults.CopyFrom(old);
                if (source?.Length > 1)
                {
                    row.defaults.CopyFrom(old);
                    row.defaults.overrides = StrikeGroup.All;
                }
                for (int j = 0; j < row.strikes.Length; j++)
                    row.strikes[j] = new StrikeConfig();
                if (row.strikes.Length > 1 && old.lastHitEffectId > 0)
                {
                    var last = row.strikes[row.strikes.Length - 1];
                    last.overrides = StrikeGroup.Effect;
                    last.hitEffectId = old.lastHitEffectId;
                }
            }
            return result;
        }

        public string TimingError(float length)
        {
            float previous = -1;
            for (int i = 0; i < rounds.Length; i++)
            {
                float time = RoundTime(i, length);
                if (!(time >= 0 && time >= previous && time < length))
                    return $"检测 {i + 1} 须按顺序安排在片段结束前";
                previous = time;
                var row = rounds[i];
                if (row.strikes.Length == 0) return $"检测 {i + 1} 缺少命中";
                float last = -1;
                for (int j = 0; j < row.strikes.Length; j++)
                {
                    float offset = row.StrikeTime(j);
                    if (!(offset >= 0 && offset >= last && offset < float.PositiveInfinity))
                        return $"检测 {i + 1} 命中 {j + 1} 的偏移须非负且按时间排列";
                    last = offset;
                }
            }
            return null;
        }
    }
}
