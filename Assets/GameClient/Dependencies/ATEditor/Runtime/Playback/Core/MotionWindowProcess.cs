using UnityEngine;

namespace ATEditor
{
    /// <summary>运动窗口共用生命周期；未进入的片段和重复清理不会撤掉其他片段的状态。</summary>
    public abstract class MotionWindowProcess<TClip> : ProcessBase<TClip> where TClip : ClipBase
    {
        private IMotionWindowHandler _handler;
        private bool _entered;
        public override void OnEnable() => _handler = context.GetService<IMotionWindowHandler>();
        public override void OnEnter()
        {
            if (_entered || _handler == null) return;
            _entered = true;
            if (_handler is IMotionWindowScopeHandler scoped) scoped.EnterWindow(this, clip);
            else EnterLegacy(_handler);
        }
        public override void OnUpdate(float currentTime, float deltaTime)
        {
            if (!_entered) return;
            float t = clip.Duration > 0.0001f ? Mathf.Clamp01((currentTime - clip.StartTime) / clip.Duration) : 1f;
            if (_handler is IMotionWindowScopeHandler scoped) scoped.UpdateWindow(this, t);
            else UpdateLegacy(_handler, t);
        }
        public override void OnSeek(float targetTime)
        {
            if (_entered && _handler is IMotionWindowScopeHandler scoped)
            {
                scoped.ExitWindow(this);
                scoped.EnterWindow(this, clip);
                OnUpdate(targetTime, 0f);
            }
        }
        public override void OnExit() => Release();
        public override void OnStop() => Release();
        private void Release()
        {
            if (!_entered) return;
            _entered = false;
            if (_handler is IMotionWindowScopeHandler scoped) scoped.ExitWindow(this);
            else ExitLegacy(_handler);
        }
        protected abstract void EnterLegacy(IMotionWindowHandler handler);
        protected abstract void ExitLegacy(IMotionWindowHandler handler);
        protected virtual void UpdateLegacy(IMotionWindowHandler handler, float normalizedTime) { }
        public override void Reset()
        {
            _entered = false;
            _handler = null;
            base.Reset();
        }
    }
}
