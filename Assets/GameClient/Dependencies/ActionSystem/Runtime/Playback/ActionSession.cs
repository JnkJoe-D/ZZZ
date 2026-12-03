using System;
using ATEditor;

namespace ActionSystem
{
    public enum ActionSessionState
    {
        Preparing,
        Playing,
        Paused,
        Completed,
        Interrupted,
        Failed,
        Rejected
    }

    /// <summary>每次播放独立的运行数据，不写回动作配置资产。</summary>
    public sealed class ActionSession
    {
        public ActionConfigAsset Action { get; }
        public ActionTimeline Timeline { get; }
        public ActionConfigAsset PreviousAction { get; }
        internal ActionWindowRouteTable RouteTable { get; }
        internal bool CompletionPending { get; set; }
        /// <summary>仅完成策略启动的会话记录源动作实际退出相位（秒）。</summary>
        internal float? CompletionSourceTime { get; set; }
        internal bool CompletionRouteHandled { get; set; }
        public long PlaybackId { get; internal set; }
        public ActionSessionState State { get; internal set; } = ActionSessionState.Preparing;
        /// <summary>成功开始播放时的 Unity 缩放时间；暂停／Seek 不重置，未开始时为空。</summary>
        public double? StartedAt { get; internal set; }
        /// <summary>同一开始时刻的真实时间，与内置输入源时间戳对齐；不表示时间轴位置。</summary>
        public double? StartedAtRealtime { get; internal set; }
        public Exception Error { get; internal set; }
        internal object OwnerToken { get; }
        private readonly RouteExecutionTracker _executionTracker = new();

        internal bool CanExecuteTarget(ActionRoute route, RouteExecutionTarget target) =>
            _executionTracker.CanExecuteTarget(route, target);

        internal void RecordTarget(ActionRoute route, RouteExecutionTarget target)
        {
            _executionTracker.RecordExecuted(route, target);
        }

        public int GetExecutedCount(ActionRoute route, RouteExecutionTarget target) =>
            _executionTracker.GetExecutedCount(route, target);

        internal bool IsRouteConsumed(ActionRoute route) => _executionTracker.IsRouteConsumed(route);

        internal ActionSession(object ownerToken, ActionConfigAsset action, ActionConfigAsset previousAction = null)
        {
            OwnerToken = ownerToken;
            Action = action;
            Timeline = action.Timeline;
            PreviousAction = previousAction;
            RouteTable = ActionRouteTableBuilder.BuildTable(action, previousAction);
        }
    }
}
