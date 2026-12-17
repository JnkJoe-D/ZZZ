using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using MySqlConnector;

// 仅管理由本次启动的本机测试库。已存在的玩家数据和账号保持不动。
internal sealed class LocalDatabase : IDisposable
{
    private readonly Process process;
    private readonly string data;
    private readonly int port;
    private MySqlConnection? admin;
    public bool Exited => process.HasExited;

    public LocalDatabase(string executable, string directory, string work)
    {
        data = Path.TrimEndingDirectorySeparator(directory);
        if (!Directory.Exists(Path.Combine(data, "mysql")))
            throw new DirectoryNotFoundException("请在管理面板指定已有的联调 MySQL 数据目录。");
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var option in new[] { "--no-defaults", $"--datadir={data}", "--bind-address=127.0.0.1",
                     $"--port={port}", "--mysqlx=OFF", $"--log-error={Path.Combine(work, "mysql.log")}" })
            info.ArgumentList.Add(option);
        process = Process.Start(info)!;
    }

    public string Open(string stop)
    {
        var timer = Stopwatch.StartNew();
        var options = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)port, UserID = "root", SslMode = MySqlSslMode.None,
            Pooling = false, ConnectionTimeout = 2
        };
        string lastError = "";
        while (true)
        {
            if (File.Exists(stop)) throw new OperationCanceledException();
            if (Exited) throw new InvalidOperationException($"MySQL 在连接前退出（退出码 {process.ExitCode}）。\n数据目录：{data}");
            if (timer.Elapsed.TotalSeconds > 60)
                throw new TimeoutException($"等待 MySQL 连接超过 60 秒（127.0.0.1:{port}）。\n最近一次连接错误：{lastError}");
            var db = new MySqlConnection(options.ConnectionString);
            try { db.Open(); }
            catch (MySqlException e)
            {
                lastError = $"{e.Number} {e.Message}";
                db.Dispose();
                Thread.Sleep(250);
                continue;
            }
            using var check = new MySqlCommand("SELECT @@datadir", db);
            var actual = Path.TrimEndingDirectorySeparator(Path.GetFullPath((string)check.ExecuteScalar()!));
            if (Exited || !string.Equals(data, actual, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("连接的数据库目录与配置不符。");
            admin = db;
            break;
        }
        if (File.Exists(stop)) throw new OperationCanceledException();
        using var version = new MySqlCommand("SELECT MAX(version) FROM mserver_online.online_schema_version", admin);
        if (Convert.ToInt32(version.ExecuteScalar()) != 2)
            throw new InvalidDataException("联调数据库需要版本 2，请核对测试库路径。");

        // 延续本机联调约定，每次启动随机轮换受限账号口令，仅通过环境传给子进程。
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var rotate = new MySqlCommand($"ALTER USER 'e04_runtime'@'localhost' IDENTIFIED BY '{secret}'", admin);
        rotate.ExecuteNonQuery();
        return new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)port, Database = "mserver_online", UserID = "e04_runtime",
            Password = secret, SslMode = MySqlSslMode.None, AllowPublicKeyRetrieval = true
        }.ConnectionString;
    }

    public void Dispose()
    {
        using (process)
        using (admin)
        {
            if (Exited) return;
            if (admin != null)
            {
                try
                {
                    using var shutdown = new MySqlCommand("SHUTDOWN", admin) { CommandTimeout = 5 };
                    shutdown.ExecuteNonQuery();
                }
                catch (MySqlException) { /* 关闭时连接可能先于响应断开。 */ }
                if (process.WaitForExit(20000)) return;
            }
            if (!Exited) process.Kill();
            process.WaitForExit();
        }
    }
}
