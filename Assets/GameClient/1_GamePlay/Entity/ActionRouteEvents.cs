using UnityEngine;

namespace Game.GamePlay
{
    public enum RouteEventType
    {
        [InspectorName("无")]
        None = 0,
        [InspectorName("切入")]
        SwitchIn = 10,
        [InspectorName("切出")]
        SwitchOut = 20,
        [InspectorName("招架支援开始")]
        ParryAidStart = 30,
        [InspectorName("招架支援")]
        ParryAid = 40,
        [InspectorName("招架支援 点数不足")]
        FallbackEvasionIn = 35,
        [InspectorName("开始闪避支援")]
        EvasionAidStart = 50,
        [InspectorName("开始连携技")]
        ChainAttack = 60,
        [InspectorName("快速支援")]
        QuickAid = 70,
        [InspectorName("移动输入归零 阻尼")]
        LostMoveInput = 80,
        [InspectorName("移动输入归零")]
        LostMoveInputRaw = 85,
    }

    public enum ExecuteEvent
    {
        None = 0,
        SwitchCaptureSucceed = 10,
        [InspectorName("时间轴回卷")]
        TimelineRewind = 20,
        [InspectorName("设置时间轴跳跃标记")]
        TimelineSkip = 30,
        [InspectorName("招架支援开始")]
        ParryAidStart = 40,
        [InspectorName("避险切人开始 点数不足")]
        FallbackEvasionStart = 45,
        [InspectorName("闪避支援开始")]
        EvasionAidStart = 50,
        [InspectorName("连携技开始")]
        ChainAttackStart = 60,
        [InspectorName("快速支援开始")]
        QuickAidStart = 70,
    }
}
