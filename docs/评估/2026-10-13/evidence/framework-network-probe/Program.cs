using Game.Framework;
using System.Reflection;
using System.Collections.Concurrent;
using System.Text.Json;

var oversized = PacketCodec.Encode(1, 1, new byte[PacketCodec.MaxPackageSize]);
int offset=0, length=oversized.Length;
bool rejectedByDecoder=false;
try { PacketCodec.TryDecode(oversized, ref offset, ref length, out _, out _, out _); }
catch { rejectedByDecoder=true; }
if (!rejectedByDecoder) throw new Exception("Codec size observation changed");
var malformedUdp = new byte[PacketCodec.HeaderSize]; // length header = 0，实际 10 字节
bool udpAccepted = PacketCodec.DecodeUdp(malformedUdp, malformedUdp.Length, out _, out _, out _);
if (!udpAccepted) throw new Exception("UDP header observation changed");
var dispatcher = new MessageDispatcher();
int secondHandlerCalls=0;
Action<byte[]> first=null;
first = _ => dispatcher.UnregisterRaw(10, first);
dispatcher.RegisterRaw(10, first);
dispatcher.RegisterRaw(10, _ => secondHandlerCalls++);
dispatcher.Dispatch(10, Array.Empty<byte>());
if (secondHandlerCalls != 0) throw new Exception("Dispatcher mutation observation changed");
var tcp = new TcpChannel();
var queue = (ConcurrentQueue<TcpChannel.ReceivedPacket>)typeof(TcpChannel).GetField("_receivedPackets", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(tcp)!;
queue.Enqueue(new TcpChannel.ReceivedPacket { MsgId=20, Sequence=5, Payload=new byte[] { 42 } });
tcp.Disconnect();
bool retainedAfterDisconnect = tcp.TryDequeue(out var retained);
if (!retainedAfterDisconnect || retained.MsgId != 20) throw new Exception("TCP queue observation changed");
tcp.Dispose();

string fixture = Path.Combine(Directory.GetCurrentDirectory(), "probe-owned-blocked-log-directory");
if (File.Exists(fixture) || Directory.Exists(fixture)) throw new Exception("Fixture already exists; refusing to overwrite");
int queuedOnFailedWriter;
try {
    File.WriteAllText(fixture, "Owned probe fixture: this file prevents creating a directory at this path.");
    using var logger = new FileLogHandler(fixture, enableInEditor:true);
    for (int i=0;i<3;i++) { var entry=new LogEntry(LogLevel.Info,"Probe","entry",DateTime.Now,"Program.cs",1); logger.Handle(in entry); }
    var writer = typeof(FileLogHandler).GetField("_writer", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(logger);
    var logQueue = (ConcurrentQueue<string>)typeof(FileLogHandler).GetField("_logQueue", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(logger)!;
    queuedOnFailedWriter=logQueue.Count;
    if (writer != null || queuedOnFailedWriter != 3) throw new Exception("Failed writer observation changed");
} finally { File.Delete(fixture); }
Console.WriteLine(JsonSerializer.Serialize(new {
    codec = new { encodedBytes=oversized.Length, rejectedByDecoder, udpAcceptedInvalidLength=udpAccepted },
    dispatcher = new { secondHandlerCalls },
    tcp = new { retainedAfterDisconnect },
    logger = new { queuedOnFailedWriter }
}, new JsonSerializerOptions { WriteIndented=true }));
