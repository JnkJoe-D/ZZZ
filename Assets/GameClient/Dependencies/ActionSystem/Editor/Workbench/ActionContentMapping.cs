using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ActionSystem.Editor.Workbench;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    public enum ActionMappingState
    {
        Exact,              // 完全匹配：数字 ID 与文件名模板完全对齐 (绿色)
        FuzzyNameExactId,   // ID 完全对齐，文件名存在轻微修饰词差异 (蓝色)
        NameMismatch,       // ID 匹配，文件名不匹配 (蓝色)
        IdMismatch,         // 文件名完全匹配，但资产 ID 未同步写入 (橙黄色，可同步)
        Conflict,           // ID 与文件名分别指向不同资产 (黄色警告)
        Duplicate,          // 数据源存在重复 ID，或同一预期文件名被多个条目生成
        Missing,            // 工程中尚未创建对应 Action 资产 (红色，可生成)
        InvalidSource       // 数据源条目无效
    }

    public sealed class ActionContentMapping
    {
        public ActionSourceItem Source;
        public string ExpectedFileName;
        public ActionMappingState State;
        public string Message;
        public IReadOnlyList<ActionConfigAsset> Candidates = Array.Empty<ActionConfigAsset>();

        public ActionConfigAsset MatchedAsset => Candidates != null && Candidates.Count > 0 ? Candidates[0] : null;
        public bool CanSyncId => State == ActionMappingState.IdMismatch && MatchedAsset != null;
        public bool CanCreateAction => State == ActionMappingState.Missing && !string.IsNullOrEmpty(ExpectedFileName);

        public bool CanSyncName
        {
            get
            {
                if (MatchedAsset == null || string.IsNullOrEmpty(ExpectedFileName)) return false;
                string currentName = System.IO.Path.GetFileNameWithoutExtension(UnityEditor.AssetDatabase.GetAssetPath(MatchedAsset));
                return !string.Equals(currentName, ExpectedFileName, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>
    /// 通用动作对齐诊断与批量操作引擎：
    /// 负责多维映射评分、状态识别、批量同步 ID 与批量安全创建动作资产。
    /// 纯通用逻辑，绝不依赖任何具体游戏业务。
    /// </summary>
    public static class ActionContentMapper
    {
        public static string ExpectedFileName(ActionSourceItem item, WorkspaceDefinition workspace, string template)
        {
            if (item == null) return string.Empty;
            string tpl = !string.IsNullOrWhiteSpace(template) ? template : ActionWorkbenchSettings.DefaultNamingTemplate;
            string wsName = workspace != null ? ActionWorkbenchSettings.WorkspaceName(workspace) : "Workspace";
            string wsId = workspace?.Id ?? "Workspace";
            string cat = workspace?.Category ?? string.Empty;
            string idStr = item.Id.ToString();
            string nameStr = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : idStr;
            string rolePrefix = wsName + "_";
            string filterName = nameStr.StartsWith(rolePrefix, StringComparison.OrdinalIgnoreCase)
                ? nameStr.Substring(rolePrefix.Length) : nameStr;

            string name = tpl
                .Replace("{Id}", idStr)
                .Replace("{ID}", idStr)
                .Replace("{Name}", nameStr)
                .Replace("{FilterName}", filterName)
                .Replace("{ActionName}", filterName)
                .Replace("{WorkspaceName}", wsName)
                .Replace("{RoleName}", wsName)
                .Replace("{WorkspaceId}", wsId)
                .Replace("{Category}", cat);

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                name = $"{wsName}_Action_{idStr}";
            }

            return name;
        }

        public static List<ActionContentMapping> Build(
            IReadOnlyList<ActionSourceItem> items,
            IReadOnlyList<ActionConfigAsset> actions,
            WorkspaceDefinition workspace,
            string template)
        {
            var rows = new List<ActionContentMapping>();
            if (items == null) return rows;

            foreach (var item in items)
            {
                var row = new ActionContentMapping { Source = item, Candidates = Array.Empty<ActionConfigAsset>() };
                rows.Add(row);

                if (item == null || (item.Id == 0 && string.IsNullOrWhiteSpace(item.Name)))
                {
                    row.State = ActionMappingState.InvalidSource;
                    row.Message = "数据源条目必须包含有效 Id 或非空 Name。";
                    continue;
                }

                row.ExpectedFileName = ExpectedFileName(item, workspace, template);

                var byId = actions.Where(action => action != null && action.ID == item.Id && item.Id != 0).ToList();
                var byName = actions.Where(action => action != null && string.Equals(
                    Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(action)), row.ExpectedFileName,
                    StringComparison.OrdinalIgnoreCase)).ToList();

                row.Candidates = byId.Concat(byName).Distinct().ToList();

                if (items.Count(other => other != null && other.Id == item.Id && item.Id != 0) > 1 || byId.Count > 1 || byName.Count > 1)
                {
                    row.State = ActionMappingState.Duplicate;
                }
                else if (byId.Count == 1 && byName.Count == 1)
                {
                    row.State = byId[0] == byName[0] ? ActionMappingState.Exact : ActionMappingState.Conflict;
                }
                else if (byId.Count == 1)
                {
                    row.State = ActionMappingState.FuzzyNameExactId;
                }
                else if (byName.Count == 1)
                {
                    row.State = ActionMappingState.IdMismatch;
                }
                else
                {
                    row.State = ActionMappingState.Missing;
                }

                row.Message = row.State switch
                {
                    ActionMappingState.Exact => "ID与文件名完全对齐",
                    ActionMappingState.FuzzyNameExactId => "ID一致，文件名存在轻微差异",
                    ActionMappingState.NameMismatch => "ID一致，文件名不一致",
                    ActionMappingState.IdMismatch => "文件名完全匹配，但ID未同步",
                    ActionMappingState.Conflict => "ID与文件名分别指向不同资产",
                    ActionMappingState.Duplicate => "数据源或资产候选中存在重复项",
                    _ => "工程中未找到对应资产"
                };
            }

            // 二次检测：检查是否有不同源生成了相同的预期文件名
            foreach (var group in rows.Where(row => !string.IsNullOrEmpty(row.ExpectedFileName))
                .GroupBy(row => row.ExpectedFileName, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1))
            {
                foreach (var row in group)
                {
                    row.State = ActionMappingState.Duplicate;
                    row.Message = "多条源数据推导出了完全相同的资产文件名";
                }
            }

            return rows;
        }

        /// <summary>
        /// 一键同步所有不匹配的 ID 到对应 Action 资产
        /// </summary>
        public static int BatchSyncAllIds(IEnumerable<ActionContentMapping> items)
        {
            if (items == null) return 0;
            int count = 0;
            foreach (var item in items)
            {
                if (item == null || !item.CanSyncId || item.MatchedAsset == null || item.Source == null) continue;

                var asset = item.MatchedAsset;
                Undo.RecordObject(asset, "Sync Action ID from Data Source");
                var so = new SerializedObject(asset);
                var idProp = so.FindProperty("ID");
                if (idProp != null)
                {
                    idProp.intValue = item.Source.Id;
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(asset);
                    count++;
                }
            }

            if (count > 0)
            {
                AssetDatabase.SaveAssets();
            }

            return count;
        }

        /// <summary>
        /// 单条同步 ID：将资产 ID 更新为数据源 ID
        /// </summary>
        public static bool SyncSingleId(ActionContentMapping row)
        {
            if (row?.MatchedAsset == null || row.Source == null) return false;
            var asset = row.MatchedAsset;
            Undo.RecordObject(asset, "Sync Action ID from Data Source");
            var so = new SerializedObject(asset);
            var idProp = so.FindProperty("ID");
            if (idProp != null)
            {
                idProp.intValue = row.Source.Id;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                return true;
            }
            return false;
        }

        /// <summary>
        /// 单条同步名称：将资产文件名重命名为预期规范名称，并同步 DisplayName
        /// </summary>
        public static string SyncSingleName(ActionContentMapping row)
        {
            if (row?.MatchedAsset == null || string.IsNullOrEmpty(row.ExpectedFileName)) 
                return "条目未关联目标资产或预期文件名为空";

            var asset = row.MatchedAsset;
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) return "未找到资产所在有效路径";

            string currentName = Path.GetFileNameWithoutExtension(path);
            if (!string.Equals(currentName, row.ExpectedFileName, StringComparison.OrdinalIgnoreCase))
            {
                string renameError = AssetDatabase.RenameAsset(path, row.ExpectedFileName);
                if (!string.IsNullOrEmpty(renameError))
                {
                    return renameError;
                }
            }

            if (row.Source != null && !string.IsNullOrEmpty(row.Source.Name))
            {
                Undo.RecordObject(asset, "Sync Action Display Name");
                asset.Name = row.Source.Name;
                EditorUtility.SetDirty(asset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return null;
        }

        /// <summary>
        /// 检测动作资产列表中是否存在 2 个及以上的资产拥有重复 ID
        /// </summary>
        public static bool HasDuplicateActionIds(IEnumerable<ActionConfigAsset> actions, out List<int> duplicateIds)
        {
            duplicateIds = new List<int>();
            if (actions == null) return false;

            duplicateIds = actions
                .Where(a => a != null && a.ID != 0)
                .GroupBy(a => a.ID)
                .Where(g => g.Count() >= 2)
                .Select(g => g.Key)
                .ToList();

            return duplicateIds.Count > 0;
        }

        /// <summary>
        /// 批量同步所有不匹配格式名称的动作资产；若存在重复 ID 冲突资产则直接拦截并返回错误
        /// </summary>
        public static int BatchSyncAllNames(
            IEnumerable<ActionContentMapping> items,
            IEnumerable<ActionConfigAsset> allActions,
            out string error)
        {
            error = null;
            if (items == null) return 0;

            // 安全红线：若存在 2 个及以上资产有重复 ID，严禁执行批量重命名
            if (HasDuplicateActionIds(allActions, out var duplicateIds))
            {
                string idList = string.Join(", ", duplicateIds);
                error = $"检测到当前工程存在重复 Action ID ({idList})！为防止文件冲突与数据覆盖，已禁止批量同步名称，请先修复重复 ID 资产。";
                return 0;
            }

            int count = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var item in items)
                {
                    if (item?.MatchedAsset == null || string.IsNullOrEmpty(item.ExpectedFileName)) continue;

                    string path = AssetDatabase.GetAssetPath(item.MatchedAsset);
                    if (string.IsNullOrEmpty(path)) continue;

                    string currentName = Path.GetFileNameWithoutExtension(path);
                    if (!string.Equals(currentName, item.ExpectedFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        string renameErr = AssetDatabase.RenameAsset(path, item.ExpectedFileName);
                        if (string.IsNullOrEmpty(renameErr))
                        {
                            count++;
                        }
                        else
                        {
                            Debug.LogWarning($"[ActionSystem] 重命名资产 [{currentName}] 失败: {renameErr}");
                        }
                    }

                    if (item.Source != null && !string.IsNullOrEmpty(item.Source.Name))
                    {
                        Undo.RecordObject(item.MatchedAsset, "Sync Action Display Name");
                        item.MatchedAsset.Name = item.Source.Name;
                        EditorUtility.SetDirty(item.MatchedAsset);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (count > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            return count;
        }

        /// <summary>
        /// 单个条目创建或同步 ActionConfigAsset 资产
        /// </summary>
        public static ActionConfigAsset CreateSingleAction(
            WorkspaceDefinition workspace,
            ActionSourceItem source,
            string targetDirectory,
            string template)
        {
            if (source == null || string.IsNullOrEmpty(targetDirectory)) return null;

            targetDirectory = targetDirectory.Replace('\\', '/').TrimEnd('/');
            if (!Directory.Exists(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            string fileName = ExpectedFileName(source, workspace, template);
            if (!fileName.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                fileName += ".asset";
            }

            string assetPath = $"{targetDirectory}/{fileName}";
            ActionConfigAsset action = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(assetPath);

            if (action != null)
            {
                // 已存在同名资产：同步其 ID 与 Name
                Undo.RecordObject(action, "Update Action Asset");
                action.ID = source.Id;
                if (!string.IsNullOrEmpty(source.Name)) action.Name = source.Name;
                EditorUtility.SetDirty(action);
                AssetDatabase.SaveAssets();
                return action;
            }

            action = ScriptableObject.CreateInstance<ActionConfigAsset>();
            action.ID = source.Id;
            action.Name = source.Name;

            AssetDatabase.CreateAsset(action, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return action;
        }

        /// <summary>
        /// 批量为条目推导并创建 ActionConfigAsset 资产
        /// </summary>
        public static int BatchCreateActions(
            WorkspaceDefinition workspace,
            IEnumerable<ActionContentMapping> items,
            string targetDirectory,
            string template)
        {
            if (items == null || string.IsNullOrEmpty(targetDirectory)) return 0;

            targetDirectory = targetDirectory.Replace('\\', '/').TrimEnd('/');
            if (!Directory.Exists(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            int count = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var item in items)
                {
                    if (item == null || item.Source == null) continue;

                    string fileName = !string.IsNullOrEmpty(item.ExpectedFileName)
                        ? item.ExpectedFileName
                        : ExpectedFileName(item.Source, workspace, template);

                    if (!fileName.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    {
                        fileName += ".asset";
                    }

                    string assetPath = $"{targetDirectory}/{fileName}";
                    if (File.Exists(assetPath))
                    {
                        // 若已存在但 ID 为空或不匹配，则补充同步
                        var existAsset = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(assetPath);
                        if (existAsset != null && existAsset.ID != item.Source.Id)
                        {
                            existAsset.ID = item.Source.Id;
                            EditorUtility.SetDirty(existAsset);
                            count++;
                        }
                        continue;
                    }

                    var newAction = ScriptableObject.CreateInstance<ActionConfigAsset>();
                    newAction.ID = item.Source.Id;
                    newAction.Name = item.Source.Name;

                    AssetDatabase.CreateAsset(newAction, assetPath);
                    count++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            return count;
        }
    }
}

