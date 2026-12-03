// 自动化防御：修复 Unity 引擎在嵌套 [SerializeReference] 对象为 null 时可能写出悬空 'rid: -2' 导致的
// [Worker0] The serialized array of [SerializeReference] objects is missing entry for Refid -2 报错。
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>
    /// ActionSystem 资产序列化防御与净化处理器
    /// </summary>
    public sealed class ActionSerializeReferenceSanitizer : UnityEditor.AssetModificationProcessor
    {
        private static readonly Regex RidMinusTwoRegex = new Regex(@"rid:\s*-2", RegexOptions.Compiled);
        private static readonly Regex RefIdsMinusTwoRegex = new Regex(@"RefIds:[\s\S]*?-\s*rid:\s*-2", RegexOptions.Compiled);

        /// <summary>
        /// 当 Unity 保存资产时拦截检测，若发现缺失 entry 则就地静默修复
        /// </summary>
        public static string[] OnWillSaveAssets(string[] paths)
        {
            if (paths == null) return paths;

            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;

                SanitizeAssetFile(path);
            }

            return paths;
        }

        /// <summary>
        /// 检查并修复单个资产文件中的 Refid -2 悬空引用
        /// </summary>
        public static bool SanitizeAssetFile(string assetPath)
        {
            if (!File.Exists(assetPath)) return false;

            try
            {
                string text = File.ReadAllText(assetPath, Encoding.UTF8);
                if (!RidMinusTwoRegex.IsMatch(text)) return false;
                if (RefIdsMinusTwoRegex.IsMatch(text)) return false;

                // 包含 rid: -2 但 RefIds 列表中没有注册该条目
                // 查找 references 节点并在 RefIds: 列表最前面注入 - rid: -2 描述
                int refIdsIndex = text.IndexOf("RefIds:", StringComparison.Ordinal);
                if (refIdsIndex < 0) return false;

                int insertPos = text.IndexOf('\n', refIdsIndex);
                if (insertPos < 0) return false;
                insertPos += 1;

                string patch = "    - rid: -2\n      type: {class: , ns: , asm: }\n";
                string repaired = text.Insert(insertPos, patch);

                File.WriteAllText(assetPath, repaired, Encoding.UTF8);
                Debug.Log($"[ActionSystem] 已自动为动作资产补充 missing Refid -2 占位条目: {assetPath}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ActionSystem] 检测资产序列化状态异常: {assetPath}, 错误: {ex.Message}");
                return false;
            }
        }
    }
}
