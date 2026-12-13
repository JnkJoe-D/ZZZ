using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Game.Editor.ActionConfig;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ATEditor.Editor
{
    /// <summary>供 Unity -executeMethod 调用。输入和结果都是 UTF-8 JSON。</summary>
    public static class TimelineAuthoringCommand
    {
        [Serializable]
        private sealed class Request
        {
            public string operation;
            public string workspaceId;
            public string timelineGuid;
            public string name;
            public string animationGuid;
            public string animationLocalId;
            public string clipId;
            public string windowType;
            public string windowTag;
            public string trackId;
            public float windowStart;
            public float windowDuration;
            public bool loop;
            public bool setLoop;
            public bool setSpeed;
            public float speed;
            public bool setDuration;
            public float duration;
            public bool apply;
        }

        [Serializable]
        private sealed class Result
        {
            public string error;
            public bool applied;
            public string windowLabel;
            public WorkspaceInfo[] workspaces;
            public TimelineInfo timeline;
            public TimelineAssetInfo[] assets;
        }

        [Serializable]
        private sealed class WorkspaceInfo
        {
            public string id, name, soDirectory, jsonDirectory, previewPrefab;
            public bool soOnly;
        }

        [Serializable]
        private sealed class TimelineAssetInfo
        {
            public string guid, path;
        }

        [Serializable]
        private sealed class TimelineInfo
        {
            public string guid, path, workspaceId;
            public float duration;
            public bool loop;
            public AnimationInfo[] animations;
            public RouteWindowInfo[] routeWindows;
        }

        [Serializable]
        private sealed class RouteWindowInfo
        {
            public string id, trackId, label;
            public float start, duration;
        }

        [Serializable]
        private sealed class AnimationInfo
        {
            public string id, name, animationGuid, animationLocalId;
            public bool master;
            public float start, duration, speed;
        }

        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            string requestPath = Argument(args, "-timelineRequest");
            string resultPath = Argument(args, "-timelineResult");
            var encoding = new UTF8Encoding(false, true);
            try
            {
                var request = JsonUtility.FromJson<Request>(File.ReadAllText(requestPath, encoding));
                if (request == null) throw new InvalidDataException("时间轴命令请求为空。");
                File.WriteAllText(resultPath, JsonUtility.ToJson(Execute(request), true), encoding);
            }
            catch (Exception error)
            {
                File.WriteAllText(resultPath, JsonUtility.ToJson(new Result { error = error.Message }, true), encoding);
                throw;
            }
        }

        private static string Argument(string[] args, string key)
        {
            int index = Array.IndexOf(args, key);
            if (index < 0 || index == args.Length - 1) throw new ArgumentException($"缺少参数 {key}。");
            return args[index + 1];
        }

        private static Result Execute(Request request)
        {
            var database = ATEditorWorkspaceDatabase.Instance;
            if (request.operation == "workspaces")
                return new Result { workspaces = database.Workspaces.Select(workspace => new WorkspaceInfo
                {
                    id = workspace.Id, name = workspace.DisplayName,
                    soDirectory = database.GetWorkspaceAssetDirectory(workspace),
                    jsonDirectory = database.GetWorkspaceJsonDirectory(workspace), soOnly = workspace.SaveSoOnly,
                    previewPrefab = AssetDatabase.GetAssetPath(workspace.PreviewPrefab)
                }).ToArray() };

            if (request.operation == "list")
                return new Result { assets = TimelineAuthoring.ListAssets(request.workspaceId).Select(path =>
                    new TimelineAssetInfo { guid = AssetDatabase.AssetPathToGUID(path), path = path }).ToArray() };

            if (request.operation == "create")
            {
                if (!request.apply) throw new ArgumentException("创建时间轴需要显式指定 apply: true。");
                string createdPath = TimelineAuthoring.CreateFromAnimation(request.workspaceId, request.name,
                    FindAnimation(request), request.loop);
                return new Result { applied = true,
                    timeline = Inspect(AssetDatabase.LoadAssetAtPath<ActionTimeline>(createdPath), createdPath) };
            }

            if (request.operation == "register-window")
            {
                if (!request.apply) throw new ArgumentException("登记窗口预设需要显式指定 apply: true。");
                var window = CreateWindowIdentity(request);
                return new Result { applied = ActionTagOptions.RegisterRouteWindow(window), windowLabel = window.EditorLabel };
            }

            string path = AssetDatabase.GUIDToAssetPath(request.timelineGuid);
            var source = AssetDatabase.LoadAssetAtPath<ActionTimeline>(path);
            if (source == null) throw new InvalidDataException($"找不到时间轴 GUID：{request.timelineGuid}");
            switch (request.operation)
            {
                case "inspect": return new Result { timeline = Inspect(source, path) };
                case "validate":
                    TimelineAuthoring.Validate(source);
                    return new Result { timeline = Inspect(source, path) };
                case "patch":
                case "add-window": return Patch(database, request, source, path);
                default: throw new ArgumentException($"未知时间轴操作：{request.operation}");
            }
        }

        private static UnityEngine.AnimationClip FindAnimation(Request request)
        {
            string path = AssetDatabase.GUIDToAssetPath(request.animationGuid);
            if (string.IsNullOrEmpty(path)) throw new InvalidDataException($"找不到动画 GUID：{request.animationGuid}");
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<UnityEngine.AnimationClip>();
            if (!string.IsNullOrEmpty(request.animationLocalId))
            {
                long requestedId = long.Parse(request.animationLocalId, CultureInfo.InvariantCulture);
                clips = clips.Where(clip => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out _, out long id) && id == requestedId);
            }
            var matches = clips.ToArray();
            if (matches.Length != 1) throw new InvalidDataException($"动画匹配数为 {matches.Length}，请提供唯一的 animationLocalId。");
            return matches[0];
        }

        private static Result Patch(ATEditorWorkspaceDatabase database, Request request, ActionTimeline source, string path)
        {
            var workspace = database.GetWorkspaceByAssetPath(path) ?? throw new InvalidDataException($"时间轴未纳入工作区：{path}");
            if (!string.IsNullOrEmpty(request.workspaceId) &&
                !string.Equals(workspace.Id, request.workspaceId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"时间轴归属 {workspace.Id}，与请求的工作区不一致。");
            bool addWindow = request.operation == "add-window";
            if (!addWindow && !request.setDuration && !request.setSpeed && !request.setLoop)
                throw new ArgumentException("请选择需要修改的字段。");
            var draft = Object.Instantiate(source);
            draft.name = source.name;
            try
            {
                if (addWindow) AddWindow(draft, request);
                else PatchAnimation(draft, request);

                draft.RecalculateDuration();
                TimelineAuthoring.Validate(draft);
                if (request.apply) TimelineAuthoring.Save(draft, workspace, path);
                return new Result { applied = request.apply, timeline = Inspect(draft, path) };
            }
            finally { Object.DestroyImmediate(draft); }
        }

        private static void PatchAnimation(ActionTimeline draft, Request request)
        {
            if (request.setLoop) draft.isLoop = request.loop;
            if (!request.setDuration && !request.setSpeed) return;
            var clips = draft.AllTracks.OfType<AnimationTrack>().SelectMany(track => track.clips)
                .OfType<AnimationClip>().Where(clip => clip.clipId == request.clipId).ToArray();
            if (clips.Length != 1) throw new InvalidDataException("请提供唯一的动画片段 clipId。");
            if (request.setDuration) clips[0].Duration = Positive(request.duration, nameof(request.duration));
            if (request.setSpeed) clips[0].playbackSpeed = Positive(request.speed, nameof(request.speed));
        }

        private static RouteWindow CreateWindowIdentity(Request request)
        {
            RouteWindow window = request.windowType switch
            {
                "Buffer" => new BufferRouteWindow(),
                "Execute" => new ExecuteRouteWindow(),
                "Auto" => new AutoRouteWindow(),
                _ => throw new ArgumentException("windowType 必须为 Buffer、Execute 或 Auto。")
            };
            window.Tag = request.windowTag;
            return window;
        }

        private static void AddWindow(ActionTimeline timeline, Request request)
        {
            var identity = CreateWindowIdentity(request);
            var preset = ActionTagOptions.FindMatchingWindow(identity) ??
                throw new InvalidDataException($"请先在 ActionTagConfig 登记 {identity.EditorLabel}。");
            if (!float.IsFinite(request.windowStart) || request.windowStart < 0f)
                throw new ArgumentOutOfRangeException(nameof(request.windowStart), "窗口起点必须是非负有限值。");
            float duration = Positive(request.windowDuration, nameof(request.windowDuration));
            if (!float.IsFinite(request.windowStart + duration))
                throw new ArgumentOutOfRangeException(nameof(request.windowDuration), "窗口结束时间必须是有限值。");

            var tracks = timeline.Groups.Where(group => group != null && group.isEnabled)
                .SelectMany(group => group.tracks).OfType<RouteWindowTrack>()
                .Where(track => track.isEnabled && !track.isMuted &&
                    (string.IsNullOrEmpty(request.trackId) || track.trackId == request.trackId)).ToArray();
            if (tracks.Length > 1 || (tracks.Length == 0 && !string.IsNullOrEmpty(request.trackId)))
                throw new InvalidDataException("请提供唯一且启用的路由窗口轨道 trackId。");
            var target = tracks.SingleOrDefault() ?? timeline.AddGroup("路由窗口").AddTrack<RouteWindowTrack>();
            if (target.clips.OfType<RouteWindowClip>().Any(clip => clip.routewindow?.Matches(preset) == true &&
                clip.StartTime == request.windowStart && clip.Duration == duration))
                throw new InvalidDataException("该轨道上已存在相同类型、标签和时段的路由窗口。");
            target.clips.Add(new RouteWindowClip
            {
                StartTime = request.windowStart, Duration = duration, routewindow = preset.Clone()
            });
        }

        private static float Positive(float value, string field) => float.IsFinite(value) && value > 0 ? value :
            throw new ArgumentOutOfRangeException(field, "必须是大于零的有限数值。");

        private static TimelineInfo Inspect(ActionTimeline timeline, string path)
        {
            var database = ATEditorWorkspaceDatabase.Instance;
            return new TimelineInfo
            {
                guid = AssetDatabase.AssetPathToGUID(path), path = path,
                workspaceId = database.GetWorkspaceByAssetPath(path)?.Id, loop = timeline.isLoop,
                duration = timeline.Duration,
                routeWindows = timeline.AllTracks.OfType<RouteWindowTrack>().SelectMany(track => track.clips
                    .OfType<RouteWindowClip>().Select(clip => new RouteWindowInfo
                    {
                        id = clip.clipId, trackId = track.trackId, label = clip.routewindow?.EditorLabel,
                        start = clip.StartTime, duration = clip.Duration
                    })).ToArray(),
                animations = timeline.AllTracks.OfType<AnimationTrack>().SelectMany(track => track.clips.OfType<AnimationClip>()
                    .Select(clip =>
                    {
                        string guid = null;
                        long id = 0;
                        if (clip.animationClip != null)
                            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip.animationClip, out guid, out id);
                        return new AnimationInfo { id = clip.clipId, name = clip.animationClip != null ? clip.animationClip.name : null,
                            animationGuid = guid, animationLocalId = id.ToString(CultureInfo.InvariantCulture),
                            master = track.isMasterTrack, start = clip.StartTime, duration = clip.Duration, speed = clip.playbackSpeed };
                    })).ToArray()
            };
        }
    }
}
