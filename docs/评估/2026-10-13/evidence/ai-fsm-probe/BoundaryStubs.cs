global using System;
global using System.Collections.Generic;
namespace UnityEngine { public static class Random { public static float value => 0.5f; } }
namespace UnityEngine.Assertions {
    public static class Assert {
        public static void IsTrue(bool value) { if (!value) throw new Exception("Assertion failed"); }
        public static void AreNotEqual(object a, object b) { if (Equals(a,b)) throw new Exception("Unexpected equality"); }
    }
}
namespace Game.Framework {
    public enum LogTags { FSM, AI }
    public static class GLog { public static void Error(LogTags tag, string text) { } public static void Warning(LogTags tag, string text) { } }
}
namespace NPBehave {
    public class Blackboard {
        public bool Isset(string key) => false;
        public T Get<T>(string key) => default;
    }
    public class Root { public Clock Clock = new(); }
    public abstract class Task {
        protected Task(string name) { }
        public Root RootNode { get; } = new();
        public Blackboard Blackboard { get; } = new();
        public bool? Result { get; private set; }
        public void Start() => DoStart();
        protected abstract void DoStart();
        protected abstract void DoStop();
        protected void Stopped(bool success) => Result = success;
    }
}
namespace Game.GamePlay {
    public class ActionConfigAsset { public string name = "Action"; }
    public class MonsterLocomotionConfig { }
    public class TreeActionAgent {
        public MonsterTacticalContext Context = new();
        public ActionConfigAsset CurrentPlayingAction;
        public bool IsInHitStun() => false;
    }
}
