// 仅用于审查探针：替代 Unity/业务边界，待验证算法直接链接仓库源码。
using System.Collections;
namespace UnityEngine
{
    public struct Vector2 { public static Vector2 zero => default; }
    public static class Time { public static float time; public static float deltaTime; }
    public class GameObject { public bool activeInHierarchy = true; }
    public class MonoBehaviour
    {
        public GameObject gameObject = new();
        public void StartCoroutine(IEnumerator routine) => throw new NotSupportedException("探针直接推进实际协程枚举器");
    }
}
namespace ATEditor { public class RouteWindow { public string Tag; } }
namespace Game.GamePlay
{
    public enum HardwareInputType { BasicAttack, Evade }
    public enum CommandPhase { Started }
    public enum RouteEventType { SwitchIn }
    public enum RouteArbitrationTiming { Deferred, Immediate }
    public enum RouteSingleModifierCheckTiming { EveryFrameInWindow }
    public enum ExecuteEvent { None }
    public enum ExecuteTarget { None }
    public interface ICommandPayload { }
    public interface IInputProvider { UnityEngine.Vector2 GetMovementDirection(); bool HasMoveInput(); }
    public sealed class CharacterCommand
    {
        public long Id, BufferOrder; public ICommandPayload Payload; public float Timestamp; public bool IsConsumed;
    }
    public sealed class InputPayload : ICommandPayload
    {
        public HardwareInputType InputType; public CommandPhase Phase; public UnityEngine.Vector2 DirectionSnapshot; public bool HasMovementInput;
    }
    public sealed class SystemEventPayload : ICommandPayload { public RouteEventType EventType; public float StartTime; }
    public class ActionConfigAsset { }
    public class ActionTransitionInfo { }
    public class ActionEventInfo { public Action OnActionStart, OnActionComplete, OnActionInterrupt; }
    public class ActionPlayInfo { public ActionConfigAsset ActionConfig; public ActionTransitionInfo TransitionInfo; public ActionEventInfo EventInfo; }
    public class CharacterActionPlayInfo : ActionPlayInfo, ICommandPayload
    {
        public long CommandId; public string RouteTag; public object RouteSource; public ICommandPayload SourcePayload;
    }
    public sealed class DirectAssetPayload : CharacterActionPlayInfo
    {
        public DirectAssetPayload() { }
        public DirectAssetPayload(ActionConfigAsset asset, float fade, float start, Action complete, Action interrupt, Action onStart) { ActionConfig = asset; }
    }
    public interface ISkillCostHandler { }
    public class ActionRoute
    {
        public ActionConfigAsset ExecuteAction; public ExecuteEvent RouteExecuteEvent; public ExecuteTarget ExecuteType; public int Priority; public RouteArbitrationTiming ArbitrationTiming;
        public bool IsValid() => true;
        public bool Evaluate(CharacterCommand command, ATEditor.RouteWindow window, CharacterEntity actor, ISkillCostHandler handler, RouteSingleModifierCheckTiming timing) => true;
    }
    public sealed class LifecycleRuntimeData { public bool IsDead; }
    public sealed class ProbeDataModule { public T Get<T>() where T : new() => new(); }
    public sealed class ProbeClock { public float DeltaTime; }
    public class CharacterEntity { public ProbeDataModule DataModule = new(); public ProbeClock Clock = new(); }
    public sealed class HitPipelineContext { public CharacterEntity Attacker, Victim; public int CurrentHitIndex, TotalHitCount; public void ResetPerHitState() { } }
    public sealed class HitPipeline
    {
        public int Hits, Releases; public void Execute(HitPipelineContext context) => Hits++; public void ReleaseContext(HitPipelineContext context) => Releases++;
    }
}
