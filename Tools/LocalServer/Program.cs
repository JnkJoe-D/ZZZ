// 本地联调的进程生命周期独立于 Unity 域重载。路径由项目编辑器提供。
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var root = Path.GetFullPath(Environment.GetEnvironmentVariable("ZZZ_PROJECT_ROOT")!);
var work = Path.Combine(root, "Library", "LocalPartyServer");
var connection = Path.Combine(root, "UserSettings", "NetworkActionWorld.local.json");
var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "UserSettings", "LocalPartyServer.json")))!;
string Config(string key) => Path.GetFullPath(settings[key]!.GetValue<string>(), root);
var actions = Path.GetFullPath(Environment.GetEnvironmentVariable("MSERVER_ONLINE_ACTION_DATA")!);
var clientGraph = Path.Combine(root, "Assets", "Configs", "Online", "ActionWorld", "world-action-graph.json");
var serverGraph = Path.Combine(actions, "world-action-graph.json");
Directory.CreateDirectory(work);
using var lease = File.Open(Path.Combine(work, "host.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
var stop = Path.Combine(work, "stop");
File.Delete(stop);
var certificate = Path.Combine(work, "localhost.pfx");
var status = Path.Combine(work, "state.json");
var hash = "";
var serverPid = 0;
var stage = "检查本机配置";
var mysqlLog = Path.Combine(work, "mysql.log");
var mysqlStart = File.Exists(mysqlLog) ? new FileInfo(mysqlLog).Length : 0;
var host = Process.GetCurrentProcess();
void Report(string phase, string message)
{
    if (phase is "starting" or "running") stage = message;
    var state = new { phase, message, serverPid, pid = host.Id, started = host.StartTime.ToUniversalTime().Ticks.ToString(),
        directory = work, actions, hash };
    AtomicWrite(status, JsonSerializer.SerializeToUtf8Bytes(state));
}

try
{
    Report("starting", "正在检查端口和动作图");
    hash = Digest(serverGraph);
    if (hash != Digest(clientGraph)) throw new InvalidDataException("双端动作图不一致，请先在 ATEditor 同步。");
    CheckPort(SocketType.Stream, 33373);
    CheckPort(SocketType.Dgram, 33374);
    var original = File.Exists(connection) ? File.ReadAllBytes(connection) : null;
    var config = original == null ? new JsonObject() : JsonNode.Parse(File.ReadAllText(connection))!.AsObject();
    if ((config["controlPort"]?.GetValue<int>() ?? 33373) != 33373 ||
        (config["actionSchema"]?.GetValue<int>() ?? 3) != 3)
        throw new InvalidDataException("本机连接配置与 NetworkActionWorld 不匹配，请检查 33373 和协议 3。");

    var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    using var key = RSA.Create(2048);
    var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var san = new SubjectAlternativeNameBuilder();
    san.AddDnsName("localhost");
    request.CertificateExtensions.Add(san.Build());
    using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(7));
    File.WriteAllBytes(certificate, cert.Export(X509ContentType.Pfx, password));
    config["controlPort"] = 33373;
    config["actionSchema"] = 3;
    config["certificateSha256"] = cert.GetCertHashString(HashAlgorithmName.SHA256);
    var current = JsonSerializer.SerializeToUtf8Bytes(config);

    Report("starting", "正在启动本机 MySQL");
    using (var database = new LocalDatabase(Config("mysql"), Config("data"), work))
    {
        var db = database.Open(stop);
        Report("starting", "正在启动 MServer.Online");
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(Config("server"))!,
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add(Config("server"));
        info.Environment["MSERVER_ONLINE_DB"] = db;
        info.Environment["MSERVER_ONLINE_WORLD_MODE"] = "party-world";
        info.Environment["MSERVER_ONLINE_TCP_PORT"] = "33373";
        info.Environment["MSERVER_ONLINE_KCP_PORT"] = "33374";
        info.Environment["MSERVER_ONLINE_TLS_CERT"] = certificate;
        info.Environment["MSERVER_ONLINE_TLS_PASSWORD"] = password;
        using var log = TextWriter.Synchronized(new StreamWriter(Path.Combine(work, "server.log")) { AutoFlush = true });
        using var ready = new ManualResetEventSlim();
        using var server = new Process { StartInfo = info };
        server.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            log.WriteLine(e.Data);
            if (e.Data.Contains("Application started.", StringComparison.Ordinal)) ready.Set();
        };
        server.ErrorDataReceived += (_, e) => { if (e.Data != null) log.WriteLine(e.Data); };
        server.Start();
        serverPid = server.Id;
        bool applied = false;
        try
        {
            server.BeginOutputReadLine();
            server.BeginErrorReadLine();
            var timer = Stopwatch.StartNew();
            while (!ready.Wait(150))
            {
                if (File.Exists(stop)) throw new OperationCanceledException();
                if (server.HasExited)
                    throw new InvalidOperationException($"MServer.Online 在就绪前退出（PID {serverPid}，退出码 {server.ExitCode}）。");
                if (database.Exited) throw new InvalidOperationException("MySQL 在服务端启动期间退出。");
                if (timer.Elapsed.TotalSeconds > 60)
                    throw new TimeoutException($"MServer.Online 在 60 秒内未报告 Application started（PID {serverPid}）。已取消本次启动。");
            }
            if (hash != Digest(serverGraph) || hash != Digest(clientGraph))
                throw new InvalidDataException("启动过程中动作图发生变化，请重新启动。");
            if (!Unchanged(connection, original)) throw new IOException("启动期间连接配置被修改，已取消启动。");
            AtomicWrite(connection, current);
            applied = true;
            Report("running", "服务器运行中");
            while (!File.Exists(stop))
            {
                if (server.WaitForExit(300))
                    throw new InvalidOperationException($"MServer.Online 异常退出（PID {serverPid}，退出码 {server.ExitCode}）。");
                if (database.Exited) throw new InvalidOperationException("MySQL 在服务运行期间异常退出。");
            }
        }
        finally
        {
            if (!server.HasExited) server.Kill();
            server.WaitForExit();
            if (applied && Unchanged(connection, current))
            {
                if (original == null) File.Delete(connection);
                else AtomicWrite(connection, original);
            }
            Report("stopping", "正在关闭数据库");
        }
    }
    Report("stopped", "已停止");
}
catch (OperationCanceledException) { Report("stopped", "已取消启动"); }
catch (Exception error)
{
    bool mysql = stage.Contains("MySQL") || error.Message.Contains("MySQL");
    var message = $"{stage}\n{error.Message}";
    if (mysql || serverPid > 0)
    {
        var file = mysql ? mysqlLog : Path.Combine(work, "server.log");
        var summary = FailureSummary(file, mysql ? mysqlStart : 0);
        message += "\n" + (summary.Length > 0 ? summary : "本次日志未记录可识别的异常。");
        var hint = mysql ? "请核对联调库目录、数据版本和目录占用。"
            : summary.Contains("动作图") || summary.Contains("命中片段") || summary.Contains("检测范围")
                ? "请核对报错动作或片段，同步双端整图。若更新过解析代码，请重新编译服务器。"
                : summary.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
                    ? "请检查端口 33373 和 33374 是否被其他进程占用。"
                    : "请核对服务端 DLL、.NET 10 运行环境及动作图版本。";
        message += $"\n{hint}\n完整日志：{file}";
    }
    Report("error", message);
    Environment.ExitCode = 1;
}
finally
{
    File.Delete(certificate);
    File.Delete(stop);
}

