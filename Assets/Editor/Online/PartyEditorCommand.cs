using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ActionSystem;
using ActionSystem.Editor;
using SimpleJSON;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Online
{
    /// <summary>编辑器主线程 JSON 入口。服务生命周期操作完成后才发出回调。</summary>
    public static class PartyEditorCommand
    {
        [Serializable]
        private sealed class Request
        {
            public string operation, ownerGuid, folder, query, expectedHash, directory, workspaceId;
            public bool apply, allowShared, onlyMismatch;
            public string[] timelineGuids;
            public Change[] changes;
        }

        [Serializable]
        private sealed class Change
        {
            public int number;
            // 用字符串区分明确填写的 0 和遗漏的值。
            public string before, after;
        }

        private static readonly UTF8Encoding Utf8 = new(false, true);

        // 批处理不要加 -quit，服务器操作可能跨多次 EditorApplication.update。
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("已打开的编辑器请使用 Execute。");
            var args = Environment.GetCommandLineArgs();
            string Argument(string key)
            {
                int i = Array.IndexOf(args, key);
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("缺少参数 " + key);
                return Path.GetFullPath(args[i + 1]);
            }
            string result = Argument("-partyResult");
            string input = Argument("-partyRequest");
            if (string.Equals(input, result, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(result), ".json", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("结果必须使用独立的 JSON 文件。");
            if (args.Any(arg => string.Equals(arg, "-quit", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("此命令由完成回调退出，请移除 -quit。");
            Directory.CreateDirectory(Path.GetDirectoryName(result));
            if (File.Exists(result)) throw new IOException("结果文件已存在，请指定本次独立的结果路径。");
            void Finish(string json, bool ok)
            {
                try
                {
                    File.WriteAllText(result, json, Utf8);
                    EditorApplication.Exit(ok ? 0 : 1);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    EditorApplication.Exit(1);
                }
            }
            string body;
            try { body = File.ReadAllText(input, Utf8); }
            catch (Exception e) { Finish(Error(e.Message), false); return; }
            Execute(body, Finish);
        }

        private static string Error(string message) =>
            new JSONObject { ["ok"] = false, ["error"] = message }.ToString();

        public static void Execute(string json, Action<string, bool> completed)
        {
            if (completed == null) throw new ArgumentNullException(nameof(completed));
            var output = new JSONObject { ["ok"] = true, ["applied"] = false };
            bool returned = false;
            void Done(string error = null)
            {
                if (returned) return;
                returned = true;
                completed(error == null ? output.ToString() : Error(error), error == null);
            }

            try
            {
                var request = JsonUtility.FromJson<Request>(json) ?? throw new ArgumentException("请求为空。");
                if (string.IsNullOrWhiteSpace(request.operation)) throw new ArgumentException("缺少 operation。");
                output["operation"] = request.operation;
                if (request.apply && (EditorApplication.isPlayingOrWillChangePlaymode ||
                    EditorApplication.isCompiling || EditorApplication.isUpdating || LocalServerService.Pending != null))
                    throw new InvalidOperationException("请等待编辑器处于空闲编辑模式，且本机服务器管理操作已经结束。");
                switch (request.operation)
                {
                    case "routes.list":
                    case "routes.patch":
                        Routes(request, output);
                        break;
                    case "sync.status":
                    case "sync.directory":
                    case "sync.graph":
                    case "sync.timelines":
                    case "sync.workspace":
                    case "sync.all":
                        Sync(request, output);
                        break;
                    case "server.status":
                    case "server.start":
                    case "server.stop":
                    case "server.restart":
                        Server(request, output, Done);
                        return;
                    default:
                        throw new ArgumentException("未知操作 " + request.operation);
                }
                Done();
            }
            catch (Exception e)
            {
                if (returned) throw;
                Done(e.Message);
            }
        }

        private static string GuidOf(UnityEngine.Object asset) =>
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        private static string FileHash(string path) =>
            File.Exists(path) ? WorldActionExporter.Hash(File.ReadAllBytes(path)) : "";

        private static void Routes(Request request, JSONObject output)
        {
            bool patch = request.operation == "routes.patch";
            var assets = new List<ScriptableObject>();
            var users = new Dictionary<ActionRouteSetAsset, List<ActionConfigAsset>>();
            RoutePriorityService.Scan(assets, users);
            ScriptableObject owner = null;
            if (!string.IsNullOrEmpty(request.ownerGuid))
                owner = assets.SingleOrDefault(asset => GuidOf(asset) == request.ownerGuid)
                    ?? throw new ArgumentException("未找到指定动作或路由集。");
            if (patch && !owner) throw new ArgumentException("写入需要实际来源 ownerGuid。");
            if (!string.IsNullOrEmpty(request.folder))
            {
                if (owner || !AssetDatabase.IsValidFolder(request.folder))
                    throw new ArgumentException("请单独指定有效的 Assets 目录或 ownerGuid。");
                assets.RemoveAll(asset => !AssetDatabase.GetAssetPath(asset)
                    .StartsWith(request.folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));
            }

            var rows = new List<RoutePriorityService.Row>();
            RoutePriorityService.BuildRows(assets, owner, !owner, true, rows);
            var sources = new JSONObject();
            var entries = new JSONArray();
            output["sources"] = sources;
            output["rows"] = entries;
            var seen = new HashSet<ScriptableObject>();
            foreach (var row in rows)
            {
                if (patch && row.Owner != owner) continue;
                if (!patch && (request.onlyMismatch && !row.Mismatch ||
                    row.Search.IndexOf(request.query ?? "", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                string id = GuidOf(row.Owner);
                if (seen.Add(row.Owner))
                {
                    string path = AssetDatabase.GetAssetPath(row.Owner);
                    var references = new JSONArray();
                    if (row.Owner is ActionRouteSetAsset set && users.TryGetValue(set, out var actions))
                        foreach (var action in actions) references.Add(GuidOf(action));
                    sources[id] = new JSONObject
                    {
                        ["path"] = path, ["hash"] = FileHash(path), ["dirty"] = EditorUtility.IsDirty(row.Owner),
                        ["shared"] = row.Owner is ActionRouteSetAsset, ["users"] = references
                    };
                }
                entries.Add(new JSONObject
                {
                    ["ownerGuid"] = id, ["number"] = row.Index + 1, ["priority"] = row.Route.Priority,
                    ["timing"] = row.Route.ArbitrationTiming.ToString(), ["window"] = row.Window,
                    ["input"] = row.Input, ["target"] = row.Target, ["mismatch"] = row.Mismatch
                });
            }
            if (!patch) return;
            string sourcePath = AssetDatabase.GetAssetPath(owner);
            if (EditorUtility.IsDirty(owner) || UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(owner))
                throw new InvalidOperationException("来源存在未保存修改或丢失的托管引用，不能写入。");
            if (string.IsNullOrEmpty(request.expectedHash) ||
                !string.Equals(FileHash(sourcePath), request.expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("来源哈希缺失或过期，请重新读取路由。");
            if (request.changes == null || request.changes.Length == 0)
                throw new ArgumentException("缺少 changes。");
            var staged = new Dictionary<RoutePriorityService.Row, int>();
            var diff = new JSONArray();
            foreach (var change in request.changes)
            {
                var row = rows.SingleOrDefault(r => r.Owner == owner && r.Index + 1 == change.number);
                if (row == null || staged.ContainsKey(row) || !int.TryParse(change.before, out int before) ||
                    !int.TryParse(change.after, out int after) || before != row.Route.Priority)
                    throw new InvalidOperationException($"路由 #{change.number} 不存在、重复、旧值不符或优先级无效。");
                staged.Add(row, after);
                diff.Add(new JSONObject { ["number"] = change.number, ["before"] = before, ["after"] = after });
            }
            output["changes"] = diff;
            if (!request.apply || staged.All(pair => pair.Key.Route.Priority == pair.Value)) return;
            if (owner is ActionRouteSetAsset && !request.allowShared)
                throw new InvalidOperationException("修改路由集会影响所有引用动作，请确认后指定 allowShared。");
            foreach (var pair in staged) RoutePriorityService.SetPriority(pair.Key, pair.Value);
            AssetDatabase.SaveAssetIfDirty(owner);
            if (EditorUtility.IsDirty(owner)) throw new IOException("来源未保存，请检查写入权限。");
            output["newHash"] = FileHash(sourcePath);
            output["applied"] = true;
        }

        private static void GraphStatus(JSONObject output)
        {
            string root = PartySyncSettings.DirectoryPath;
            string client = FileHash(PartySyncSettings.ClientGraph);
            string server = FileHash(Path.Combine(root, PartySyncSettings.GraphFile));
            output["directory"] = root;
            output["clientHash"] = client;
            output["serverHash"] = server;
            output["sameFiles"] = client.Length > 0 && client == server;
        }

        private static void Sync(Request request, JSONObject output)
        {
            if (request.operation == "sync.directory")
            {
                if (string.IsNullOrWhiteSpace(request.directory))
                    throw new ArgumentException("请指定 directory 或使用 @default 恢复默认。");
                string path = request.directory == "@default" ? "" : request.directory;
                output["proposed"] = PartySyncSettings.Resolve(path);
                if (request.apply)
                {
                    PartySyncSettings.Setting = path;
                    output["applied"] = true;
                }
                GraphStatus(output);
                return;
            }
            GraphStatus(output);
            if (request.operation == "sync.status")
            {
                var workspaces = new JSONArray();
                foreach (var item in PartySyncBridge.Workspaces())
                    workspaces.Add(new JSONObject { ["id"] = item.id, ["name"] = item.name });
                output["workspaces"] = workspaces;
                return;
            }
            if (!string.IsNullOrEmpty(request.directory))
                throw new ArgumentException("发布使用共享路径，请用 sync.directory 单独设置。");
            PartySyncBridge.EnsureReady();
            string[] paths = null;
            switch (request.operation)
            {
                case "sync.timelines":
                    if (request.timelineGuids == null || request.timelineGuids.Length == 0)
                        throw new ArgumentException("请指定 timelineGuids。");
                    paths = PartySyncBridge.ResolveTimelines(request.timelineGuids);
                    break;
                case "sync.workspace":
                    paths = PartySyncBridge.WorkspacePaths(request.workspaceId);
                    break;
                case "sync.all":
                    paths = PartySyncBridge.AllPaths();
                    break;
            }
            if (paths != null)
            {
                if (paths.Length == 0) throw new InvalidOperationException("没有可同步的时间轴。");
                var targets = new JSONArray();
                foreach (string path in paths) targets.Add(PartySyncBridge.OutputFor(path));
                output["requestedCopies"] = targets;
            }
            if (!request.apply)
            {
                output["report"] = WorldActionGraphExporter.PublishGraph((bytes, refs) =>
                {
                    output["proposedHash"] = WorldActionExporter.Hash(bytes);
                    output["timelineCount"] = refs.Count;
                }, preview: true);
                return;
            }
            output["report"] = PartySyncBridge.Run(paths, request.operation == "sync.all");
            output["applied"] = true;
            GraphStatus(output);
            if (!output["sameFiles"].AsBool) throw new IOException("同步完成后两端文件校验不一致。");
        }

        private static void Server(Request request, JSONObject output, Action<string> done)
        {
            bool stop = request.operation == "server.stop";
            bool restart = request.operation == "server.restart";
            bool status = request.operation == "server.status";
            bool live = LocalServerService.ReadState()?.Alive == true;
            bool change = restart || (!status && (stop ? live : !live));
            output["wouldChange"] = change;
            void Complete(string error)
            {
                if (error != null) { done(error); return; }
                try
                {
                    var state = LocalServerService.ReadState();
                    bool alive = state?.Alive == true;
                    output["alive"] = alive;
                    output["phase"] = alive ? state.phase : state?.phase == "error" ? "error" : "stopped";
                    output["serverPid"] = alive ? state.serverPid : 0;
                    output["runningHash"] = alive ? state.hash : "";
                    output["runningDirectory"] = alive ? state.actions : "";
                    output["pending"] = LocalServerService.Pending ?? "";
                    if (request.apply && !status && (stop ? alive : !alive || state.phase != "running"))
                        throw new IOException("服务器未达到请求状态，请检查 Library/LocalPartyServer 日志。");
                    output["applied"] = request.apply && change;
                }
                catch (Exception e) { done(e.Message); return; }
                done(null);
            }
            if (request.apply && change)
                LocalServerService.Run(!stop, stop || restart, Complete);
            else Complete(null);
        }
    }
}
