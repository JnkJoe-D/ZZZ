using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Game.Editor.Workspace;

namespace ATEditor.Editor
{
    public interface IATWorkspaceCatalog
    {
        event Action Changed;
        SharedWorkspaceData Read();
        void SaveIdentity(SharedWorkspaceDefinition workspace, string id, bool creating);
    }

    /// <summary>
    /// ATEditor 工作区中央数据库 (ScriptableObject)
    /// 承载 ATEditor 专属扩展数据（PreviewPrefab、场景站位），项目可通过目录提供者共享工作区身份。
    /// 分类固定为：Role, Monster, Common
    /// 命名示例：Role_Ellen, Monster_TyrfingInfested, Common_Shared
    /// </summary>
    public class ATEditorWorkspaceDatabase : ScriptableObject
    {
        public const string DefaultAssetPath = "Assets/GameClient/Dependencies/ATEditor/Settings/WorkspaceDatabase.asset";
        public const string DefaultCategory = SharedWorkspaceDefinition.CategoryRole;

        public static readonly string[] FixedCategories = new[]
        {
            SharedWorkspaceDefinition.CategoryRole,
            SharedWorkspaceDefinition.CategoryMonster,
            SharedWorkspaceDefinition.CategoryCommon
        };

        [SerializeField]
        private List<string> categories = new List<string>(FixedCategories);

        [SerializeField]
        private List<ATWorkspaceDefinition> workspaces = new List<ATWorkspaceDefinition>();

        [Header("工作区全局路径配置")]
        [SerializeField]
        private string jsonRootDirectory = "Assets/Content/Unity/Serializations/JSON/ActionTimelines";

        [SerializeField]
        private string soRootDirectory = "Assets/Content/Unity/Serializations/ScriptableObjects/ActionTimelines";

        public string JsonRootDirectory
        {
            get => string.IsNullOrEmpty(jsonRootDirectory) ? "Assets/Content/Unity/Serializations/JSON/ActionTimelines" : jsonRootDirectory;
            set
            {
                string normalized = value?.Trim().Replace('\\', '/').TrimEnd('/');
                if (string.IsNullOrEmpty(normalized)) normalized = "Assets/Content/Unity/Serializations/JSON/ActionTimelines";
                if (jsonRootDirectory != normalized)
                {
                    jsonRootDirectory = normalized;
                    EditorUtility.SetDirty(this);
                    AssetDatabase.SaveAssets();
                }
            }
        }

        public string SoRootDirectory
        {
            get => string.IsNullOrEmpty(soRootDirectory) ? "Assets/Content/Unity/Serializations/ScriptableObjects/ActionTimelines" : soRootDirectory;
            set
            {
                string normalized = value?.Trim().Replace('\\', '/').TrimEnd('/');
                if (string.IsNullOrEmpty(normalized)) normalized = "Assets/Content/Unity/Serializations/ScriptableObjects/ActionTimelines";
                if (soRootDirectory != normalized)
                {
                    soRootDirectory = normalized;
                    EditorUtility.SetDirty(this);
                    AssetDatabase.SaveAssets();
                }
            }
        }

        public string GetWorkspaceJsonDirectory(ATWorkspaceDefinition ws) =>
            TimelineAssetPaths.DirectoryFor(JsonRootDirectory, WorkspaceFolder(ws), ws?.JsonDirectory);

        public string GetWorkspaceAssetDirectory(ATWorkspaceDefinition ws) =>
            TimelineAssetPaths.DirectoryFor(SoRootDirectory, WorkspaceFolder(ws), ws?.SoDirectory);

        private static string WorkspaceFolder(ATWorkspaceDefinition workspace) =>
            string.IsNullOrWhiteSpace(workspace?.FolderName) ? workspace?.Id : workspace.FolderName;

        private static ATEditorWorkspaceDatabase _instance;
        private static IATWorkspaceCatalog _catalog;
        private SharedWorkspaceData _shared;
        private List<ATWorkspaceDefinition> _sharedView;
        public static event Action WorkspacesChanged;

        public static void UseCatalog(IATWorkspaceCatalog catalog)
        {
            if (_catalog != null) _catalog.Changed -= RefreshOpenDatabase;
            _catalog = catalog;
            if (_catalog != null) _catalog.Changed += RefreshOpenDatabase;
            RefreshOpenDatabase();
        }

