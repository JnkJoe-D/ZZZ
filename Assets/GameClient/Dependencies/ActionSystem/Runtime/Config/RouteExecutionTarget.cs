using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace ActionSystem
{
    [Serializable]
    public abstract class RouteExecutionTarget
    {
        public virtual string DisplayName => GetType().Name;
        public virtual bool IsValid() => true;
        public virtual int MaxExecuteCount { get => 0; set { } }
        /// <summary>扩展目标将其静态动作引用加入集合；无静态引用的动态目标需另行作为预加载入口。</summary>
        public virtual void CollectActionDependencies(ICollection<ActionConfigAsset> dependencies) { }
        public abstract bool CanExecute(in RouteEvaluationContext context);
        public abstract void Execute(RouteExecutionContext context);
    }

    [Serializable, SubclassDisplayName("执行动作")]
    public sealed class ActionRouteTarget : RouteExecutionTarget
    {
        [FormerlySerializedAs("_action")] public ActionConfigAsset Action;
        public override string DisplayName => Action != null ? "动作: " + Action.name : "动作: 未配置";
        public override bool IsValid() => Action != null;
        public override int MaxExecuteCount { get => 1; set { } }
        public override void CollectActionDependencies(ICollection<ActionConfigAsset> dependencies)
        {
            if (Action != null) dependencies.Add(Action);
        }
        public override bool CanExecute(in RouteEvaluationContext context) =>
            Action != null && Action.Timeline != null;
        public override void Execute(RouteExecutionContext context) => context.StartAction();
    }

    /// <summary>项目实现并注入接收者；通用模块不依赖项目事件中心。</summary>
    public interface IActionEventReceiver
    {
        bool CanReceive(EventDefinition definition);
        void Receive(EventDefinition definition, RouteExecutionContext context);
    }

    [Serializable, SubclassDisplayName("执行事件")]
    public sealed class EventRouteTarget : RouteExecutionTarget
    {
        [FormerlySerializedAs("_event")] public EventDefinition RouteExecuteEvent;
        [SerializeField] private int _executeCountLimit = 1;
        public EventDefinition Event => RouteExecuteEvent;
        public override bool IsValid() => RouteExecuteEvent != null;
        public override string DisplayName => "事件: " + (RouteExecuteEvent != null ? RouteExecuteEvent.name : "未配置");
        public override int MaxExecuteCount { get => _executeCountLimit; set => _executeCountLimit = value; }
        public override bool CanExecute(in RouteEvaluationContext context) =>
            RouteExecuteEvent != null && context.Services?.GetService(typeof(IActionEventReceiver)) is IActionEventReceiver receiver &&
            receiver.CanReceive(RouteExecuteEvent);
        public override void Execute(RouteExecutionContext context) =>
            ((IActionEventReceiver)context.Services.GetService(typeof(IActionEventReceiver))).Receive(RouteExecuteEvent, context);
    }
}
