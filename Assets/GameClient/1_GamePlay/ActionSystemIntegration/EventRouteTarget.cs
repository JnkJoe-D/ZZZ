// 复制改编自 Action/Route/Target/RouteExecutionTarget.cs 的 EventRouteTarget。
using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>旧执行事件资产的兼容目标；能力由项目装配，不把业务枚举加入通用库。</summary>
    [Serializable, AS.SubclassDisplayName("执行路由事件"), AS.SelectionCategory("业务事件")]
    [MovedFrom(true, sourceNamespace: "Game.GamePlay.ActionSystemIntegration", sourceAssembly: "Assembly-CSharp", sourceClassName: "ZZZEventRouteTarget")]
    public sealed class EventRouteTarget : AS.RouteExecutionTarget
    {
        public ExecuteEvent RouteExecuteEvent = ExecuteEvent.None;
        [SerializeField] private int _executeCountLimit = 1;
        public override string DisplayName => $"业务事件: {RouteExecuteEvent}";
        public override int MaxExecuteCount { get => _executeCountLimit; set => _executeCountLimit = value; }
        public override bool IsValid() => RouteExecuteEvent != ExecuteEvent.None;
        public override bool CanExecute(in AS.RouteEvaluationContext context) =>
            context.Services?.GetService(typeof(RouteEventReceiver)) is RouteEventReceiver receiver &&
            receiver.CanReceive(RouteExecuteEvent);
        public override void Execute(AS.RouteExecutionContext context) =>
            ((RouteEventReceiver)context.Services.GetService(typeof(RouteEventReceiver))).Receive(RouteExecuteEvent, context);
    }
}
