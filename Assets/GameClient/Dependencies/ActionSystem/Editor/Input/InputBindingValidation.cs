using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ActionSystem.InputSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionSystem.Editor
{
    /// <summary>窗口刷新时分析一次；草稿错误不阻止保存资产。</summary>
    public sealed class InputBindingValidation
    {
        public sealed class Entry
        {
            public InputBindingCapabilities Capabilities { get; }
            public List<string> Errors { get; } = new();
            public List<string> Warnings { get; } = new();

            internal Entry(InputBindingCapabilities capabilities)
            {
                Capabilities = capabilities;
                Errors.AddRange(capabilities.Errors);
                Warnings.AddRange(capabilities.Warnings);
            }
        }

        private static readonly HashSet<string> Keywords = new((
            "abstract as base bool break byte case catch char checked class const continue decimal default delegate " +
            "do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int " +
            "interface internal is lock long namespace new null object operator out override params private protected " +
            "public readonly ref return sbyte sealed short sizeof stackalloc static string struct switch this throw " +
            "true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while __arglist __makeref __reftype __refvalue").Split(' '));
        private static readonly HashSet<string> ReservedMembers = new()
        {
            "_runtime", "Equals", "GetHashCode", "GetType", "ToString", "ReferenceEquals"
        };

        public List<Entry> Entries { get; } = new();
        public List<string> Errors { get; } = new();
        public List<string> Warnings { get; } = new();
        public int ErrorCount { get; private set; }
        public int WarningCount { get; private set; }

        public static InputBindingValidation Analyze(InputBindingAsset asset)
        {
            var result = new InputBindingValidation();
            if (asset == null) return result;
            if (asset.EditorSourceAsset == null) result.Errors.Add("请选择本绑定集使用的 InputAction 资产。");
            var definitions = new Dictionary<InputDefinition, int>();
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            var ids = new Dictionary<string, int>(StringComparer.Ordinal);
            var actions = new Dictionary<InputAction, int>();
            for (int i = 0; i < asset.Bindings.Count; i++)
            {
                var binding = asset.Bindings[i];
                var entry = new Entry(InputBindingCapabilities.Analyze(asset, binding));
                result.Entries.Add(entry);
                if (binding == null) continue;
                CheckDuplicate(definitions, binding.Definition, i, "同一输入定义重复登记。", result);
                if (string.IsNullOrEmpty(binding.EntryId)) entry.Errors.Add("缺少条目标识，请保存以补齐。");
                else CheckDuplicate(ids, binding.EntryId, i, "条目标识重复，请保存以修正。", result);
                if (!IsIdentifier(binding.CodeName)) entry.Errors.Add("代码名称须为合法英文 C# 标识符，不能使用关键字。");
                else
                {
                    CheckDuplicate(names, binding.CodeName, i, "代码名称与其他输入重复。", result);
                    if (ReservedMembers.Contains(binding.CodeName) || binding.CodeName == asset.GeneratedClassName)
                        entry.Errors.Add("代码名称与生成类或保留成员冲突。");
                }
                CheckDuplicate(actions, binding.EditorAction != null ? binding.EditorAction.action : null, i,
                    "同一 Action 被重复映射，请分别绑定不同 Action。", result);
                CheckDuplicate(actions, binding.EditorHoldAction != null ? binding.EditorHoldAction.action : null, i,
                    "同一 Action 被重复映射，请分别绑定不同 Action。", result);
            }
            foreach (var entry in asset.Events)
            {
                if (entry == null) { result.Errors.Add("扩展事件条目为空。"); continue; }
                if (string.IsNullOrEmpty(entry.EntryId) || ids.ContainsKey(entry.EntryId))
                    result.Errors.Add("扩展事件标识缺失或重复，请保存修正。");
                else ids.Add(entry.EntryId, -1);
                if (!IsIdentifier(entry.CodeName) || names.ContainsKey(entry.CodeName) ||
                    ReservedMembers.Contains(entry.CodeName) || entry.CodeName == asset.GeneratedClassName)
                    result.Errors.Add("扩展事件代码名称非法或重复：" + entry.CodeName);
                else names.Add(entry.CodeName, -1);
                if (entry.Definition == null) result.Errors.Add("扩展事件未引用定义：" + entry.CodeName);
            }
            result.Warnings.AddRange(InputAccessDependencyValidation.GetWarnings(asset));
            if (asset.GenerateAccessClass)
            {
                if (!IsIdentifier(asset.GeneratedClassName)) result.Errors.Add("生成类名不是合法的英文 C# 标识符。");
                if (!string.IsNullOrEmpty(asset.GeneratedNamespace))
                    foreach (var part in asset.GeneratedNamespace.Split('.'))
                        if (!IsIdentifier(part)) { result.Errors.Add("生成命名空间格式不正确。"); break; }
                if (!TryGetOutputPath(asset.GeneratedFilePath, out _, out _, out string pathError))
                    result.Errors.Add(pathError);
            }
            result.ErrorCount = result.Errors.Count;
            result.WarningCount = result.Warnings.Count;
            foreach (var entry in result.Entries)
            {
                result.ErrorCount += entry.Errors.Count;
                result.WarningCount += entry.Warnings.Count;
            }
            return result;
        }

        internal static bool TryGetOutputPath(string configured, out string assetPath, out string fullPath, out string error)
        {
            assetPath = (configured ?? string.Empty).Replace('\\', '/');
            fullPath = null;
            error = "生成路径须为 Assets 内的 .cs 文件，不允许空目录名、非法字符或相对路径跳转。";
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return false;
            var parts = assetPath.Split('/');
            foreach (string part in parts)
            {
                if (string.IsNullOrWhiteSpace(part) || part == "." || part == ".." ||
                    part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            }
            try
            {
                fullPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath));
                error = null;
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
        }

        private static void CheckDuplicate<T>(Dictionary<T, int> seen, T key, int index,
            string message, InputBindingValidation result) where T : class
        {
            if (key == null) return;
            if (seen.TryGetValue(key, out int previous))
            {
                result.Entries[index].Errors.Add(message);
                if (previous != index) result.Entries[previous].Errors.Add(message);
            }
            else seen.Add(key, index);
        }

        public static bool IsIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value) || Keywords.Contains(value)) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '_' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') continue;
                if (i > 0 && c >= '0' && c <= '9') continue;
                return false;
            }
            return true;
        }

        public static string SuggestCodeName(string name)
        {
            var text = new StringBuilder();
            foreach (char c in name ?? string.Empty)
                text.Append(c == '_' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' ||
                    c >= '0' && c <= '9' ? c : '_');
            string value = text.ToString().Trim('_');
            if (string.IsNullOrEmpty(value)) value = "Input";
            if (value[0] >= '0' && value[0] <= '9' || Keywords.Contains(value)) value = "_" + value;
            return value;
        }

        public static string PhaseLabel(InputPhaseMask phases)
        {
            if (phases == InputPhaseMask.None) return "无可用阶段";
            if (phases == InputPhaseMask.All) return "Started / Performed / Canceled / Held";
            if (phases == InputPhaseMask.Ordinary) return "Started / Performed / Canceled";
            return phases.ToString();
        }
    }
}
