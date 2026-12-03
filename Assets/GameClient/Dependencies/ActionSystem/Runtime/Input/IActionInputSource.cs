using System;

namespace ActionSystem
{
    /// <summary>内置或外部输入源共用的状态/事件出口；不承担动作选择和逻辑帧推进。</summary>
    public interface IActionInputSource : IDisposable
    {
        bool IsEnabled { get; }
        event Action<InputPhysicalState> StateChanged;
        event Action<InputSignal> Signal;
        void SetEnabled(bool enabled);
        void SynchronizeState();
    }
}
