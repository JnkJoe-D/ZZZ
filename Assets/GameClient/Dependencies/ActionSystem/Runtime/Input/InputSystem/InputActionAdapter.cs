using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Interactions;
using UnityEngine.InputSystem.LowLevel;
using NativeInputSystem = UnityEngine.InputSystem.InputSystem;
using NativeInputState = UnityEngine.InputSystem.LowLevel.InputState;
using Object = UnityEngine.Object;

namespace ActionSystem.InputSystem
{
    /// <summary>内置原生输入源。状态采集与交互事件分开，不保存第二份玩法 InputState。</summary>
    internal sealed class InputActionAdapter : IActionInputSource, IInputBindingDisplaySource
    {
        private sealed class Subscription
        {
            public InputDefinition Definition;
            public InputAction Action;
            public InputAction HoldAction;
            public InputAction Physical;
            public InputAction Primary => Action ?? HoldAction;
            public Action<InputAction.CallbackContext> ActionCallback;
            public Action<InputAction.CallbackContext> HoldCallback;
            public Action<InputAction.CallbackContext> PhysicalCallback;
            public InputPhysicalState Latest;
            public bool HasState;
        }

        private readonly List<Subscription> _subscriptions = new();
        private readonly Func<double> _clock;
        private InputActionAsset _runtimeAsset;
        private bool _disposed;
        public bool IsEnabled { get; private set; }
        public event Action<InputPhysicalState> StateChanged;
        public event Action<InputSignal> Signal;

        public InputActionAdapter(InputBindingAsset bindings, Func<double> clock = null, bool startEnabled = true)
            : this(bindings != null ? bindings.Bindings : throw new ArgumentNullException(nameof(bindings)),
                bindings.SourceAsset, true, clock, startEnabled) { }

        public InputActionAdapter(IEnumerable<InputActionBinding> bindings, Func<double> clock = null)
            : this(bindings, null, false, clock, true) { }

        private InputActionAdapter(IEnumerable<InputActionBinding> bindings, InputActionAsset source,
            bool requireSource, Func<double> clock, bool startEnabled)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            if (requireSource && source == null) throw new ArgumentException("绑定集未指定源 InputActionAsset。", nameof(source));
            _clock = clock ?? (() => Time.realtimeSinceStartupAsDouble);
            var entries = new List<InputActionBinding>();
            var entryIds = new HashSet<string>(StringComparer.Ordinal);
            var definitions = new HashSet<InputDefinition>();
            var actions = new HashSet<InputAction>();
            foreach (var binding in bindings)
            {
                if (binding?.Definition == null) throw new ArgumentException("输入绑定缺少语义定义。", nameof(bindings));
                if (string.IsNullOrEmpty(binding.EntryId) || !entryIds.Add(binding.EntryId))
                    throw new ArgumentException("绑定条目标识缺失或重复，请在输入编辑器中修正并保存。", nameof(bindings));
                var primary = binding.Action != null ? binding.Action.action : binding.HoldAction != null ? binding.HoldAction.action : null;
                if (primary == null) throw new ArgumentException("输入至少需要一个有效的普通或 Hold Action。", nameof(bindings));
                if (source == null) source = primary.actionMap?.asset;
                var capability = InputBindingCapabilities.AnalyzeSource(source, binding);
                if (!capability.IsValid) throw new ArgumentException(string.Join("\n", capability.Errors), nameof(bindings));
                if (!definitions.Add(binding.Definition) ||
                    binding.Action != null && !actions.Add(binding.Action.action) ||
                    binding.HoldAction != null && !actions.Add(binding.HoldAction.action))
                    throw new ArgumentException("同一绑定集内输入定义与 Action 必须分别唯一。", nameof(bindings));
                entries.Add(binding);
            }
            if (entries.Count == 0) throw new ArgumentException("输入绑定集为空。", nameof(bindings));

