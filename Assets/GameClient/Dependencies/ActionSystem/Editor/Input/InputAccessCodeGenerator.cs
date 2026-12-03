using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ActionSystem.InputSystem;
using UnityEditor;

namespace ActionSystem.Editor
{
    /// <summary>生成输入／扩展事件访问属性，保留已发布成员，不生成设备输入或业务行为。</summary>
    public static class InputAccessCodeGenerator
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);

        public static bool TryBuild(InputBindingAsset asset, out string content, out string error)
        {
            content = null;
            error = null;
            if (asset == null || !asset.GenerateAccessClass)
            {
                error = "请先选择绑定集并启用生成访问类。";
                return false;
            }
            string sourceGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            if (string.IsNullOrEmpty(sourceGuid) || !AssetDatabase.IsMainAsset(asset))
            {
                error = "请先将输入绑定集保存为独立资产，再生成代码。";
                return false;
            }
            var validation = InputBindingValidation.Analyze(asset);
            if (validation.ErrorCount > 0)
            {
                var errors = new List<string>(validation.Errors);
                for (int i = 0; i < validation.Entries.Count; i++)
                    foreach (string message in validation.Entries[i].Errors)
                        errors.Add($"输入项 {i + 1}：{message}");
                error = string.Join("\n", errors);
                return false;
            }
            List<GeneratedInputMember> members;
            try
            {
                if (!TryCollectMembers(asset, out members, out error)) return false;
            }
            catch (Exception exception) when (exception is IOException || exception is DecoderFallbackException)
            {
                error = "无法读取既有生成文件，已保留原文件：" + exception.Message;
                return false;
            }
            var text = new StringBuilder(Header(sourceGuid));
            text.Append('\n');
            bool hasNamespace = !string.IsNullOrEmpty(asset.GeneratedNamespace);
            string indent = hasNamespace ? "    " : string.Empty;
            if (hasNamespace)
                text.Append("namespace ").Append(asset.GeneratedNamespace).Append("\n{\n");
            text.Append(indent).Append("[global::ActionSystem.InputAccessSource(\"").Append(sourceGuid).Append("\")]\n")
                .Append(indent).Append("public sealed class ").Append(asset.GeneratedClassName).Append("\n")
                .Append(indent).Append("{\n")
                .Append(indent).Append("    private readonly global::ActionSystem.ActionInputRuntime _runtime;\n\n")
                .Append(indent).Append("    public ").Append(asset.GeneratedClassName)
                .Append("(global::ActionSystem.ActionInputRuntime runtime)\n")
                .Append(indent).Append("    {\n")
                .Append(indent).Append("        _runtime = runtime ?? throw new global::System.ArgumentNullException(nameof(runtime));\n")
                .Append(indent).Append("    }\n");
            foreach (var member in members)
            {
                string currentName = FindCurrentName(asset, member);
                string warning = currentName == null ? "配置已移除；请先检查此扩展依赖是否可用。" :
                    currentName != member.CodeName ? "已更名为 " + currentName + "，旧成员作为兼容别名保留。" : null;
                string type = member.IsEvent ? "EventDefinition" : "InputDefinition";
                string method = member.IsEvent ? "Event" : "Definition";
                text.Append('\n');
                if (warning != null) text.Append(indent).Append("    [global::System.Obsolete(\"")
                    .Append(Escape(warning)).Append("\", false)]\n");
                text.Append(indent).Append("    [global::ActionSystem.InputAccessMember(\"")
                    .Append(Escape(member.EntryId)).Append("\", ").Append(member.IsEvent ? "true" : "false").Append(")]\n")
                    .Append(indent).Append("    public global::ActionSystem.").Append(type).Append(' ').Append(member.CodeName)
                    .Append(" => _runtime.Get").Append(method).Append("(\"").Append(Escape(member.EntryId)).Append("\");\n")
                    .Append(indent).Append("    public bool TryGet").Append(member.CodeName)
                    .Append("(out global::ActionSystem.").Append(type).Append(" value) => _runtime.TryGet")
                    .Append(method).Append("(\"").Append(Escape(member.EntryId)).Append("\", out value);\n");
            }
            text.Append(indent).Append("}\n");
            if (hasNamespace) text.Append("}\n");
            content = text.ToString();
            return true;
        }

        // 已发布的名字不复用于另一个身份，避免旧扩展悄悄操作新输入。
        private static bool TryCollectMembers(InputBindingAsset asset, out List<GeneratedInputMember> members, out string error)
        {
            members = new List<GeneratedInputMember>(asset.GeneratedMembers);
            string existingPath = AssetDatabase.GUIDToAssetPath(asset.GeneratedScriptGuid ?? string.Empty);
            if (string.IsNullOrEmpty(existingPath)) existingPath = asset.GeneratedFilePath;
            if (File.Exists(existingPath))
            {
                string existing = ReadUtf8(existingPath, out _);
                if (IsOwned(existing, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset))))
                    foreach (Match match in Regex.Matches(existing,
                        @"public (?:global::ActionSystem\.)?(?:InputDefinition|EventDefinition) (\w+) => _runtime.Get(Definition|Event)\(""([^""]+)""\)"))
                        if (!members.Exists(m => m.CodeName == match.Groups[1].Value))
                            members.Add(new(match.Groups[3].Value, match.Groups[1].Value, match.Groups[2].Value == "Event"));
            }
            var current = new List<GeneratedInputMember>();
            foreach (var entry in asset.Bindings)
                if (entry != null) current.Add(new(entry.EntryId, entry.CodeName, false));
            foreach (var entry in asset.Events)
                if (entry != null) current.Add(new(entry.EntryId, entry.CodeName, true));
            foreach (var entry in current)
            {
                var previous = members.Find(m => m.CodeName == entry.CodeName);
                if (previous == null) members.Add(entry);
                else if (previous.EntryId != entry.EntryId || previous.IsEvent != entry.IsEvent)
                {
                    error = "代码名称已被历史成员占用，请为新条目使用新名称：" + entry.CodeName;
                    return false;
                }
            }
            members.Sort((a, b) => string.CompareOrdinal(a.CodeName, b.CodeName));
            var names = new HashSet<string>(StringComparer.Ordinal) { asset.GeneratedClassName, "_runtime",
                "Equals", "GetHashCode", "GetType", "ToString", "ReferenceEquals" };
            foreach (var member in members)
                if (!InputBindingValidation.IsIdentifier(member.CodeName) || !names.Add(member.CodeName) ||
                    !names.Add("TryGet" + member.CodeName))
                {
                    error = "生成访问成员名称冲突（包含兼容成员和 TryGet 方法）：" + member.CodeName;
                    return false;
                }
            error = null;
            return true;
        }

        private static string FindCurrentName(InputBindingAsset asset, GeneratedInputMember member)
        {
            if (member.IsEvent)
            {
                foreach (var entry in asset.Events)
                    if (entry != null && entry.EntryId == member.EntryId) return entry.CodeName;
            }
            else foreach (var entry in asset.Bindings)
                if (entry != null && entry.EntryId == member.EntryId) return entry.CodeName;
            return null;
        }

        /// <summary>校验后才写入；内容不变不写文件，不触发脚本重新导入。</summary>
        public static bool TryGenerate(InputBindingAsset asset, out string message)
        {
            if (!TryBuild(asset, out string content, out message)) return false;
            if (!InputBindingValidation.TryGetOutputPath(asset.GeneratedFilePath,
                out string assetPath, out string fullPath, out message)) return false;
            string temporary = null;
            try
            {
                string sourceGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
                string oldPath = AssetDatabase.GUIDToAssetPath(asset.GeneratedScriptGuid ?? string.Empty);
                string oldFullPath = string.IsNullOrEmpty(oldPath) ? null :
                    Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath), oldPath);
                bool move = oldFullPath != null && oldPath != assetPath && File.Exists(oldFullPath);
                bool bom = false;
                string existing = null;
                if (move)
                {
                    existing = ReadUtf8(oldFullPath, out bom);
                    // Duplicate 绑定集会复制产物 GUID；新副本不能移动原绑定集的文件。
                    if (!IsOwned(existing, sourceGuid)) { move = false; existing = null; }
                }
                string existingPath = move ? oldFullPath : fullPath;
                if (existing == null && File.Exists(existingPath)) existing = ReadUtf8(existingPath, out bom);
                if (existing != null && !IsOwned(existing, sourceGuid))
                {
                    message = "目标生成文件不属于此绑定集，已保留：" + existingPath;
                    return false;
                }
                string newline = existing == null || existing.Contains("\r\n") ? "\r\n" : "\n";
                if (move && (File.Exists(fullPath) || Directory.Exists(fullPath)))
                {
                    message = "新输出位置已存在内容，无法移动原生成文件，请更换路径：" + assetPath;
                    return false;
                }
                EnsureDirectory(assetPath);
                if (move)
                {
                    string moveError = AssetDatabase.MoveAsset(oldPath, assetPath);
                    if (!string.IsNullOrEmpty(moveError)) { message = moveError; return false; }
                }
                bool changed = existing == null || existing.Replace("\r\n", "\n") != content;
                if (changed)
                {
                    // 临时文件留在项目 Temp，同卷替换避免先删除上一份有效代码。
                    string temporaryDirectory = Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath),
                        "Temp", "ActionSystemInputGeneration");
                    Directory.CreateDirectory(temporaryDirectory);
                    temporary = Path.Combine(temporaryDirectory, Guid.NewGuid().ToString("N") + ".tmp");
                    File.WriteAllText(temporary, content.Replace("\n", newline), new UTF8Encoding(bom, true));
                    if (File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
                    else File.Move(temporary, fullPath);
                    temporary = null;
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                }
                string outputGuid = AssetDatabase.AssetPathToGUID(assetPath);
                if (string.IsNullOrEmpty(outputGuid))
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    outputGuid = AssetDatabase.AssetPathToGUID(assetPath);
                }
                if (string.IsNullOrEmpty(outputGuid))
                    throw new IOException("生成文件已写入，但尚未获得 Unity 资产标识：" + assetPath);
                if (asset.GeneratedScriptGuid != outputGuid)
                {
                    using (var serialized = new SerializedObject(asset))
                    {
                        serialized.FindProperty("_generatedScriptGuid").stringValue = outputGuid;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
                TryCollectMembers(asset, out var generatedMembers, out _);
                asset.RecordGeneratedMembers(generatedMembers);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                InputAccessDependencyValidation.Report(asset);
                message = changed ? "已生成：" + assetPath : move ? "生成文件已移动，内容未变：" + assetPath :
                    "生成内容未变化，未重写文件：" + assetPath;
                return true;
            }
            catch (Exception error)
            {
                message = "生成失败：" + error.Message;
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static string ReadUtf8(string path, out bool bom)
        {
            byte[] bytes = File.ReadAllBytes(path);
            bom = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
            return Utf8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        }

        private static bool IsOwned(string content, string sourceGuid) =>
            content.Replace("\r\n", "\n").StartsWith(Header(sourceGuid), StringComparison.Ordinal);

        private static void EnsureDirectory(string assetPath)
        {
            string directory = "Assets";
            string[] parts = assetPath.Split('/');
            for (int i = 1; i < parts.Length - 1; i++)
            {
                string next = directory + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next) &&
                    string.IsNullOrEmpty(AssetDatabase.CreateFolder(directory, parts[i])))
                    throw new IOException("无法创建输出目录：" + next);
                directory = next;
            }
        }

        private static string Header(string sourceGuid) =>
            "// <auto-generated>\n// ActionSystem input binding: " + sourceGuid + "\n// </auto-generated>\n";

        private static string Escape(string value)
        {
            var text = new StringBuilder();
            foreach (char c in value)
            {
                if (c == '\\') text.Append("\\\\");
                else if (c == '"') text.Append("\\\"");
                else if (char.IsControl(c)) text.Append("\\u").Append(((int)c).ToString("x4"));
                else text.Append(c);
            }
            return text.ToString();
        }
    }
}