// 仅取本次进程写入的尾部，不把旧 MySQL 错误、堆栈或敏感配置带入弹窗。
static string FailureSummary(string file, long start)
{
    try
    {
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Position = Math.Max(start, stream.Length - 65536);
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n')
            .Select(line => line.Trim())
            .Where(line => !line.StartsWith("at ", StringComparison.Ordinal) &&
                Regex.IsMatch(line, @"Exception\b|\[ERROR\]|^fail:|^fatal|^error|^You must install|^Framework:|^No frameworks|错误|失败", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(line, @"password|pwd\s*=|token|connectionstring|bearer |secret|MSERVER_ONLINE_DB", RegexOptions.IgnoreCase))
            .Distinct().TakeLast(4).Select(line => line.Length > 300 ? line[..300] + "…" : line);
        return string.Join("\n", lines);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        return "无法读取本次日志：" + e.Message;
    }
}

static bool Unchanged(string path, byte[]? expected) => expected == null
    ? !File.Exists(path) : File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(expected);

static void AtomicWrite(string path, byte[] bytes)
{
    File.WriteAllBytes(path + ".tmp", bytes);
    File.Move(path + ".tmp", path, true);
}

static string Digest(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

static void CheckPort(SocketType type, int port)
{
    using var socket = new Socket(AddressFamily.InterNetwork, type, ProtocolType.Unspecified) { ExclusiveAddressUse = true };
    try { socket.Bind(new IPEndPoint(IPAddress.Loopback, port)); }
    catch (SocketException e)
    {
        var protocol = type == SocketType.Stream ? "TCP" : "UDP/KCP";
        throw new IOException($"{protocol} 端口 {port} 绑定失败（{e.SocketErrorCode}）。请检查端口占用及系统保留端口，未接管其他进程。", e);
    }
}
