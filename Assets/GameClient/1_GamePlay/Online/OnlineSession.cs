using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;

namespace Game.GamePlay.Online
{
    /// <summary>联机场景的控制会话。状态和事件由 Unity 主线程消费。</summary>
    internal sealed class OnlineSession : IDisposable
    {
        private readonly string _hostName;
        private readonly int _port;
        private readonly string _certificatePin;
        private readonly CancellationTokenSource _lifetime = new();
        private readonly Dictionary<(long PlayerId, long CharacterId), string> _pendingTraining = new();
        private TlsTcpChannel _channel;
        private OnlineControlProtocol _protocol;
        private AccountNetHandler _accounts;
        private PlayerDataNetHandler _players;
        private bool _disposed;

        public OnlineRoster Roster { get; private set; }
        public bool Busy { get; private set; }
        // 快捷账号仅供受信任的本机联调端点使用，不能随连接配置发往其他服务。
        internal bool IsLocalTestServer => _port == 33373 && _certificatePin.Length == 64 &&
            string.Equals(_hostName, "localhost", StringComparison.OrdinalIgnoreCase);
        public string ConnectionFailure { get; private set; }
        public bool CanTrain => Roster != null && (Roster.TrainingCredits > 0 ||
            _pendingTraining.ContainsKey((Roster.PlayerId, Roster.ActiveCharacterId)));

        public event Action Changed;

        public OnlineSession(string hostName, int port, string certificatePin)
        {
            _hostName = hostName;
            _port = port;
            _certificatePin = (certificatePin ?? string.Empty).Trim().Replace(":", "").Replace("-", "");
        }

        public Task RegisterAsync(string username, string password) => RunAsync(async token =>
        {
            await ConnectAsync(token);
            await _accounts.RegisterAsync(username, password, token);
        });

        public Task LoginAsync(string username, string password) => RunAsync(async token =>
        {
            await ConnectAsync(token);
            var roster = await _accounts.LoginAsync(username, password, token);
            token.ThrowIfCancellationRequested();
            Roster = roster;
        });

        public async Task<(OnlineWorldEndpoint Endpoint, OnlineRoster Roster)> RequestWorldTicketAsync(OnlineWorldCompatibility compatibility)
        {
            (OnlineWorldEndpoint Endpoint, OnlineRoster Roster) entry = default;
            await RunAsync(async token =>
            {
                EnsureLoggedIn();
                entry = await WorldNetHandler.RequestTicketAsync(_protocol, compatibility, token);
                token.ThrowIfCancellationRequested();
                if (entry.Roster != null)
                {
                    if (entry.Roster.PlayerId != Roster.PlayerId || entry.Roster.Realm != Roster.Realm)
                        throw new OnlineRequestException("入场档案与当前玩家或次元不一致。", false);
                    Roster = entry.Roster;
                }
            });
            return entry;
        }

        public Task RefreshAsync() => RunAsync(async token =>
        {
            EnsureLoggedIn();
            var roster = await _players.ReadAsync(token);
            token.ThrowIfCancellationRequested();
            Roster = roster;
        });

        public Task TrainAsync() => RunAsync(async token =>
        {
            EnsureLoggedIn();
            var roster = Roster;
            var key = (roster.PlayerId, roster.ActiveCharacterId);
            if (!_pendingTraining.TryGetValue(key, out var operation))
            {
                if (roster.TrainingCredits <= 0)
                    throw new OnlineRequestException("培养额度不足。", false);
                operation = Guid.NewGuid().ToString("N");
                _pendingTraining.Add(key, operation);
            }

            try
            {
                var result = await _players.TrainAsync(roster.ActiveCharacterId, operation, token);
                token.ThrowIfCancellationRequested();
                var characters = roster.Characters
                    .Select(c => c.Id == result.Character.Id ? result.Character : c).ToArray();
                Roster = new OnlineRoster(roster.PlayerId, roster.Realm, roster.ActiveCharacterId, result.Credits, characters);
                _pendingTraining.Remove(key);
            }
            catch (OnlineRequestException ex) when (!ex.OutcomeUnknown)
            {
                _pendingTraining.Remove(key);
                throw;
            }
        });

        public void PollConnection()
        {
            if (_disposed || Busy || _channel?.IsPeerClosed != true)
                return;
            ConnectionFailure = "与服务器的连接已断开，请重新登录。";
            Disconnect();
            Changed?.Invoke();
        }

        public void Logout()
        {
            if (_disposed || Busy)
                return;
            ConnectionFailure = null;
            Disconnect();
            Changed?.Invoke();
        }

        private async Task ConnectAsync(CancellationToken token)
        {
            if (_channel != null && !_channel.IsPeerClosed)
                return;

            Disconnect();
            if (_port < 1 || _port > 65535 || string.IsNullOrWhiteSpace(_hostName))
                throw new OnlineRequestException("请检查场景的 TLS 主机名和 TCP 端口。", false);
            if (_certificatePin.Length != 0 &&
                (_certificatePin.Length != 64 || !_certificatePin.All(Uri.IsHexDigit)))
                throw new OnlineRequestException("开发证书指纹应为 64 位 SHA-256 十六进制。", false);

            var channel = await TlsTcpChannel.ConnectAsync(IPAddress.Loopback, _port, _hostName, _certificatePin, token);
            try
            {
                var protocol = new OnlineControlProtocol(channel);
                await protocol.HelloAsync(token);
                token.ThrowIfCancellationRequested();
                _protocol = protocol;
                _accounts = new AccountNetHandler(protocol);
                _players = new PlayerDataNetHandler(protocol);
                _channel = channel;
            }
            catch
            {
                channel.Dispose();
                throw;
            }
        }

        private async Task RunAsync(Func<CancellationToken, Task> action)
        {
            if (_disposed)
                throw new OperationCanceledException();
            if (Busy)
                throw new OnlineRequestException("上一条请求尚未完成。", false);

            var token = _lifetime.Token;
            Busy = true;
            ConnectionFailure = null;
            try
            {
                Changed?.Invoke();
                await action(token);
            }
            catch (TimeoutException)
            {
                token.ThrowIfCancellationRequested();
                ConnectionFailure = "请求超时，请重新连接。";
                Disconnect();
                throw new OnlineRequestException(ConnectionFailure, true);
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException ||
                                      ex is AuthenticationException || ex is ObjectDisposedException)
            {
                Disconnect();
                if (_disposed)
                    throw new OperationCanceledException();

                var message = ex is AuthenticationException
                    ? "TLS 验证失败，请检查服务器证书和主机名。"
                    : "联机连接不可用，请检查 MServer 和场景端口后重试。";
                ConnectionFailure = message;
                throw new OnlineRequestException(message, true);
            }
            finally
            {
                Busy = false;
                if (!_disposed)
                    Changed?.Invoke();
            }
        }

        private void EnsureLoggedIn()
        {
            if (Roster == null || _players == null)
                throw new OnlineRequestException("请先登录。", false);
            if (_channel.IsPeerClosed)
                throw new EndOfStreamException();
        }

        private void Disconnect()
        {
            _channel?.Dispose();
            _channel = null;
            _protocol = null;
            _accounts = null;
            _players = null;
            Roster = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _lifetime.Cancel();
            Disconnect();
            _lifetime.Dispose();
            _pendingTraining.Clear();
            Changed = null;
        }
    }
}
