using Game.Framework;
using Game.GamePlay;
using System.Text.Json;

var history = new List<string>();
var fsm = new FSMSystem<object>(new object());
fsm.AddState(new StateA(history)); fsm.AddState(new StateB(history)); fsm.AddState(new StateC(history));
fsm.ChangeState<StateA>();
fsm.ChangeState<StateB>();
if (fsm.CurrentState is not StateB || !history.Contains("C.Enter") || history.Contains("C.Exit")) throw new Exception("Reentry observation changed");
var attack = new ActionConfigAsset();
var agent = new TreeActionAgent();
var attackTask = new MonsterAttackTask(agent, attack);
attackTask.Start();
agent.CurrentPlayingAction = attack;
attackTask.RootNode.Clock.Update(0.1f);
agent.CurrentPlayingAction = new ActionConfigAsset(); // 替换当前动作，未提供任何正常完成结果
attackTask.RootNode.Clock.Update(0.1f);
if (attackTask.Result != true) throw new Exception("Attack observation changed");
Console.WriteLine(JsonSerializer.Serialize(new {
    fsm = new { history, current = fsm.CurrentState.GetType().Name, previous = fsm.PreviousState.GetType().Name },
    attackTask = new { resultAfterAssetReplacement = attackTask.Result, observersAfterFinish = attackTask.RootNode.Clock.NumUpdateObservers }
}, new JsonSerializerOptions { WriteIndented=true }));

abstract class ProbeState : IFSMState<object> {
    protected FSMSystem<object> Machine;
    protected readonly List<string> History;
    protected ProbeState(List<string> history) => History=history;
    public void OnInit(FSMSystem<object> machine) => Machine=machine;
    public bool CanEnter() => true; public bool CanExit() => true;
    protected abstract string Label { get; }
    public virtual void OnEnter() => History.Add(Label+".Enter");
    public virtual void OnExit() => History.Add(Label+".Exit");
    public void OnUpdate(float dt) { } public void OnFixedUpdate(float dt) { } public void OnDestroy() { }
}
class StateA(List<string> history) : ProbeState(history) {
    protected override string Label => "A";
    private bool _nested;
    public override void OnExit() { base.OnExit(); if (!_nested) { _nested=true; Machine.ChangeState<StateC>(); } }
}
class StateB(List<string> history) : ProbeState(history) { protected override string Label => "B"; }
class StateC(List<string> history) : ProbeState(history) { protected override string Label => "C"; }
