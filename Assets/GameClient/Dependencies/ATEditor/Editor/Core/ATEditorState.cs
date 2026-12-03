using System;
using System.Collections.Generic;
using UnityEngine;

namespace ATEditor.Editor
{
    /// <summary>
    /// 技能编辑器全局 UI 状态
    /// </summary>
    public class ATEditorState
    {
        // 核心数据引用
        public ActionTimeline currentTimeline;
        public string currentFilePath; // 当前编辑皀JSON 文件路径
        
        // 性能缓存：通过 ID 快速索引轨遀
        private Dictionary<string, TrackBase> trackCache = new Dictionary<string, TrackBase>();
        
        /// <summary>
        /// 全量重建轨道缓存映射（遍历 groups -> tracks）
        /// </summary>
        public void RebuildTrackCache()
        {
            trackCache.Clear();
            if (currentTimeline == null) return;
            foreach (var track in currentTimeline.AllTracks)
            {
                AddTrackToCache(track);
            }
        }

        /// <summary>
        /// 增量添加轨道到缓孀
        /// </summary>
        public void AddTrackToCache(TrackBase track)
        {
            if (track == null || string.IsNullOrEmpty(track.trackId)) return;
            trackCache[track.trackId] = track;
        }

        /// <summary>
        /// 增量从缓存移除轨遀
        /// </summary>
        public void RemoveTrackFromCache(string trackId)
        {
            if (string.IsNullOrEmpty(trackId)) return;
            trackCache.Remove(trackId);
        }

        /// <summary>
        /// 极速获取轨道（O(1) 复杂度）
        /// </summary>
        public TrackBase GetTrackById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (trackCache.TryGetValue(id, out TrackBase track)) return track;
            return null;
        }

        // 视口状态
        public float zoom = 100f;
        public float scrollOffset = 0f;
        public float verticalScrollOffset = 0f; // 垂直滚动支持预留
        public float timeIndicator = 0f;

        // 时间指示器状态
        //UI层标志，仅UI层可依赖
        public bool isPreviewing = false; // 是否处于鼠标拖拽时间线操作中
        public bool isStopped = true;    // 是否处于停止状态（彀0 且隐藏指示器＀

        /// <summary>
        /// 是否应该显示时间指示器（红线＀
        /// 规则：拖拽预览中或非停止状态时显示
        /// </summary>
        public bool ShouldShowIndicator => isPreviewing || !isStopped;

        private const string PREF_PREVIEW_SPEED = "SkillEditor_PreviewSpeed";
        private const string PREF_SNAP_ENABLED = "SkillEditor_SnapEnabled";
        private const string PREF_FRAME_RATE = "SkillEditor_FrameRate";
        private const string PREF_TIME_STEP_MODE = "SkillEditor_TimeStepMode";
        private const string PREF_ACTIVE_WORKSPACE_ID = "ATEditor_ActiveWorkspaceId";
        private const string PREF_DEFAULT_JSON_DIR = "SkillEditor_DefaultJsonDir";
        private const string PREF_DEFAULT_ASSET_DIR = "SkillEditor_DefaultAssetDir";
        
        public string DefaultJsonDirectory
        {
            get
            {
                var db = ATEditorWorkspaceDatabase.Instance;
                if (db != null && !string.IsNullOrEmpty(db.JsonRootDirectory))
                {
                    return db.JsonRootDirectory;
                }
                return UnityEditor.EditorPrefs.GetString(PREF_DEFAULT_JSON_DIR, "Assets/Content/Unity/Serializations/JSON/ActionTimelines");
            }
            set
            {
                UnityEditor.EditorPrefs.SetString(PREF_DEFAULT_JSON_DIR, value);
                var db = ATEditorWorkspaceDatabase.Instance;
                if (db != null) db.JsonRootDirectory = value;
            }
        }

        public string DefaultAssetDirectory
        {
            get
            {
                var db = ATEditorWorkspaceDatabase.Instance;
                if (db != null && !string.IsNullOrEmpty(db.SoRootDirectory))
                {
                    return db.SoRootDirectory;
                }
                return UnityEditor.EditorPrefs.GetString(PREF_DEFAULT_ASSET_DIR, "Assets/Content/Unity/Serializations/ScriptableObjects/ActionTimelines");
            }
            set
            {
                UnityEditor.EditorPrefs.SetString(PREF_DEFAULT_ASSET_DIR, value);
                var db = ATEditorWorkspaceDatabase.Instance;
                if (db != null) db.SoRootDirectory = value;
            }
        }

