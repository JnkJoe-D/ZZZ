using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Online
{
    // 菜单和批处理共享同一台本机启动器。进度由 EditorApplication.update 推进。
    internal static class LocalServerService
    {
        internal const string Graph = PartySyncSettings.GraphFile;
        private const string Launcher = "Tools/LocalServer/LocalServer.csproj";
        private const string Host = "Tools/LocalServer/bin/Release/net10.0/LocalServer.dll";
        private static string Root => Path.GetDirectoryName(Application.dataPath);
        internal static string Work => Full("Library/LocalPartyServer");
        internal static string SettingsFile => Path.Combine(Root, "UserSettings/LocalPartyServer.json");
        private static string ClientData => Full(PartySyncSettings.ClientDirectory);
        internal static string SyncData => PartySyncSettings.DirectoryPath;
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [Serializable]
        internal sealed class Settings
        {
            public string server = "../MServer/Online/bin/Release/net10.0/MServer.Online.dll";
            public string mysql = "Build/Server/mysql/bin/mysqld.exe";
            public string data = "Build/Server/mysql/data";
        }

        [Serializable]
        internal sealed class State
        {
            public int pid = 0, serverPid = 0;
            public string started = "", phase = "", message = "", directory = "", actions = "", hash = "";

            public bool Alive
            {
                get
                {
                    if (pid <= 0) return false;
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        return !process.HasExited && long.TryParse(started, out long ticks) &&
                            Math.Abs(process.StartTime.ToUniversalTime().Ticks - ticks) < TimeSpan.TicksPerMillisecond;
                    }
                    catch (ArgumentException) { return false; }
                    catch (InvalidOperationException) { return false; }
                }
            }
        }

        private static Process build;
        private static string serverProject;
        private static string buildLog;
        private static bool buildingServer;
        private static bool prepareLauncher;
        private static bool rebuilt;
        private static bool stoppedForBuild;
        private static StringBuilder buildOutput;
        private static Process launching;
        private static State previous;
        private static double deadline;
        private static string pending;
        private static string actionDirectory;

        private static Action<string> completed;
        internal static string Pending => pending;

        internal static State ReadState()
        {
            var path = Path.Combine(Work, "state.json");
            return File.Exists(path) ? JsonUtility.FromJson<State>(File.ReadAllText(path, Utf8)) : null;
        }

        internal static Settings ReadSettings()
        {
            if (!File.Exists(SettingsFile)) return new Settings();
            try
            {
                return JsonUtility.FromJson<Settings>(File.ReadAllText(SettingsFile, Utf8))
                    ?? throw new ArgumentException("配置为空。");
            }
            catch (ArgumentException e)
            {
                throw new IOException($"本机配置格式无效，请检查 JSON 或通过管理面板重新保存。\n{SettingsFile}\n{e.Message}", e);
            }
        }

        private static string Full(string path) => Path.GetFullPath(Path.Combine(Root, path));

        internal static string Hash(string folder)
        {
            using var sha = SHA256.Create();
            using var file = File.OpenRead(Path.Combine(folder, Graph));
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }

        internal static string ProjectFor(Settings config)
        {
            if (string.IsNullOrWhiteSpace(config?.server)) throw new IOException("请先在管理面板填写并保存服务端 DLL 路径。");
            var dll = Full(config.server);
            var folder = new DirectoryInfo(Path.GetDirectoryName(dll));
            var project = folder.Parent?.Parent?.Parent;
            if (project == null || !string.Equals(dll,
                    Path.Combine(project.FullName, "bin", "Release", "net10.0", "MServer.Online.dll"),
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException($"无法从当前 DLL 推断编译项目。\n{dll}\n请在管理面板选择 MServer.Online.csproj 所在目录下的 bin/Release/net10.0/MServer.Online.dll 并保存。");
            var path = Path.Combine(project.FullName, "MServer.Online.csproj");
            if (!File.Exists(path)) throw new FileNotFoundException("找不到服务端源码项目，请核对管理面板中保存的 DLL 路径。\n" + path);
            return path;
        }

        internal static void Validate(Settings config, bool allowMissingDll = false)
        {
            if (config == null) throw new IOException("本机配置为空，请在管理面板重新保存。");
            if (string.IsNullOrWhiteSpace(config.server)) throw new IOException("请在管理面板填写服务端 DLL 路径。");
            if (!File.Exists(Full(config.server)))
            {
                if (allowMissingDll) ProjectFor(config);
                else throw new IOException("找不到服务端 DLL，请先选择「服务器管理 → 重新编译服务器」或更正路径。\n" + Full(config.server));
            }
            if (string.IsNullOrWhiteSpace(config.mysql) || !File.Exists(Full(config.mysql)))
                throw new IOException("找不到 MySQL 程序，请在管理面板选择 mysqld.exe。\n当前配置：" + config.mysql);
            if (string.IsNullOrWhiteSpace(config.data) || !Directory.Exists(Path.Combine(Full(config.data), "mysql")))
                throw new IOException("MySQL 数据目录缺少 mysql 子目录，请选择已初始化的联调库根目录。\n当前配置：" + config.data);
        }

        private static void Preflight()
        {
            if (!File.Exists(SettingsFile)) throw new IOException("尚未保存本机配置，请在管理面板填写服务端和数据库路径并保存。");
            Validate(ReadSettings());
            if (!File.Exists(Full(Launcher))) throw new IOException("缺少本机启动器项目，请检查工程文件。\n" + Full(Launcher));
            actionDirectory = SyncData;
            foreach (var folder in new[] { ClientData, actionDirectory })
                if (!File.Exists(Path.Combine(folder, Graph)))
                    throw new IOException("找不到动作图，请在「双端同步」发布整图。\n" + Path.Combine(folder, Graph));
            var client = Hash(ClientData);
            var server = Hash(actionDirectory);
            if (server != client)
                throw new IOException($"双端动作图不一致，请先在「双端同步」发布整图。\n客户端 {client.Substring(0, 12)}  {ClientData}\n服务端 {server.Substring(0, 12)}  {actionDirectory}");
        }

        private static Process Dotnet(string arguments, StringBuilder output = null)
        {
            var info = new ProcessStartInfo("dotnet", arguments)
            {
                WorkingDirectory = Root, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardOutput = output != null, RedirectStandardError = output != null
            };
            info.EnvironmentVariables["ZZZ_PROJECT_ROOT"] = Root;
            if (output == null) info.EnvironmentVariables["MSERVER_ONLINE_ACTION_DATA"] = actionDirectory;
            var process = new Process { StartInfo = info };
            if (output != null)
            {
                info.EnvironmentVariables["DOTNET_CLI_UI_LANGUAGE"] = "en-US";
                info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
                void Capture(object sender, DataReceivedEventArgs args)
                {
                    if (args.Data != null) lock (output) output.AppendLine(args.Data);
                }
                process.OutputDataReceived += Capture;
                process.ErrorDataReceived += Capture;
            }
            try
            {
                if (!process.Start()) throw new IOException("无法启动 dotnet。");
                if (output != null)
                {
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                }
                return process;
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                process.Dispose();
                throw new IOException("无法执行 dotnet，请检查 .NET 10 SDK 和 PATH，安装后重开 Unity。\n" + e.Message, e);
            }
        }

        private static void BeginBuild(string project, bool server)
        {
            buildingServer = server;
            buildLog = Path.Combine(Work, server ? "server-build.log" : "build.log");
            pending = server ? "正在重新编译 MServer.Online（Release）…" : "正在编译本机启动器…";
            buildOutput = new StringBuilder().AppendLine(project);
            File.WriteAllText(buildLog, project + Environment.NewLine, Utf8);
            build = Dotnet($"build \"{project}\" -c Release --nologo -v:minimal" +
                (server ? " -t:Rebuild" : ""), buildOutput);
            deadline = EditorApplication.timeSinceStartup + 180;
        }

        private static void CompleteBuild()
        {
            // HasExited 后等异步输出管道排空，保留 SDK、还原及 C# 编译阶段的错误。
            build.WaitForExit();
            int code = build.ExitCode;
            build.Dispose();
            build = null;
            var text = buildOutput.ToString();
            File.WriteAllText(buildLog, text, Utf8);
            buildOutput = null;
            if (code == 0) return;
            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var errors = lines.Where(line => Regex.IsMatch(line, @"\berror\b|错误|: fatal", RegexOptions.IgnoreCase))
                .Select(line => line.Trim()).Distinct().Take(3).ToArray();
            var reason = lines.Length <= 1 ? "dotnet 没有输出错误详情，请检查 SDK 和项目路径。"
                : string.Join("\n", errors.Length > 0 ? errors : lines.Take(4).ToArray());
            var hint = Regex.IsMatch(text, "MSB302[167]|MSB3061|being used by another process")
                ? "输出文件可能被占用。请检查其他服务端或调试器进程。"
                : text.Contains("NETSDK1045") || text.Contains("SDKs were found")
                    ? "请安装 .NET 10 SDK，并重开 Unity。"
                    : Regex.IsMatch(text, @"\bNU\d{4}\b") ? "请检查 NuGet 包源及网络连接。"
                    : "请先处理下列首批错误，再重新编译。";
            throw new IOException($"{(buildingServer ? "服务端" : "启动器")}编译失败（退出码 {code}）。{hint}\n{reason}\n完整日志：{buildLog}");
        }

        private static bool NeedsBuild()
        {
            var output = Full(Host);
            if (!File.Exists(output)) return true;
            var built = File.GetLastWriteTimeUtc(output);
            if (File.GetLastWriteTimeUtc(Full(Launcher)) > built) return true;
            foreach (var file in Directory.GetFiles(Full("Tools/LocalServer"), "*.cs"))
                if (File.GetLastWriteTimeUtc(file) > built) return true;
            return false;
        }

        internal static void Run(bool start, bool stop, Action<string> done, bool rebuild = false)
        {
            if (pending != null) throw new InvalidOperationException("已有服务器操作正在执行。");
            completed = done ?? throw new ArgumentNullException(nameof(done));
            pending = "正在检查本机配置…";
            try
            {
                var current = ReadState();
                previous = current?.Alive == true ? current : null;
                if (rebuild)
                {
                    if (!File.Exists(SettingsFile)) throw new IOException("请在管理面板保存服务端 DLL 路径后再编译。");
                    serverProject = ProjectFor(ReadSettings());
                    if (previous != null && !stop) throw new IOException("服务器已启动，请重新点击编译并确认停服。");
                    start = previous != null;
                }
                else if ((!stop && previous != null) || (!start && previous == null))
                {
                    Finish();
                    return;
                }
                Directory.CreateDirectory(Work);
                if (start) Preflight();
                // Windows 运行中的启动器和服务端可能都锁定了 DLL。先预检，待原进程退出后再写入。
                prepareLauncher = start && NeedsBuild();
                RequestStop();
                EditorApplication.update += Poll;
            }
            catch (Exception e) { Finish(e.Message); }
        }

        private static void RequestStop()
        {
            if (previous?.Alive != true) return;
            pending = "正在请求停止原服务…";
            var folder = Path.GetFullPath(previous.directory);
            if (!string.Equals(folder, Work, StringComparison.OrdinalIgnoreCase) &&
                !folder.StartsWith(Full(".tmp") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException("未识别本机服务器控制目录。");
            if (!Directory.Exists(folder)) throw new IOException("启动器控制目录不存在。");
            File.WriteAllText(Path.Combine(folder, "stop"), "stop", Utf8);
            pending = "正在等待服务器与 MySQL 退出…";
            deadline = EditorApplication.timeSinceStartup + 100;
        }

        private static void Poll()
        {
            try
            {
                if (build != null)
                {
                    if (!build.HasExited)
                    {
                        if (EditorApplication.timeSinceStartup > deadline)
                        {
                            pending = "编译已超过 180 秒，仍在等待 dotnet 退出，请检查包源和编译日志。";
                            lock (buildOutput) File.WriteAllText(buildLog, buildOutput.ToString(), Utf8);
                            deadline = EditorApplication.timeSinceStartup + 15;
                        }
                        return;
                    }
                    CompleteBuild();
                    pending = "正在复核编译产物与本机配置…";
                    if (buildingServer)
                    {
                        var config = ReadSettings();
                        if (ProjectFor(config) != serverProject || !File.Exists(Full(config.server)))
                            throw new IOException("编译已结束，但配置已变更或找不到预期的 DLL。\n" + config.server);
                        rebuilt = true;
                        if (actionDirectory == null) { Finish(); return; }
                        Preflight();
                    }
                    else Preflight();
                }
                if (previous?.Alive == true)
                {
                    if (EditorApplication.timeSinceStartup > deadline)
                        throw new TimeoutException($"等待原服务退出超过 100 秒。启动器 PID {previous.pid}，服务端 PID {previous.serverPid}。请检查数据库是否仍在关闭，未启动第二个实例。");
                    return;
                }
                if (prepareLauncher)
                {
                    stoppedForBuild = previous != null;
                    prepareLauncher = false;
                    BeginBuild(Launcher, false);
                    return;
                }
                if (serverProject != null && !rebuilt)
                {
                    stoppedForBuild = previous != null;
                    BeginBuild(serverProject, true);
                    return;
                }
                if (actionDirectory == null) { Finish(); return; }
                if (launching == null)
                {
                    pending = "正在启动本机服务…";
                    launching = Dotnet(Host);
                    deadline = EditorApplication.timeSinceStartup + 150;
                    return;
                }
                var current = ReadState();
                bool ours = current?.pid == launching.Id;
                if (ours && current.phase == "running" && !launching.HasExited) { Finish(); return; }
                if (launching.HasExited)
                {
                    current = ReadState();
                    throw new IOException(current?.pid == launching.Id && !string.IsNullOrWhiteSpace(current.message)
                        ? current.message
                        : $"启动器在写入状态前退出（退出码 {launching.ExitCode}）。请检查 .NET 10 运行环境和控制目录是否被另一启动器占用。\n{Work}");
                }
                if (ours && current.phase == "starting") pending = current.message;
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException($"等待启动器超过 150 秒，最后阶段：{pending}\n启动器 PID {launching.Id}。请先查看管理面板确认进程状态，再决定是否停止并重试。");
            }
            catch (Exception e) { Finish(e.Message); }
        }

        private static void Finish(string failure = null)
        {
            EditorApplication.update -= Poll;
            build?.Dispose();
            launching?.Dispose();
            build = launching = null;
            previous = null;
            if (failure != null)
            {
                var outcome = rebuilt ? "服务端编译已成功，但未能恢复运行。\n"
                    : stoppedForBuild ? "原服务已停止，未启动旧版本。\n" : "";
                var stage = pending?.TrimEnd('…');
                failure = outcome + (failure.StartsWith(stage + "\n", StringComparison.Ordinal)
                    ? failure : "失败阶段：" + stage + "\n" + failure);
            }
            prepareLauncher = buildingServer = rebuilt = stoppedForBuild = false;
            buildOutput = null;
            serverProject = buildLog = pending = actionDirectory = null;
            var callback = completed;
            completed = null;
            callback?.Invoke(failure);
        }

    }
}