            try
            {
                _runtimeAsset = Object.Instantiate(source);
                _runtimeAsset.name = source.name + " (ActionSystem Runtime)";
                _runtimeAsset.Disable();
                _runtimeAsset.bindingMask = source.bindingMask;
                _runtimeAsset.devices = source.devices;
                string overrides = source.SaveBindingOverridesAsJson();
                if (!string.IsNullOrEmpty(overrides)) _runtimeAsset.LoadBindingOverridesFromJson(overrides);
                foreach (var map in source.actionMaps)
                {
                    var copy = _runtimeAsset.FindActionMap(map.id);
                    copy.bindingMask = map.bindingMask;
                    copy.devices = map.devices;
                    foreach (var action in map.actions) _runtimeAsset.FindAction(action.id).bindingMask = action.bindingMask;
                }
                foreach (var entry in entries)
                {
                    var subscription = new Subscription
                    {
                        Definition = entry.Definition,
                        Action = entry.Action != null ? _runtimeAsset.FindAction(entry.Action.action.id) : null,
                        HoldAction = entry.HoldAction != null ? _runtimeAsset.FindAction(entry.HoldAction.action.id) : null
                    };
                    _subscriptions.Add(subscription);
                    subscription.Physical = CreatePhysicalAction(subscription.Primary);
                    subscription.ActionCallback = context => OnInteraction(subscription, context, false);
                    subscription.HoldCallback = context => OnInteraction(subscription, context, true);
                    subscription.PhysicalCallback = _ => OnPhysical(subscription);
                    if (subscription.Action != null)
                    {
                        subscription.Action.started += subscription.ActionCallback;
                        subscription.Action.performed += subscription.ActionCallback;
                        subscription.Action.canceled += subscription.ActionCallback;
                    }
                    if (subscription.HoldAction != null)
                    {
                        subscription.HoldAction.started += subscription.HoldCallback;
                        subscription.HoldAction.performed += subscription.HoldCallback;
                        subscription.HoldAction.canceled += subscription.HoldCallback;
                    }
                    subscription.Physical.performed += subscription.PhysicalCallback;
                    subscription.Physical.canceled += subscription.PhysicalCallback;
                }
                NativeInputSystem.onAfterUpdate += AfterInputUpdate;
                if (startEnabled) SetEnabled(true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool TryGetBindingDisplay(InputDefinition definition, out InputBindingDisplayInfo display)
        {
            display = default;
            if (_disposed) return false;
            foreach (var subscription in _subscriptions)
            {
                if (subscription.Definition != definition) continue;
                var action = subscription.Primary;
                // 默认选当前 mask 下第一条有效绑定，沿用配置顺序；查询不依赖最近一次按键。
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var binding = action.bindings[i];
                    if (binding.isPartOfComposite || string.IsNullOrEmpty(binding.effectivePath)) continue;
                    bool Allowed(InputBinding candidate) =>
                        (!action.bindingMask.HasValue || action.bindingMask.Value.Matches(candidate)) &&
                        (!action.actionMap.bindingMask.HasValue || action.actionMap.bindingMask.Value.Matches(candidate)) &&
                        (!_runtimeAsset.bindingMask.HasValue || _runtimeAsset.bindingMask.Value.Matches(candidate));
                    var paths = new List<string>();
                    if (binding.isComposite)
                    {
                        for (int part = i + 1; part < action.bindings.Count && action.bindings[part].isPartOfComposite; part++)
                            if (Allowed(action.bindings[part]) && !string.IsNullOrEmpty(action.bindings[part].effectivePath)) paths.Add(action.bindings[part].effectivePath);
                    }
                    else if (Allowed(binding)) paths.Add(binding.effectivePath);
                    if (paths.Count == 0) continue;
                    display = new InputBindingDisplayInfo(action.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions), paths.ToArray());
                    return true;
                }
            }
            return false;
        }

        private static InputAction CreatePhysicalAction(InputAction source)
        {
            // 只在自己的资产实例上添加无交互的 Value 采样器，让 Unity 处理复合绑定与 Processor。
            // 普通 Action 优先作为物理来源；仅 Held 时使用 Hold Action 的设备绑定。
            var bindings = source.bindings;
            var physical = source.actionMap.AddAction("__ActionSystemState_" + Guid.NewGuid().ToString("N"),
                InputActionType.Value, processors: source.processors, expectedControlLayout: source.expectedControlType);
            physical.bindingMask = source.bindingMask;
            foreach (var binding in bindings)
            {
                var copy = binding;
                copy.id = Guid.NewGuid();
                copy.interactions = null;
                copy.overrideInteractions = null;
                physical.AddBinding(copy);
            }
            return physical;
        }

        private static bool InEditorUpdate => NativeInputState.currentUpdateType == InputUpdateType.Editor;

        private void OnInteraction(Subscription subscription, InputAction.CallbackContext context, bool hold)
        {
            if (!IsEnabled || _disposed || InEditorUpdate) return;
            var state = Read(subscription, context.action);
            PublishState(subscription, state);
            if (!IsEnabled || _disposed) return;
            if (hold && (!context.performed || !(context.interaction is HoldInteraction) || !state.IsPressed)) return;
            var phase = hold ? InputPhase.Held : context.canceled ? InputPhase.Canceled :
                context.started ? InputPhase.Started : InputPhase.Performed;
            Signal?.Invoke(new InputSignal(state.Definition, phase, state.Value, state.IsPressed, state.Timestamp));
        }

        private void OnPhysical(Subscription subscription)
        {
            if (IsEnabled && !_disposed && !InEditorUpdate) PublishState(subscription, Read(subscription, subscription.Physical));
        }

        private void AfterInputUpdate()
        {
            if (!IsEnabled || _disposed || InEditorUpdate) return;
            foreach (var subscription in _subscriptions)
            {
                if (!IsEnabled || _disposed) break;
                PublishState(subscription, Read(subscription));
            }
        }

