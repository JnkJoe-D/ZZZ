using System;
using System.Collections.Generic;
using System.Linq;
using ATEditor;
using UnityEditor;
using UnityEngine;
namespace ActionSystem.Editor
{
    /// <summary>保留旧编辑器交互，资源/工作区来源由项目接入，不反向依赖旧角色配置。</summary>
    public static class ActionEditorSources
    {
        private sealed class WindowCache
        {
            public ActionTimeline Timeline;
            public List<RouteWindow> Windows;
        }

        private static readonly Dictionary<UnityEngine.Object, WindowCache> WindowCaches = new();
        private static Func<UnityEngine.Object, IEnumerable<RouteWindow>> _windowOptionsProvider;
        private static IActionWorkspaceSource _workspaceSource = new WorkbenchActionWorkspaceSource();

        /// <summary>编辑器数据源；项目可在初始化时替换，null 恢复工作台默认接入。</summary>
        public static IActionWorkspaceSource WorkspaceSource
        {
            get => _workspaceSource;
            set => _workspaceSource = value ?? new WorkbenchActionWorkspaceSource();
        }

        public static Func<UnityEngine.Object, IEnumerable<RouteWindow>> WindowOptionsProvider
        {
            get => _windowOptionsProvider;
            set
            {
                _windowOptionsProvider = value;
                WindowCaches.Clear();
            }
        }
        public static Action<ActionConfigAsset> OpenTransitionWorkbench { get; set; }

        static ActionEditorSources()
        {
            Undo.undoRedoPerformed += WindowCaches.Clear;
        }

        /// <summary>使下次绘制重新收集；同一宿主的所有窗口字段共用一次扫描。</summary>
        public static void InvalidateRouteWindows(UnityEngine.Object owner)
        {
            if (owner != null) WindowCaches.Remove(owner);
        }

        public static List<RouteWindow> GetRouteWindows(UnityEngine.Object owner)
        {
            if (owner == null) return new List<RouteWindow>();
            var timeline = owner is ActionConfigAsset currentAction ? currentAction.Timeline : null;
            if (WindowCaches.TryGetValue(owner, out var cached) && cached.Timeline == timeline)
                return cached.Windows;

            // 保存副本，时间轴编辑期间不让缓存条目和标签悄悄变化。
            var windows = CollectRouteWindows(owner).Select(window => window.Clone()).ToList();
            WindowCaches[owner] = new WindowCache { Timeline = timeline, Windows = windows };
            return windows;
        }

        private static IEnumerable<RouteWindow> CollectRouteWindows(UnityEngine.Object owner)
        {
            if (WindowOptionsProvider != null)
                return WindowOptionsProvider(owner)?.Where(w => w != null && w.IsValid).Distinct().ToList() ?? new();
            IEnumerable<ActionConfigAsset> actions;
            if (owner is ActionConfigAsset action) actions = new[] { action };
            else actions = AssetDatabase.FindAssets("t:ActionConfigAsset").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<ActionConfigAsset>).Where(a => a != null &&
                    (owner is not ActionRouteSetAsset set || a.RouteSets.Contains(set)));
            return actions.Where(a => a.Timeline != null).SelectMany(a => a.Timeline.AllTracks)
                .Where(track => track != null).SelectMany(track => track.clips).OfType<RouteWindowClip>()
                .Select(clip => clip.routewindow).Where(w => w != null && w.IsValid).Distinct().ToList();
        }
    }
}
