using System.Collections;
using System.Reflection;
using System.Text.Json;
using Game.GamePlay;

// 这些是缺陷探针，复现当前行为；并非已修复后的回归测试或 Unity 集成测试。
var results = new List<object>();
var oldCommand = CharacterCommandFactory.Create(HardwareInputType.BasicAttack, CommandPhase.Started, null);
var newCommand = CharacterCommandFactory.Create(HardwareInputType.Evade, CommandPhase.Started, null);
var arbitration = new RouteArbitrator();
arbitration.Submit(new RouteCandidate { Command = oldCommand, Priority = 10 });
arbitration.Submit(new RouteCandidate { Command = newCommand, Priority = 10 });
arbitration.TryResolveBest(out var chosen);
results.Add(new { Probe = "same_priority_latest_input", OldOrder = oldCommand.BufferOrder, NewOrder = newCommand.BufferOrder, SelectedOlderCommand = ReferenceEquals(chosen.Command, oldCommand), DefectReproduced = ReferenceEquals(chosen.Command, oldCommand) });

var firstEvent = CharacterCommandFactory.CreateSystemEventCommand(RouteEventType.SwitchIn, 0.1f);
var retainedId = firstEvent.Id;
var retainedCandidate = new RouteCandidate { Command = firstEvent };
var secondEvent = CharacterCommandFactory.CreateSystemEventCommand(RouteEventType.SwitchIn, 0.7f);
results.Add(new { Probe = "cached_command_alias", SameInstance = ReferenceEquals(firstEvent, secondEvent), BeforeId = retainedId, AfterId = retainedCandidate.Command.Id, RetainedStartTime = ((SystemEventPayload)retainedCandidate.Command.Payload).StartTime, DefectReproduced = retainedCandidate.Command.Id != retainedId });

arbitration.Submit(new RouteCandidate { ArbitrationTiming = RouteArbitrationTiming.Immediate });
arbitration.TryResolveBest(out _);
results.Add(new { Probe = "immediate_flag_after_drain", arbitration.HasCandidates, arbitration.HasImmediateCandidate, DefectReproduced = !arbitration.HasCandidates && arbitration.HasImmediateCandidate });

var multiHitMethod = typeof(MultiHitDriver).GetMethod("ExecuteMultiHitRoutine", BindingFlags.Static | BindingFlags.NonPublic)!;
foreach (var fps in new[] { 60, 144 })
{
    var pipeline = new HitPipeline();
    var context = new HitPipelineContext { Attacker = new CharacterEntity(), Victim = new CharacterEntity() };
    context.Attacker.Clock.DeltaTime = 1f / 60f;
    var routine = (IEnumerator)multiHitMethod.Invoke(null, new object[] { pipeline, context, 0.2f, 2 })!;
    var frames = 0;
    while (routine.MoveNext()) { frames++; if (frames > 100) throw new Exception("枚举器未终止"); }
    results.Add(new { Probe = "multihit_render_rate", RenderFps = fps, Frames = frames, ImpliedRealSeconds = (double)frames / fps, pipeline.Hits, pipeline.Releases, Boundary = "模拟每次 MoveNext 为一帧，逻辑时钟最后增量固定为1/60" });
}
var pausedPipeline = new HitPipeline();
var pausedContext = new HitPipelineContext { Attacker = new CharacterEntity(), Victim = new CharacterEntity() };
pausedContext.Attacker.Clock.DeltaTime = 1f / 60f;
var pausedRoutine = (IEnumerator)multiHitMethod.Invoke(null, new object[] { pausedPipeline, pausedContext, 0.2f, 2 })!;
var pausedFrames = 0;
while (pausedRoutine.MoveNext()) { pausedFrames++; if (pausedFrames > 100) throw new Exception("枚举器未终止"); }
results.Add(new { Probe = "multihit_stale_delta_while_logic_paused", LogicClockAdvanced = false, RenderFrames = pausedFrames, pausedPipeline.Hits, DefectReproduced = pausedPipeline.Hits == 2, Boundary = "模拟暂停后不再推进逻辑时钟，但渲染帧继续且保留最后DeltaTime" });
var json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "../../../../probe-results.json"), json);
Console.WriteLine(json);
