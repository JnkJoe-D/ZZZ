namespace UnityEngine {
    public static class Application {
        public static bool isEditor => true;
        public static string persistentDataPath => "unused";
        public static string platform => "Probe";
        public static string unityVersion => "Stub";
    }
    public static class SystemInfo { public static string deviceModel => "Stub"; public static string operatingSystem => "Stub"; }
}
namespace Game.Framework {
    public static class LogTags { public const string Network="Network", Tcp="Tcp"; }
    public static class GLog {
        public static void Warning(string tag, string text) { }
        public static void Error(string tag, string text) { }
        public static void Info(string tag, string text) { }
    }
}
namespace Google.Protobuf {
    public interface IMessage<T> { }
    public class MessageParser<T>(Func<T> factory) {
        public T ParseFrom(byte[] bytes) => throw new NotSupportedException("Protobuf parsing is outside this probe");
    }
}