        private static void RefreshOpenDatabase()
        {
            if (_instance != null) _instance.RefreshCatalog();
        }

        public void RefreshCatalog()
        {
            try
            {
                _shared = _catalog?.Read();
                _sharedView = _shared?.Workspaces.Select(identity =>
                {
                    var local = FindLocal(identity.Id)?.Clone() ?? new ATWorkspaceDefinition();
                    local.ApplySharedDefinition(identity);
                    return local;
                }).ToList();
            }
            catch (Exception error)
            {
                Debug.LogError($"读取公共工作区失败：{error.Message}");
            }
            WorkspacesChanged?.Invoke();
        }

        private ATWorkspaceDefinition FindLocal(string id) =>
            workspaces.Find(ws => string.Equals(ws.Id, id, StringComparison.OrdinalIgnoreCase));

        public static ATEditorWorkspaceDatabase Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = GetOrCreateDatabase();
                    _instance.RefreshCatalog();
                }
                return _instance;
            }
        }

        public IReadOnlyList<string> Categories => _shared?.Categories ?? categories;
        public IReadOnlyList<ATWorkspaceDefinition> Workspaces => _sharedView ?? workspaces;

        public static ATEditorWorkspaceDatabase GetOrCreateDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<ATEditorWorkspaceDatabase>(DefaultAssetPath);
            if (db == null)
            {
                string directory = Path.GetDirectoryName(DefaultAssetPath);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                db = CreateInstance<ATEditorWorkspaceDatabase>();
                db.EnsureDefaultCategories();
                db.EnsureDefaultWorkspaces();
                AssetDatabase.CreateAsset(db, DefaultAssetPath);
                AssetDatabase.SaveAssets();
            }

            db.EnsureDefaultCategories();
            return db;
        }

        /// <summary>
        /// 根据 Id 获取角色工作区
        /// </summary>
        public ATWorkspaceDefinition GetWorkspaceById(string id)
        {
            return string.IsNullOrEmpty(id) ? null : Workspaces.FirstOrDefault(w =>
                string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public ATWorkspaceDefinition GetWorkspaceByAssetPath(string assetPath) =>
            TimelineAssetPaths.FindWorkspace(this, assetPath);

        public void EnsureDefaultCategories()
        {
            if (categories == null) categories = new List<string>();
            categories.Clear();
            categories.AddRange(FixedCategories);
        }

        public List<string> GetCategories()
        {
            return new List<string>(Categories);
        }

        public bool AddCategory(string name, out string errorMessage)
        {
            errorMessage = "工作区分类名称已固定为 Role, Monster, Common，不支持新增自定义分类。";
            return false;
        }

        public bool DeleteCategory(string name, out string errorMessage)
        {
            errorMessage = "预设分类为系统固定分类，不可删除！";
            return false;
        }

        public bool RenameCategory(string oldName, string newName, out string errorMessage)
        {
            errorMessage = "预设分类为系统固定分类，不可重命名！";
            return false;
        }

        public List<ATWorkspaceDefinition> GetWorkspacesByCategory(string category)
        {
            var list = new List<ATWorkspaceDefinition>();
            if (workspaces == null) return list;

            foreach (var ws in Workspaces)
            {
                if (string.Equals(ws.Category, category, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(ws);
                }
            }
            return list;
        }

        /// <summary>
        /// 校验工作区 ID 与 FolderName 的唯一性与合法性
        /// </summary>
        public bool ValidateWorkspace(string id, string folderName, string currentId, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(id))
            {
                errorMessage = "工作区 ID 不能为空。";
                return false;
            }

            if (!TimelineAssetPaths.IsValidRelativeFolder(folderName))
            {
                errorMessage = "工作区目录分组必须为有效的相对目录。";
                return false;
            }

            foreach (var ws in Workspaces)
            {
                if (!string.IsNullOrEmpty(currentId) && string.Equals(ws.Id, currentId, StringComparison.OrdinalIgnoreCase))
                {
                    continue; // 忽略自身
                }

                if (string.Equals(ws.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    errorMessage = $"已存在 ID 为 '{id}' 的工作区，请使用唯一 ID。";
                    return false;
                }

                if (string.Equals(ws.FolderName?.Trim('/'), folderName.Trim('/'), StringComparison.OrdinalIgnoreCase))
                {
                    errorMessage = $"已存在目录为 '{folderName}' 的工作区，避免目录冲突。";
                    return false;
                }
            }

            return true;
        }

        public bool AddWorkspace(ATWorkspaceDefinition definition, out string error) =>
            SaveWorkspace(definition, null, out error);

        public bool UpdateWorkspace(ATWorkspaceDefinition definition, ATWorkspaceDefinition baseline, out string error) =>
            SaveWorkspace(definition, baseline, out error);

        private bool SaveWorkspace(ATWorkspaceDefinition definition, ATWorkspaceDefinition baseline, out string error)
        {
            bool creating = baseline == null;
            var current = GetWorkspaceById(definition.Id);
            if (!creating && (current == null || !SameIdentity(current, baseline)))
            {
                error = "工作区已在其他面板修改，请重新选择该工作区后保存。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(definition.DisplayName) || !Categories.Contains(definition.Category))
            {
                error = "工作区名称和分类不能为空，分类须已登记。";
                return false;
            }
            if (!ValidateWorkspace(definition.Id, definition.FolderName, creating ? null : definition.Id, out error) ||
                !TimelineAssetPaths.ValidateDirectories(this, definition, out error))
                return false;

            try
            {
                if (creating || !SameIdentity(definition, baseline))
                    _catalog?.SaveIdentity(definition.ToSharedDefinition(), definition.Id, creating);
                var stored = FindLocal(definition.Id);
                if (stored != null) workspaces.Remove(stored);
                workspaces.Add(definition.Clone());
                EditorUtility.SetDirty(this);
                AssetDatabase.SaveAssetIfDirty(this);
                RefreshCatalog();
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public bool RemoveWorkspace(string id, out string error)
        {
            error = null;
            if (GetWorkspaceById(id) == null) return false;
            try
            {
                if (_catalog != null)
                    _catalog.SaveIdentity(null, id, false);
                else
                {
                    workspaces.RemoveAll(ws => string.Equals(ws.Id, id, StringComparison.OrdinalIgnoreCase));
                    EditorUtility.SetDirty(this);
                    AssetDatabase.SaveAssetIfDirty(this);
                    RefreshCatalog();
                }
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static bool SameIdentity(ATWorkspaceDefinition left, ATWorkspaceDefinition right) =>
            right != null && left.Category == right.Category && left.DisplayName == right.DisplayName &&
            left.FolderName == right.FolderName;

        /// <summary>
        /// 初始化默认工作区（包含项目现有的艾莲、安比、提尔锋、通用）
        /// 分类统一为 Role, Monster, Common
        /// </summary>
        public void EnsureDefaultWorkspaces()
        {
            if (workspaces == null) workspaces = new List<ATWorkspaceDefinition>();

            void TryAddDefault(string id, string category, string displayName, string folderName, string prefabPath)
            {
                if (workspaces.Exists(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase))) return;

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                workspaces.Add(new ATWorkspaceDefinition(id, category, displayName, folderName, prefab));
            }

            TryAddDefault("Role_Ellen", "Role", "艾莲 (Ellen)", "Role/Ellen", "Assets/Content/Unity/Prefab/Role/Ellen/Avatar_Female_Size02_Ellen.prefab");
            TryAddDefault("Role_Anby", "Role", "安比 (Anby)", "Role/Anby", "Assets/Content/Unity/Prefab/Role/Anbi/Anbi.prefab");
            TryAddDefault("Role_Unagi", "Role", "星见雅 (Unagi)", "Role/Unagi", "Assets/Content/Unity/Prefab/Role/Unagi/Unagi.prefab");
            TryAddDefault("Role_QingYi", "Role", "青衣 (QingYi)", "Role/QingYi", "Assets/Content/Unity/Prefab/Role/QingYi/QingYi.prefab");
            TryAddDefault("Monster_TyrfingInfested", "Monster", "侵蚀提尔锋 (TyrfingInfested)", "Monster/TyrfingInfested", "Assets/Content/Unity/Prefab/Monster/Monster_TyrfingInfested.prefab");
            TryAddDefault("Common_Shared", "Common", "通用模板 (Common)", "Common", null);
        }
    }
}
