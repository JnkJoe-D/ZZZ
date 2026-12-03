using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Interactions;
using UnityEngine.InputSystem.Utilities;
using NativeInputSystem = UnityEngine.InputSystem.InputSystem;

namespace ActionSystem.InputSystem
{
    [Flags]
    public enum InputPhaseMask
    {
        None = 0,
        Started = 1 << 0,
        Performed = 1 << 1,
        Canceled = 1 << 2,
        Held = 1 << 3,
        Ordinary = Started | Performed | Canceled,
        All = Ordinary | Held
    }

    /// <summary>按绑定配置分析可用阶段；不启用 Action、不计时，也不依赖当前是否接入设备。</summary>
    public sealed class InputBindingCapabilities
    {
        public InputPhaseMask SupportedPhases { get; }
        public IReadOnlyList<string> Errors { get; }
        public IReadOnlyList<string> Warnings { get; }
        public bool IsValid => Errors.Count == 0;

        private InputBindingCapabilities(InputPhaseMask phases, List<string> errors, List<string> warnings)
        {
            SupportedPhases = phases;
            Errors = errors.AsReadOnly();
            Warnings = warnings.AsReadOnly();
        }

        public bool Supports(InputPhase phase)
        {
            switch (phase)
            {
                case InputPhase.Started: return (SupportedPhases & InputPhaseMask.Started) != 0;
                case InputPhase.Performed: return (SupportedPhases & InputPhaseMask.Performed) != 0;
                case InputPhase.Canceled: return (SupportedPhases & InputPhaseMask.Canceled) != 0;
                case InputPhase.Held: return (SupportedPhases & InputPhaseMask.Held) != 0;
                default: return false;
            }
        }

        public static InputBindingCapabilities Analyze(InputBindingAsset bindings, InputActionBinding binding)
            => AnalyzeSource(bindings != null ? bindings.SourceAsset : null, binding);

        internal static InputBindingCapabilities AnalyzeSource(InputActionAsset source, InputActionBinding binding)
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            var phases = InputPhaseMask.None;
            if (binding == null || binding.Definition == null)
                errors.Add("输入条目缺少 InputDefinition。");
            if (source == null)
                errors.Add("绑定集未指定源 InputActionAsset。");
            if (errors.Count > 0)
                return new InputBindingCapabilities(phases, errors, warnings);

            if (binding.Action == null && binding.HoldAction == null)
                errors.Add("普通 Action 与 Hold Action 均未绑定；当前条目仅为草稿。");
            else if (binding.Action != null && binding.HoldAction != null &&
                binding.Action.action != null && binding.Action.action == binding.HoldAction.action)
                errors.Add("普通 Action 与 Hold Action 必须引用不同的 Action。");
            else
            {
                if (binding.Action != null && AnalyzeAction(source, binding.Definition,
                    binding.Action, false, errors, warnings))
                    phases |= InputPhaseMask.Ordinary;
                if (binding.HoldAction != null && AnalyzeAction(source, binding.Definition,
                    binding.HoldAction, true, errors, warnings))
                    phases |= InputPhaseMask.Held;
            }
            return new InputBindingCapabilities(phases, errors, warnings);
        }

        private static bool AnalyzeAction(InputActionAsset source, InputDefinition definition,
            InputActionReference reference, bool requireHold, List<string> errors, List<string> warnings)
        {
            string label = requireHold ? "Hold Action" : "普通 Action";
            var action = reference.action;
            if (action == null)
            {
                errors.Add(label + " 引用失效。");
                return false;
            }
            if (action.actionMap?.asset != source)
            {
                errors.Add(label + " 不属于当前绑定集的源 InputActionAsset。");
                return false;
            }
            if (action.type == InputActionType.PassThrough)
            {
                errors.Add(label + " 使用 PassThrough；当前输入状态仅支持 Button 或 Value Action。");
                return false;
            }
            if (!MatchesValueKind(action, definition.ValueKind))
            {
                errors.Add(label + " 的控制值类型与 InputDefinition 不一致或不受支持。");
                return false;
            }

            int initialErrors = errors.Count;
            int pathCount = 0;
            int holdPathCount = 0;
            bool mixedInteractions = false;
            var actionBindings = action.bindings;
            for (int i = 0; i < actionBindings.Count; i++)
            {
                var inputBinding = actionBindings[i];
                if (inputBinding.isPartOfComposite || string.IsNullOrEmpty(inputBinding.effectivePath))
                    continue;
                if (inputBinding.isComposite)
                {
                    bool hasPart = false;
                    for (int part = i + 1; part < actionBindings.Count && actionBindings[part].isPartOfComposite; part++)
                        hasPart |= !string.IsNullOrEmpty(actionBindings[part].effectivePath);
                    if (!hasPart) continue;
                }

                pathCount++;
                bool hasHold = false;
                bool hasOther = false;
                // 与 Input System 的解析顺序一致：绑定交互在前，Action 交互在后，二者合并。
                bool valid = AnalyzeInteractions(inputBinding.effectiveInteractions, label,
                    ref hasHold, ref hasOther, errors);
                valid &= AnalyzeInteractions(action.interactions, label, ref hasHold, ref hasOther, errors);
                if (valid && hasHold) holdPathCount++;
                mixedInteractions |= hasHold && hasOther;
            }

            if (pathCount == 0)
                errors.Add(label + " 没有已配置的有效绑定路径。");
            if (requireHold && pathCount > 0 && holdPathCount == 0)
                errors.Add("长按引用没有有效的 Hold Interaction，不能产生 Held。");
            if (requireHold && holdPathCount > 0 && holdPathCount < pathCount)
                warnings.Add("Hold Action 只有部分绑定包含 Hold，其余绑定不会被映射为 Held。");
            if (requireHold && mixedInteractions)
                warnings.Add("Hold 与其他交互同时存在；是否完成长按由 Input System 的交互顺序裁决，仅转发实际 Hold.performed。");
            return errors.Count == initialErrors;
        }

        private static bool MatchesValueKind(InputAction action, InputValueKind kind)
        {
            if (action.type == InputActionType.Button && kind == InputValueKind.Vector2)
                return false;
            string layout = action.expectedControlType;
            // 未声明控制布局时不猜测设备；实际值读取仍由后续运行时初始化检查。
            if (string.IsNullOrEmpty(layout))
                return true;
            bool vector = NativeInputSystem.IsFirstLayoutBasedOnSecond(layout, "Vector2");
            bool scalar = NativeInputSystem.IsFirstLayoutBasedOnSecond(layout, "Axis");
            return kind == InputValueKind.Vector2 ? vector : scalar;
        }

        private static bool AnalyzeInteractions(string text, string label, ref bool hasHold,
            ref bool hasOther, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(text))
                return true;
            bool valid = true;
            try
            {
                foreach (var interaction in NameAndParameters.ParseMultiple(text))
                {
                    var type = NativeInputSystem.TryGetInteraction(interaction.name);
                    if (type == null)
                    {
                        errors.Add(label + " 使用未注册的交互：" + interaction.name);
                        valid = false;
                    }
                    else if (typeof(HoldInteraction).IsAssignableFrom(type))
                        hasHold = true;
                    else
                        hasOther = true;
                }
            }
            catch (ArgumentException error)
            {
                errors.Add(label + " 的交互配置无法解析：" + error.Message);
                valid = false;
            }
            catch (FormatException error)
            {
                errors.Add(label + " 的交互参数格式不正确：" + error.Message);
                valid = false;
            }
            return valid;
        }
    }
}
