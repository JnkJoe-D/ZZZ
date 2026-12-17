using System;
using kcp2k;

namespace Game.Framework
{
    /// <summary>由调用方在同一线程驱动的 KCP 客户端连接。</summary>
    internal sealed class KcpClientChannel : IDisposable
    {
        private readonly KcpClient _client;

        public event Action Connected;
        public event Action<ArraySegment<byte>, bool> Received;
        public event Action<string> Closed;

        public KcpClientChannel(int mtu)
        {
            _client = new KcpClient(
                () => Connected?.Invoke(),
                (data, channel) => Received?.Invoke(data, channel == KcpChannel.Reliable),
                () => Closed?.Invoke("世界连接已断开。"),
                (error, message) => Closed?.Invoke($"世界连接失败（{error}）。"),
                new KcpConfig(DualMode: false, Mtu: mtu, Interval: 10, FastResend: 2));
        }

        public uint RoundTripMilliseconds => _client.rttInMilliseconds;

        public void Connect(string address, ushort port) => _client.Connect(address, port);
        public void Tick() => _client.Tick();
        public void TickOutgoing() => _client.TickOutgoing();

        public void Send(byte[] frame, bool reliable) =>
            _client.Send(new ArraySegment<byte>(frame), reliable ? KcpChannel.Reliable : KcpChannel.Unreliable);

        public void Dispose()
        {
            Connected = null;
            Received = null;
            Closed = null;
            _client.Disconnect();
        }
    }
}
