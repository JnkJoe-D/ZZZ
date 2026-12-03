using System;
using System.Collections.Generic;
using ActionSystem.InputSystem;

namespace ActionSystem
{
    /// <summary>
    /// 将输入绑定集接到已有 Controller；不驱动或销毁借用的 Controller。
    /// 配置在创建时形成快照，修改配置后需重建。同一 Controller 的每个输入定义由一个来源维护。
    /// </summary>
    public sealed class ActionInputRuntime : IDisposable
    {
        private readonly Dictionary<string, InputDefinition> _definitions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EventDefinition> _events = new(StringComparer.Ordinal);
        private readonly Dictionary<InputDefinition, InputBindingCapabilities> _capabilities = new();
        private readonly IActionInputSource _source;
        private readonly bool _ownsSource;
        private bool _disposed;

        public ActionController Controller { get; }
        public InputBindingAsset Bindings { get; }
        public InputState Inputs => Controller.Inputs;
        public bool IsEnabled { get; private set; }
        public bool IsDisposed => _disposed;
        /// <summary>仅查询本连接的当前来源；关闭响应仍可展示键位，连接释放后不返回旧配置。</summary>
        public bool TryGetBindingDisplay(InputDefinition definition, out InputBindingDisplayInfo display)
        {
            display = default;
            return !_disposed && definition != null && _capabilities.ContainsKey(definition) &&
                _source is IInputBindingDisplaySource source && source.TryGetBindingDisplay(definition, out display);
        }
        /// <summary>可选业务门控；返回 false 时仍记录输入状态，但不提交路由，例如角色死亡。</summary>
        public Func<InputSignal, bool> SubmissionFilter { get; set; }
        /// <summary>在权威状态更新后通知；业务可在这里消费向量，不必逐按键转发。</summary>
        public event Action<InputPhysicalState> StateChanged;
        internal event Action<InputSignal> Receiving;
        public event Action<InputSignal, ActionSubmission> Submitted;
        /// <summary>本连接完成启停时通知；扩展据此清理派生状态，不影响共享输入源。</summary>
        public event Action<bool> EnabledChanged;

        /// <summary>使用内置原生来源，拥有其独立资产实例和启停/释放。</summary>
        public ActionInputRuntime(ActionController controller, InputBindingAsset bindings, Func<double> clock = null,
            bool startEnabled = true)
            : this(controller, bindings, null, true, clock, startEnabled) { }

        /// <summary>接入外部来源；不拥有时只订阅/退订，启停和释放由调用者负责。</summary>
        public ActionInputRuntime(ActionController controller, InputBindingAsset bindings,
            IActionInputSource source, bool ownsSource, bool startEnabled = true)
            : this(controller, bindings, source ?? throw new ArgumentNullException(nameof(source)), ownsSource, null, startEnabled) { }

        private ActionInputRuntime(ActionController controller, InputBindingAsset bindings,
            IActionInputSource source, bool ownsSource, Func<double> clock, bool startEnabled)
        {
            Controller = controller ?? throw new ArgumentNullException(nameof(controller));
            if (controller.IsDisposed) throw new ObjectDisposedException(nameof(controller));
            Bindings = bindings != null ? bindings : throw new ArgumentNullException(nameof(bindings));
            foreach (var binding in bindings.Bindings)
            {
                var capability = InputBindingCapabilities.Analyze(bindings, binding);
                if (!capability.IsValid)
                    throw new ArgumentException(string.Join("\n", capability.Errors), nameof(bindings));
                if (string.IsNullOrEmpty(binding.EntryId) || _definitions.ContainsKey(binding.EntryId))
                    throw new ArgumentException("绑定条目标识缺失或重复，请在输入编辑器中修正并保存。", nameof(bindings));
                if (_capabilities.ContainsKey(binding.Definition))
                    throw new ArgumentException("同一绑定集内不能重复登记输入定义。", nameof(bindings));
                _definitions.Add(binding.EntryId, binding.Definition);
                _capabilities.Add(binding.Definition, capability);
            }
            foreach (var entry in bindings.Events)
                if (entry != null && entry.Definition != null && !string.IsNullOrEmpty(entry.EntryId))
                    _events.Add(entry.EntryId, entry.Definition);
            if (_definitions.Count == 0) throw new ArgumentException("输入绑定集为空。", nameof(bindings));
            _source = source ?? new InputActionAdapter(bindings, clock, startEnabled: false);
            _ownsSource = ownsSource;
            try { if (startEnabled) SetEnabled(true); }
            catch { Dispose(); throw; }
        }

