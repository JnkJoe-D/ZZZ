namespace ATEditor
{
    /// <summary>
    /// 可选的逐片段窗口登记。旧 IMotionWindowHandler 实现不必实现本接口；
    /// 支持者按 Process 实例移除登记，允许重叠窗口按任意顺序退出。
    /// </summary>
    public interface IMotionWindowScopeHandler
    {
        void EnterWindow(object owner, ClipBase clip);
        void UpdateWindow(object owner, float normalizedTime);
        void ExitWindow(object owner);
    }
}