        public string ActiveWorkspaceId
        {
            get => UnityEditor.EditorPrefs.GetString(PREF_ACTIVE_WORKSPACE_ID, "Role_Ellen");
            set => UnityEditor.EditorPrefs.SetString(PREF_ACTIVE_WORKSPACE_ID, value);
        }

        public ATWorkspaceDefinition ActiveWorkspace
        {
            get
            {
                var db = ATEditorWorkspaceDatabase.Instance;
                var ws = db.GetWorkspaceById(ActiveWorkspaceId);
                if (ws == null && db.Workspaces.Count > 0)
                {
                    ws = db.Workspaces[0];
                    ActiveWorkspaceId = ws.Id;
                }
                return ws;
            }
        }

        public string GetActiveWorkspaceAssetDirectory()
        {
            string root = DefaultAssetDirectory;
            var ws = ActiveWorkspace;
            if (ws != null && !string.IsNullOrEmpty(ws.FolderName))
            {
                return ResolveDirectoryWithLegacyFallback(root, ws.FolderName);
            }
            return root;
        }

        public string GetActiveWorkspaceJsonDirectory()
        {
            string root = DefaultJsonDirectory;
            var ws = ActiveWorkspace;
            if (ws != null && !string.IsNullOrEmpty(ws.FolderName))
            {
                return ResolveDirectoryWithLegacyFallback(root, ws.FolderName);
            }
            return root;
        }

        private static string ResolveDirectoryWithLegacyFallback(string root, string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return root;
            string standard = System.IO.Path.Combine(root, folderName).Replace("\\", "/");
            if (System.IO.Directory.Exists(standard)) return standard;

            // 保护现有资产：若物理目录尚为 Player/{Char}，自动兼容返回现有目录
            if (folderName.StartsWith("Role/", StringComparison.OrdinalIgnoreCase))
            {
                string legacy = System.IO.Path.Combine(root, "Player" + folderName.Substring(4)).Replace("\\", "/");
                if (System.IO.Directory.Exists(legacy)) return legacy;
            }
            else if (folderName.StartsWith("Player/", StringComparison.OrdinalIgnoreCase))
            {
                string modern = System.IO.Path.Combine(root, "Role" + folderName.Substring(6)).Replace("\\", "/");
                if (System.IO.Directory.Exists(modern)) return modern;
            }

            return standard;
        }

        public string Language
        {
            get => Lan.CurrentLanguage;
            set => Lan.SetLanguage(value);
        }
        public float previewSpeedMultiplier
        {
            get => UnityEditor.EditorPrefs.GetFloat(PREF_PREVIEW_SPEED, 1f);
            set => UnityEditor.EditorPrefs.SetFloat(PREF_PREVIEW_SPEED, value);
        }
        public bool snapEnabled
        {
            get => UnityEditor.EditorPrefs.GetBool(PREF_SNAP_ENABLED, true);
            set => UnityEditor.EditorPrefs.SetBool(PREF_SNAP_ENABLED, value);
        }

        public float snapThreshold = 10f;
        
        // 精度与帧控制 (使用 EditorPrefs 持久匀
        public int frameRate
        {
            get => UnityEditor.EditorPrefs.GetInt(PREF_FRAME_RATE, 30);
            set => UnityEditor.EditorPrefs.SetInt(PREF_FRAME_RATE, value);
        }

        public TimeStepMode timeStepMode
        {
            get => (TimeStepMode)UnityEditor.EditorPrefs.GetInt(PREF_TIME_STEP_MODE, (int)TimeStepMode.Variable);
            set => UnityEditor.EditorPrefs.SetInt(PREF_TIME_STEP_MODE, (int)value);
        }

        // 帧吸附现在由 TimeStepMode 自动控制
        public bool useFrameSnap
        {
            get => timeStepMode == TimeStepMode.Fixed;
        }

        public float SnapInterval
        {
            get
            {
                if (useFrameSnap && frameRate > 0)
                {
                    return 1.0f / frameRate;
                }
                return -1f; // 表示使用动态网栀
            }
        }