        /// <summary>单独采集输入时使用的统一出口；返回者负责释放，不暴露原生资产或 Action。</summary>
        public static IActionInputSource CreateSource(InputBindingAsset bindings, Func<double> clock = null) =>
            new InputActionAdapter(bindings, clock);

        /// <summary>按持久条目标识查询，供手写代码与后续生成访问类使用，不依赖排序或显示名。</summary>
        public InputDefinition GetDefinition(string entryId)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ActionInputRuntime),
                "输入连接已释放；请通过 Player.InputRuntimeChanged 获取新连接并重新创建访问器。");
            return _definitions.TryGetValue(entryId, out var definition)
                ? definition : throw new KeyNotFoundException("当前输入绑定集不包含条目：" + entryId);
        }

        /// <summary>可选依赖查询；缺少配置返回 false，已释放连接仍明确报错。</summary>
        public bool TryGetDefinition(string entryId, out InputDefinition definition)
        {
            ThrowIfDisposed();
            definition = null;
            return entryId != null && _definitions.TryGetValue(entryId, out definition) && definition != null;
        }

        public bool TryGetEvent(string entryId, out EventDefinition definition)
        {
            ThrowIfDisposed();
            definition = null;
            return entryId != null && _events.TryGetValue(entryId, out definition) && definition != null;
        }

        public EventDefinition GetEvent(string entryId) => TryGetEvent(entryId, out var definition)
            ? definition : throw new KeyNotFoundException("当前输入配置不包含扩展事件：" + entryId);

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ActionInputRuntime),
                "输入连接已释放；请通过 Player.InputRuntimeChanged 获取新连接并重新创建访问器。");
        }

        public bool Supports(InputDefinition definition, InputPhase phase) => definition != null &&
            _capabilities.TryGetValue(definition, out var capability) && capability.Supports(phase);

        private void OnStateChanged(InputPhysicalState state)
        {
            if (!IsEnabled || _disposed || Controller.IsDisposed || state.Definition == null ||
                !_capabilities.ContainsKey(state.Definition)) return;
            Inputs.Record(state);
            StateChanged?.Invoke(state);
        }

        private void OnSignal(InputSignal signal)
        {
            if (!IsEnabled || _disposed || Controller.IsDisposed || !Supports(signal.Definition, signal.Phase)) return;
            if (SubmissionFilter != null && !SubmissionFilter(signal))
            {
                Inputs.Record(signal);
                return;
            }
            Receiving?.Invoke(signal);
            var submission = Controller.SubmitInput(signal, this);
            Submitted?.Invoke(signal, submission);
        }

        public void SetEnabled(bool enabled)
        {
            if (_disposed || IsEnabled == enabled) return;
            if (!enabled) { Disconnect(); return; }
            if (Controller.IsDisposed) throw new ObjectDisposedException(nameof(Controller));
            IsEnabled = true;
            _source.StateChanged += OnStateChanged;
            _source.Signal += OnSignal;
            try
            {
                if (_ownsSource) _source.SetEnabled(true);
                // 来源可能在构造时已经启用；重新订阅也要补齐基线，不能重放 Started/Held。
                _source.SynchronizeState();
                if (IsEnabled) EnabledChanged?.Invoke(true);
            }
            catch { Disconnect(); throw; }
        }

        private void Disconnect()
        {
            if (!IsEnabled) return;
            IsEnabled = false;
            _source.StateChanged -= OnStateChanged;
            _source.Signal -= OnSignal;
            try
            {
                if (_ownsSource) _source.SetEnabled(false);
            }
            finally
            {
                foreach (var definition in _capabilities.Keys) Inputs.Remove(definition);
                try { EnabledChanged?.Invoke(false); }
                finally { Controller.CancelInputRequests(this); }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Disconnect(); }
            finally
            {
                if (_ownsSource) _source.Dispose();
                EnabledChanged = null;
                StateChanged = null;
                Submitted = null;
                Receiving = null;
                SubmissionFilter = null;
            }
        }
    }
}
