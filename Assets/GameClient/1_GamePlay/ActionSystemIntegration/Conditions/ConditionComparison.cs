using UnityEngine;

namespace Game.GamePlay
{
    public enum DistanceComparisonMode
    {
        [InspectorName("小于指定距离 (LessThan)")]
        LessThan = 0,
        [InspectorName("大于等于指定距离 (GreaterThanOrEqual)")]
        GreaterThanOrEqual = 1,
        [InspectorName("区间内 [Min, Max] (Between)")]
        Between = 2,
        [InspectorName("区间外 (Outside)")]
        Outside = 3
    }

    public enum ComparisonMode
    {
        LessThan,
        GreaterThanOrEqual
    }

    public enum TapTimeWindowMode
    {
        [InspectorName("最近滑动时间窗口 (秒)")]
        SlidingWindow = 0,

        [InspectorName("当前动作播放至今 (Action Start)")]
        CurrentActionLifetime = 10,
    }

    public enum ConditionCompareOperator
    {
        [InspectorName("等于 (==)")]
        Equal = 0,

        [InspectorName("不等于 (!=)")]
        NotEqual = 1,

        [InspectorName("小于 (<)")]
        LessThan = 2,

        [InspectorName("小于等于 (<=)")]
        LessOrEqual = 3,

        [InspectorName("大于 (>)")]
        GreaterThan = 4,

        [InspectorName("大于等于 (>=)")]
        GreaterOrEqual = 5,
    }
}
