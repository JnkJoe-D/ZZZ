using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Game.Framework
{
    /// <summary>顺序请求／响应的 TLS 通道。调用方一次只发一个请求。</summary>
    internal sealed class TlsTcpChannel : IDisposable
    {
        private static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(8);
        private readonly TcpClient _client;
        private readonly SslStream _stream;
        private uint _sequence;
        private int _disposed;

        private TlsTcpChannel(TcpClient client, SslStream stream)
        {
            _client = client;
            _stream = stream;
        }

        public static async Task<TlsTcpChannel> ConnectAsync(
            IPAddress address, int port, string hostName, string loopbackCertificatePin, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(IoTimeout);
            var token = timeout.Token;
            var client = new TcpClient(address.AddressFamily) { NoDelay = true };
            SslStream stream = null;
            try
            {
                using (token.Register(client.Close))
                {
                    token.ThrowIfCancellationRequested();
                    await client.ConnectAsync(address, port).ConfigureAwait(false);
                    stream = string.IsNullOrEmpty(loopbackCertificatePin)
                        ? new SslStream(client.GetStream())
                        : new SslStream(client.GetStream(), false, (_, cert, __, errors) =>
                            IPAddress.IsLoopback(address) && cert != null &&
                            (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == SslPolicyErrors.None &&
                            MatchesPin(cert.GetRawCertData(), loopbackCertificatePin));
                    await stream.AuthenticateAsClientAsync(hostName, null, SslProtocols.Tls12, false)
                        .ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                return new TlsTcpChannel(client, stream);
            }
            catch (Exception ex)
            {
                stream?.Dispose();
                client.Close();
                cancellationToken.ThrowIfCancellationRequested();
                if (token.IsCancellationRequested)
                    throw new TimeoutException("TLS 连接超时。", ex);
                throw;
            }
        }

        public bool IsPeerClosed
        {
            get
            {
                if (Volatile.Read(ref _disposed) != 0)
                    return true;
                try
                {
                    var socket = _client.Client;
                    return socket == null || (socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0);
                }
                catch (SocketException) { return true; }
                catch (ObjectDisposedException) { return true; }
            }
        }

        public async Task<byte[]> RequestAsync(ushort id, byte[] payload, CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(TlsTcpChannel));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(IoTimeout);
            var token = timeout.Token;
            // 一次请求超时后连接整体失效，迟到的回包不会被下次请求消费。
            try
            {
                byte[] body;
                using (token.Register(_client.Close))
                {
                    token.ThrowIfCancellationRequested();
                    var seq = ++_sequence;
                    if (seq == 0)
                        seq = ++_sequence;
                    var frame = PacketCodec.Encode(id, seq, payload);
                    await _stream.WriteAsync(frame, 0, frame.Length, token).ConfigureAwait(false);

                    var header = new byte[PacketCodec.HeaderSize];
                    await ReadExactlyAsync(header, token).ConfigureAwait(false);
                    var length = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
                    var responseId = header[4] | (header[5] << 8);
                    var responseSequence = (uint)(header[6] | (header[7] << 8) | (header[8] << 16) | (header[9] << 24));
                    if (length < PacketCodec.HeaderSize || length > PacketCodec.MaxPackageSize ||
                        responseId != id || responseSequence != seq)
                        throw new InvalidDataException("联机控制回包的长度或身份不匹配。");

                    body = new byte[length - PacketCodec.HeaderSize];
                    await ReadExactlyAsync(body, token).ConfigureAwait(false);
                }
                // 完整回包已读完，超时不再影响上层回到主线程后的处理。
                token.ThrowIfCancellationRequested();
                return body;
            }
            catch (Exception ex)
            {
                Dispose();
                cancellationToken.ThrowIfCancellationRequested();
                if (token.IsCancellationRequested)
                    throw new TimeoutException("联机控制请求超时。", ex);
                throw;
            }
        }

        private async Task ReadExactlyAsync(byte[] buffer, CancellationToken token)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                int count = await _stream.ReadAsync(buffer, offset, buffer.Length - offset, token)
                    .ConfigureAwait(false);
                if (count == 0)
                    throw new EndOfStreamException("联机控制连接已断开。");
                offset += count;
            }
        }

        private static bool MatchesPin(byte[] certificate, string pin)
        {
            using (var sha = SHA256.Create())
            {
                var fingerprint = BitConverter.ToString(sha.ComputeHash(certificate)).Replace("-", "");
                return string.Equals(fingerprint, pin, StringComparison.OrdinalIgnoreCase);
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _client.Close();
            _stream.Dispose();
        }
    }
}