        private InputPhysicalState Read(Subscription subscription, InputAction incoming = null)
        {
            // 同一次设备更新中，普通/长按回调可能先于采样 Action；优先使用已进入交互的主 Action。
            // 采样回调及更新结束则读取自身，交互取消后也不会借用已清零的主 Action 值。
            var action = incoming == subscription.Physical ? subscription.Physical :
                incoming != null && subscription.Primary.IsInProgress() ? subscription.Primary : subscription.Physical;
            var value = subscription.Definition.ValueKind == InputValueKind.Vector2 ? action.ReadValue<Vector2>() :
                new Vector2(action.ReadValue<float>(), 0f);
            bool pressed;
            if (subscription.Definition.ValueKind == InputValueKind.Button)
            {
                float point = action.activeControl is ButtonControl button ? button.pressPointOrDefault : NativeInputSystem.settings.defaultButtonPressPoint;
                if (subscription.HasState && subscription.Latest.IsPressed) point *= NativeInputSystem.settings.buttonReleaseThreshold;
                pressed = Mathf.Abs(value.x) >= point;
            }
            else pressed = value.sqrMagnitude > 0.0001f;
            return new InputPhysicalState(subscription.Definition, value, pressed, _clock());
        }

        private InputPhysicalState ReadBaseline(Subscription subscription)
        {
            var state = Read(subscription);
            if (subscription.Definition.ValueKind == InputValueKind.Button)
            {
                // Action 尚未执行初始检查时，先建立现有按键基线，避免重新启用制造一次点击。
                float value = 0f;
                bool pressed = false;
                foreach (var control in subscription.Physical.controls)
                    if (control is InputControl<float> scalar)
                    {
                        float current = scalar.ReadValue();
                        if (Mathf.Abs(current) > Mathf.Abs(value)) value = current;
                        pressed |= control is ButtonControl button ? button.isPressed :
                            Mathf.Abs(current) >= NativeInputSystem.settings.defaultButtonPressPoint;
                    }
                state = new InputPhysicalState(subscription.Definition, new Vector2(value, 0f), pressed, _clock(), true);
            }
            return new InputPhysicalState(state.Definition, state.Value, state.IsPressed, state.Timestamp, true);
        }

        private void PublishState(Subscription subscription, InputPhysicalState state)
        {
            if (!state.IsBaseline && subscription.HasState && state.Value.Equals(subscription.Latest.Value) &&
                state.IsPressed == subscription.Latest.IsPressed) return;
            subscription.Latest = state;
            subscription.HasState = true;
            StateChanged?.Invoke(state);
        }

        public void SynchronizeState()
        {
            if (!IsEnabled || _disposed) return;
            foreach (var subscription in _subscriptions) PublishState(subscription, ReadBaseline(subscription));
        }

        public void SetEnabled(bool enabled)
        {
            if (_disposed || IsEnabled == enabled) return;
            IsEnabled = enabled;
            if (enabled)
            {
                foreach (var subscription in _subscriptions)
                {
                    subscription.Physical.Enable();
                    subscription.Action?.Enable();
                    subscription.HoldAction?.Enable();
                }
                SynchronizeState();
            }
            else
            {
                _runtimeAsset?.Disable(); // 本源的 canceled 回调已由 IsEnabled 屏蔽，不伪造路由事件。
                foreach (var subscription in _subscriptions)
                {
                    // Unity 退出时可能先销毁输入定义，只为仍有效的定义发布清零状态。
                    if (subscription.Definition != null)
                        PublishState(subscription, new InputPhysicalState(subscription.Definition, Vector2.zero, false, _clock(), true));
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            try { SetEnabled(false); }
            finally
            {
                _disposed = true;
                NativeInputSystem.onAfterUpdate -= AfterInputUpdate;
                foreach (var subscription in _subscriptions)
                {
                    if (subscription.Action != null)
                    {
                        subscription.Action.started -= subscription.ActionCallback;
                        subscription.Action.performed -= subscription.ActionCallback;
                        subscription.Action.canceled -= subscription.ActionCallback;
                    }
                    if (subscription.HoldAction != null)
                    {
                        subscription.HoldAction.started -= subscription.HoldCallback;
                        subscription.HoldAction.performed -= subscription.HoldCallback;
                        subscription.HoldAction.canceled -= subscription.HoldCallback;
                    }
                    if (subscription.Physical != null)
                    {
                        subscription.Physical.performed -= subscription.PhysicalCallback;
                        subscription.Physical.canceled -= subscription.PhysicalCallback;
                    }
                }
                if (_runtimeAsset != null)
                {
                    if (Application.isPlaying) Object.Destroy(_runtimeAsset);
                    else Object.DestroyImmediate(_runtimeAsset);
                    _runtimeAsset = null;
                }
                StateChanged = null;
                Signal = null;
            }
        }
    }
}