        // 预览角色
        public GameObject previewTarget;
        public GameObject initialAutoPreviewTarget; // 记录打开时自动创建或寻找的默认目标
        public bool hasPreviewOriginPose;
        public GameObject previewOriginTarget;
        public Vector3 previewOriginPos;
        public Quaternion previewOriginRot = Quaternion.identity;
        public bool hasPreviewTrackBasePose;
        public Vector3 previewTrackBasePos;
        public Quaternion previewTrackBaseRot = Quaternion.identity;

        /// <summary>
        /// 绑定的预览播放器实例（由 Window 注入，供 Drawer 获取上下文）
        /// </summary>
        public ActionRunner previewRunner;

        /// <summary>
        /// 获取当前皀ProcessContext（用亀Drawer 请求底层服务＀
        /// </summary>
        public ProcessContext PreviewContext => previewRunner?.Context;

        // 选中项状态
        public Group selectedGroup;
        public TrackBase selectedTrack;
        public List<ClipBase> selectedClips = new List<ClipBase>();
        public bool isTimelineSelected = false; // 是否选中了整一Timeline 对象
        
        /// <summary>
        /// 获取当前主选中的片段（多选中的最后一个或单选的那一个）
        /// </summary>
        public ClipBase SelectedClip => selectedClips.Count > 0 ? selectedClips[selectedClips.Count - 1] : null;

        // 复制粘贴
        public struct CopiedClipData
        {
            public ClipBase clip;
            public string sourceTrackId;
            public int sourceTrackIndex; // 用于维持相对轨道层级
        }

        public List<CopiedClipData> copiedClipsData = new List<CopiedClipData>();
        
        // 保留旧的单项引用以维护兼容怀
        public ClipBase copiedClip => copiedClipsData.Count > 0 ? copiedClipsData[0].clip : null;
        public TrackBase copiedTrack;   // 复制时的轨道（对单选仍有效＀
        public Group copiedGroup;       // 复制的分绀
        public List<TrackBase> copiedTracksForGroup = new List<TrackBase>(); // 分组内的轨道拷贝
        
        // 粘贴锚点（跨视图共享＀
        public TrackBase pasteTargetTrack; 
        public float pasteTargetTime;
        
        /// <summary>
        /// 重置为默认视图状态
        /// </summary>
        public void ResetView()
        {
            zoom = 100f;
            scrollOffset = 0f;
            verticalScrollOffset = 0f;
        }

        /// <summary>
        /// 计算整个 Timeline 的纯内容高度（遍历 groups -> tracks，不含底部留白垫片）
        /// </summary>
        public float CalculateContentHeight()
        {
            if (currentTimeline == null) return 0;
            
            float totalHeight = ATEditorStyles.TIME_RULER_HEIGHT;
            
            if (currentTimeline.Groups != null)
            {
                for (int i = 0; i < currentTimeline.Groups.Count; i++)
                {
                    var group = currentTimeline.Groups[i];
                    totalHeight += ATEditorStyles.GROUP_HEIGHT;
                    
                    if (!group.isCollapsed && group.tracks != null)
                    {
                        totalHeight += group.tracks.Count * ATEditorStyles.TRACK_HEIGHT;
                    }
                }
            }
            
            return totalHeight;
        }

        /// <summary>
        /// 计算整个 Timeline 的总显示与滚动高度（包含底部留白垫片）
        /// </summary>
        public float CalculateTotalHeight()
        {
            float contentHeight = CalculateContentHeight();
            if (contentHeight <= 0) return 0;
            return contentHeight + ATEditorStyles.LIST_FOOTER_SPACING;
        }

        /// <summary>
        /// 清除所有选中顀
        /// </summary>
        public void ClearSelection()
        {
            selectedGroup = null;
            selectedTrack = null;
            selectedClips.Clear();
            isTimelineSelected = false;
        }

        /// <summary>
        /// 根据片段查找所属轨道（遍历 groups -> tracks）
        /// </summary>
        public TrackBase GetTrackByClip(ClipBase clip)
        {
            if (currentTimeline == null || clip == null) return null;
            foreach (var track in currentTimeline.AllTracks)
            {
                if (track.clips.Contains(clip)) return track;
            }
            return null;
        }
    }
}
