// 复制改编旧 TimeSinceActionStartCondition / KeyTapCountCondition。
using System;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    [Serializable, AS.SubclassDisplayName("动作开始后经过时间"), AS.SelectionCategory("动作时间")]
    public sealed class TimeSinceActionStartCondition : AS.IRouteCondition
    {
        public float Threshold = 0.2f;
        public ComparisonMode Mode = ComparisonMode.LessThan;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            if (context.SourceSession?.StartedAt is not double startedAt) return false;
            // 保留旧 Time.time 语义；不是时间轴播放位置，不因 Seek 或起播偏移改变。
            double elapsed = Time.timeAsDouble - startedAt;
            return Mode == ComparisonMode.LessThan ? elapsed < Threshold : elapsed >= Threshold;
        }
    }

    [Serializable, AS.SubclassDisplayName("按键连续点击次数条件"), AS.SelectionCategory("输入时间")]
    public sealed class KeyTapCountCondition : AS.IRouteCondition
    {
        [AS.InputDefinitionReference(AS.InputValueKind.Button)]
        public AS.InputDefinition Input;
        public TapTimeWindowMode WindowMode = TapTimeWindowMode.SlidingWindow;
        [AS.RouteShowIf(nameof(WindowMode), TapTimeWindowMode.SlidingWindow), Range(0.05f, 2f)]
        public float WindowDuration = 0.3f;
        public ConditionCompareOperator Operator = ConditionCompareOperator.LessOrEqual;
        public int ThresholdCount;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            if (Input == null || Input.ValueKind != AS.InputValueKind.Button ||
                !context.Inputs.TryGet(Input, out _)) return false;
            // 与 Host 内置输入源的真实时间戳一致；不混用旧 ActionStartTime 的缩放时间。
            double now = Time.realtimeSinceStartupAsDouble;
            double since;
            switch (WindowMode)
            {
                case TapTimeWindowMode.SlidingWindow:
                    since = now - WindowDuration;
                    break;
                case TapTimeWindowMode.CurrentActionLifetime:
                    if (context.SourceSession?.StartedAtRealtime is not double startedAt) return false;
                    since = startedAt;
                    break;
                default:
                    return false;
            }
            int count = context.Inputs.GetTapCount(Input, since, now);
            return Operator switch
            {
                ConditionCompareOperator.Equal => count == ThresholdCount,
                ConditionCompareOperator.NotEqual => count != ThresholdCount,
                ConditionCompareOperator.LessThan => count < ThresholdCount,
                ConditionCompareOperator.LessOrEqual => count <= ThresholdCount,
                ConditionCompareOperator.GreaterThan => count > ThresholdCount,
                ConditionCompareOperator.GreaterOrEqual => count >= ThresholdCount,
                _ => false
            };
        }
    }
}
