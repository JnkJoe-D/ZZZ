using System;
using System.IO;
using System.Linq;
using Game.Editor.ActionConfig;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ATEditor.Editor
{
    /// <summary>界面和批处理共用的时间轴制作入口。</summary>
    public static class TimelineAuthoring
    {
        internal static void SetInitialMasterTrack(ActionTimeline timeline, TrackBase track)
        {
            if (track is AnimationTrack animation && !timeline.AllTracks.OfType<AnimationTrack>().Any())
                animation.isMasterTrack = true;
        }

        internal static string CinematicError(CameraAnimationClip clip)
        {
            if (clip.cameraPrefab == null) return "请选择演出预制体。";
            var source = clip.cameraPrefab.GetComponent<ICinematicSource>();
            if (source == null) return "预制体根节点缺少镜头演出组件。";
            if (source.ValidationError is string error) return error;
            if (source.Timeline == null) return "演出预制体没有绑定 Timeline。";
            if (clip.Duration > source.Timeline.duration + 0.0001)
                return "片段超过演出 Timeline 的时长。";
            return null;
        }

        public static void Validate(ActionTimeline timeline)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            var enabledTracks = timeline.Groups.Where(group => group != null && group.isEnabled)
                .SelectMany(group => group.tracks).Where(track => track != null && track.isEnabled && !track.isMuted).ToArray();
            var animationTracks = enabledTracks.OfType<AnimationTrack>()
                .Where(track => track.clips.Any(clip => clip != null && clip.isEnabled)).ToArray();
            if (animationTracks.Length > 0 && animationTracks.Count(track => track.isMasterTrack) != 1)
                throw new InvalidDataException($"时间轴 {timeline.name} 的启用动画片段需要一个有效的主动画轨道。");

            float previousEnd = 0f;
            foreach (var shot in enabledTracks.OfType<CameraTrack>().SelectMany(track => track.clips)
                         .OfType<CameraAnimationClip>().Where(clip => clip.isEnabled).OrderBy(clip => clip.StartTime))
            {
                var error = shot.StartTime < previousEnd ? "镜头演出片段不能重叠。" : CinematicError(shot);
                if (error != null)
                    throw new InvalidDataException($"时间轴 {timeline.name} 在 {shot.StartTime:0.###} 秒的镜头演出无效。{error}");
                previousEnd = shot.EndTime;
            }

            var windows = enabledTracks.OfType<RouteWindowTrack>().SelectMany(track => track.clips)
                .OfType<RouteWindowClip>().Where(clip => clip.isEnabled);
            foreach (var clip in windows)
            {
                if (clip.routewindow == null || string.IsNullOrWhiteSpace(clip.routewindow.Tag))
                    throw new InvalidDataException($"时间轴 {timeline.name} 在 {clip.StartTime:0.###} 秒的路由窗口未选择预设。");
                if (ActionTagOptions.FindMatchingWindow(clip.routewindow) == null)
                    throw new InvalidDataException($"时间轴 {timeline.name} 使用的 {clip.routewindow.EditorLabel} 未在 ActionTagConfig 登记。");
            }
        }

        public static string[] ListAssets(string workspaceId)
        {
            var database = ATEditorWorkspaceDatabase.Instance;
            var workspace = database.GetWorkspaceById(workspaceId) ??
                throw new InvalidOperationException($"未知工作区：{workspaceId}");
            string directory = database.GetWorkspaceAssetDirectory(workspace);
            if (!AssetDatabase.IsValidFolder(directory)) return Array.Empty<string>();
            return AssetDatabase.FindAssets("t:ActionTimeline", new[] { directory })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => database.GetWorkspaceByAssetPath(path)?.Id == workspace.Id)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static void ExportJson(ActionTimeline timeline, string path)
        {
            Validate(timeline);
            WriteJson(timeline, path);
        }

        private static void WriteJson(ActionTimeline timeline, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            SerializationUtility.ExportToJson(timeline, path);
            if (TimelineAssetPaths.TryProjectPath(path, out var assetPath)) AssetDatabase.ImportAsset(assetPath);
        }

        public static string CreateFromAnimation(string workspaceId, string name, UnityEngine.AnimationClip animation, bool loop)
        {
            var workspace = ATEditorWorkspaceDatabase.Instance.GetWorkspaceById(workspaceId) ??
                throw new InvalidOperationException($"未知工作区：{workspaceId}");
            if (string.IsNullOrWhiteSpace(name) || !TimelineAssetPaths.IsValidRelativeFolder(name) ||
                name.IndexOfAny(new[] { '/', '\\' }) >= 0)
                throw new ArgumentException("请输入有效且不含目录的时间轴名称。", nameof(name));
            if (animation == null || animation.length <= 0 || !AssetDatabase.Contains(animation))
                throw new ArgumentException("请选择项目中时长大于零的动画片段。", nameof(animation));

            var timeline = ScriptableObject.CreateInstance<ActionTimeline>();
            try
            {
                timeline.name = name;
                timeline.isLoop = loop;
                var track = new AnimationTrack();
                SetInitialMasterTrack(timeline, track);
                timeline.AddGroup("动画").tracks.Add(track);
                track.clips.Add(new AnimationClip { animationClip = animation, StartTime = 0f, Duration = animation.length });
                timeline.RecalculateDuration();
                return Save(timeline, workspace, null, null, create: true).So;
            }
            finally { Object.DestroyImmediate(timeline); }
        }

        internal static (string So, string Json) Save(ActionTimeline timeline, ATWorkspaceDefinition workspace,
            string path, bool? exportJson = null, bool create = false)
        {
            Validate(timeline);
            var database = ATEditorWorkspaceDatabase.Instance;
            var pair = TimelineAssetPaths.Pair(database, workspace, path, timeline.name);
            bool withJson = exportJson ?? (workspace?.SaveSoOnly != true);
            if (!TimelineAssetPaths.TryProjectPath(pair.So, out var so) || !so.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new IOException($"无效的时间轴目标：{pair.So}");
            var existing = AssetDatabase.LoadMainAssetAtPath(so);
            if (existing != null && (create || existing is not ActionTimeline) || existing == null && File.Exists(so))
                throw new IOException($"时间轴目标已被占用：{so}");
            if (create && withJson && File.Exists(pair.Json)) throw new IOException($"JSON 目标已被占用：{pair.Json}");
            TimelineAssetPaths.EnsureAssetFolder(Path.GetDirectoryName(so));
            if (withJson) WriteJson(timeline, pair.Json);
            SerializationUtility.ExportToSO(timeline, so);
            return (so, withJson ? pair.Json : null);
        }
    }
}
