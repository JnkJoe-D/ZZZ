using System;
using System.Collections.Generic;
using ATEditor;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>旧执行事件的注册分发入口。只知道已绑定的处理能力，不识别角色或事件业务。</summary>
    public sealed class RouteEventReceiver
    {
        private readonly Dictionary<ExecuteEvent, (Func<bool> CanReceive, Action<AS.RouteExecutionContext> Execute)> _handlers = new();

        /// <summary>空接收器，由项目装配点按需要注册能力。</summary>
        public RouteEventReceiver() { }

        /// <summary>保留已有独立播放宿主的入口；Director 由调用方持有，本服务不驱动或释放它。</summary>
        public RouteEventReceiver(CharacterEntity actor, ActionDirector director,
            Action<ActionRouteExecuteEvent> publish = null)
        {
            RouteEventBindings.Configure(this, actor, () => director, publish);
        }

        /// <summary>
        /// Player 自动装配入口。可在 InitializeAsync 前创建，发送时间轴事件时才读取其 Director。
        /// 不预挂组件，不创建第二个 Director；Player 重建播放上下文后仍读取当前组件。
        /// </summary>
        public static RouteEventReceiver ForPlayer(CharacterEntity actor, AS.ActionSystemPlayer player,
            Action<ActionRouteExecuteEvent> publish = null) => RouteEventBindings.ForPlayer(actor, player, publish);

        /// <summary>按标识绑定判断与执行；再次注册同一标识时显式替换该处理能力。</summary>
        public void Register(ExecuteEvent signal, Func<bool> canReceive, Action execute)
        {
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            Register(signal, canReceive, _ => execute());
        }

        public void Register(ExecuteEvent signal, Func<bool> canReceive, Action<AS.RouteExecutionContext> execute)
        {
            if (signal == ExecuteEvent.None) throw new ArgumentException("不能注册空执行事件。", nameof(signal));
            _handlers[signal] = (canReceive ?? throw new ArgumentNullException(nameof(canReceive)),
                execute ?? throw new ArgumentNullException(nameof(execute)));
        }

        public bool CanReceive(ExecuteEvent signal) =>
            _handlers.TryGetValue(signal, out var handler) && handler.CanReceive();

        public void Receive(ExecuteEvent signal, AS.RouteExecutionContext context = null)
        {
            if (!_handlers.TryGetValue(signal, out var handler) || !handler.CanReceive())
                throw new InvalidOperationException($"[ActionSystemIntegration] 当前宿主未注册可用的 {signal} 处理能力。");
            handler.Execute(context);
        }
    }
}
