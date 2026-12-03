using Game.Editor.Workbench;
using Game.Editor.Workspace;
using Game.GamePlay;
using System.Text.Json;

WorkbenchCharacterContext Context(IEnumerable<TimelineAssetIndexItem> timelines) => new(new SharedWorkspaceDefinition(), new EffectiveWorkbenchConfig(), null, null, timelines);
var empty = Context(Array.Empty<TimelineAssetIndexItem>());
var duplicatePlan = ChangePlanner.PlanActionGeneration(empty, new[] {
    new SkillTableItem { SkillId=1, SkillName="Attack" },
    new SkillTableItem { SkillId=2, SkillName="Ellen_Attack" }
});
if (duplicatePlan.Items.Count != 2 || duplicatePlan.Items[0].TargetPath != duplicatePlan.Items[1].TargetPath || duplicatePlan.Items.Any(i => i.HasBlockingConflict)) throw new Exception("Duplicate target observation changed");
var matching = Context(new[] {
    new TimelineAssetIndexItem("j", "ProbeJson/Ellen_Action_Attack.json", true),
    new TimelineAssetIndexItem("s", "ProbeSO/Ellen_Action_Attack.asset", false)
});
var unbound = new ActionAssetIndexItem("a", "ProbeOnlyAssets/Ellen_Action_Attack.asset", new ActionConfigAsset { Name="Ellen_Action_Attack" });
var diagnosis = ActionTimelineMatcher.DiagnoseMatch(unbound, matching);
var bindPlan = ChangePlanner.PlanTimelineRebind(matching, new[] { unbound });
if (diagnosis.Status != ActionTimelineMatchStatus.FullyMatched || diagnosis.CanAutoRepair || bindPlan.Items[0].ConflictStatus != ChangeConflictStatus.SourceNotFound) throw new Exception("Binding observation changed");
var ambiguous = Context(new[] {
    new TimelineAssetIndexItem("j2", "ProbeJson/Alpha_Attack.json", true),
    new TimelineAssetIndexItem("s2", "ProbeSO/Beta_Attack.asset", false)
});
var mixedPlan = ChangePlanner.PlanActionGeneration(ambiguous, new[] { new SkillTableItem { SkillId=3, SkillName="Attack" } });
if (mixedPlan.Items[0].MatchedJsonPath == "" || mixedPlan.Items[0].MatchedSoPath == "") throw new Exception("Mixed match observation changed");
Console.WriteLine(JsonSerializer.Serialize(new {
    duplicate = new { targets = duplicatePlan.Items.Select(i => i.TargetPath), statuses = duplicatePlan.Items.Select(i => i.ConflictStatus.ToString()) },
    binding = new { unbound.IsFullyLinked, diagnosis = diagnosis.Status.ToString(), diagnosis.CanAutoRepair, planStatus = bindPlan.Items[0].ConflictStatus.ToString() },
    mixed = new { mixedPlan.Items[0].MatchedJsonPath, mixedPlan.Items[0].MatchedSoPath }
}, new JsonSerializerOptions { WriteIndented=true }));
