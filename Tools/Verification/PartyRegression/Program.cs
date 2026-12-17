using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Nodes;
using MServer.Online;

static void Check(bool ok, string title)
{
    if (!ok) throw new InvalidOperationException(title);
    Console.WriteLine($"PASS {title}");
}
var levels = new Dictionary<int, int> { [1] = 1, [2] = 1 };
if (args.Length == 2 && args[1] == "--anomaly-only")
{
    AnomalyChecks.Run(PartyActionCatalog.Load(args[0]), levels, Check);
    return;
}
if (args.Length == 2 && args[1] == "--damage-only")
{
    DirectDamageChecks.Run(PartyActionCatalog.Load(args[0]), levels, Check);
    return;
}
bool chainOnly = args.Length == 2 && args[1] == "--chain-only";
bool switchOnly = args.Length == 2 && args[1] == "--switch-only";
bool movementOnly = args.Length == 2 && args[1] == "--movement-only";
var map = PartyActionCatalog.Load(chainOnly || switchOnly || movementOnly ? args[0] : args.Single());
if (movementOnly)
{
    MovementChecks.Run(map, levels, Check);
    return;
}
if (!chainOnly && !switchOnly)
{
    DirectDamageChecks.Run(map, levels, Check);
    AnomalyChecks.Run(map, levels, Check);
}
if (!chainOnly) SwitchChecks.Run(map, levels, Check);
if (switchOnly) return;
if (chainOnly)
{
    Check(map.HasChainActions, "正式图已启用连携");
    ChainAttackChecks.Run(map, levels, Check);
    return;
}
var world = new WorldSimulation(partyCatalog: map);
ControlSessions.Admission Admit(int peer) => new(peer.ToString(), new ControlSessions.Session(), peer, 1, levels);
world.Spawn(1, Admit(1));
var originalEnemy = world.DescribeCombatTarget()!;
world.Spawn(2, Admit(2));
world.TryRemove(1, out _);
Check(world.DescribeCombatTarget()?.EntityId == originalEnemy.EntityId,
    "多人同场时新队加入、原队离开不会刷新怪物");
world.TryRemove(2, out _);
Check(!world.DescribeEnemies().Any() && world.DescribeCombatTarget() == null, "空场结束旧战斗");
world.Spawn(3, Admit(3));
var freshEnemy = world.DescribeCombatTarget()!;
Check(freshEnemy.EntityId != originalEnemy.EntityId && freshEnemy.Hp == originalEnemy.MaxHp &&
    freshEnemy.Hp == freshEnemy.MaxHp && freshEnemy.Revision == 0 &&
    world.DescribeEnemies().Single().PartyAction.Resources[10] == freshEnemy.Hp, "空场后重新进入生成满血怪物，入场快照和资源一致");

ChainAttackChecks.Run(map, levels, Check);
EllenChargeChecks.Run(map, levels, Check);
QingYiVoltageChecks.Run(map, levels, Check);
MovementChecks.Run(map, levels, Check);
EvadeChecks.Run(map, levels, Check);
foreach (int id in new[] { 200040, 200050 })
{
    var attack = map.Action(map.Enemy.Items("actions").Single(a => a.Number("id") == id).Text("guid"));
    var phases = attack.Hits.Samples.Select(s => s.Time).Prepend(0).Append(attack.Duration - 1);
    Check(phases.All(t => PartyDefense.At(map, map.Enemy, attack, t) is
        { Resilience: 0, SuperArmor: false, Interception: PartyHitOutcome.Hit }),
        $"联调怪物 {id} 起手、攻击和收招期间韧性为零");
}
WorldPartyActor Spawn() => new(1, 1, levels, map, 300, 0);
var team = Spawn();
var idle = Spawn();
for (ulong tick = 301; tick <= 500; tick++)
{
    team.AdvanceResources(tick);
    team.Step(tick, (long)tick * 50);
}
idle.Step(500, 25000);
Check(team.Members.Concat(idle.Members).All(s => Math.Abs(s.Resources[110] - 52) < 1e-6),
    "前后台 10 秒恢复相同，重复世界步不重复累计");

var party = map.CreateParty(1, levels);
party.ModifyResource(2, 10, -100000);
party.AdvanceResources(2000);
Check(party.Resources(1)[110] == 120 && party.Resources(2)[110] == 40, "前台封顶、死亡停止恢复");
party.ModifyResource(1, 110, -40);
party.AdvanceResources(20);
Check(Math.Abs(party.Resources(1)[110] - 81.2) < 1e-6, "封顶不积攒溢出");
var graph = JsonNode.Parse(File.ReadAllBytes(Path.Combine(args[0], "world-action-graph.json")))!;
graph["enemy"]!["hp"] = 1;
WorldEnemy Enemy() => new(new PartyActionCatalog(System.Text.Encoding.UTF8.GetBytes(graph.ToJsonString())), () => 99);
var enemy = Enemy();
var sources = map.Definition(1).Actions.Select(map.Action).ToArray();
var samples = sources.Single(a => a.Data.Number("id") == 140170).Hits.Samples;
var triple = samples.Where(s => !s.DetectionOnly)
    .GroupBy(s => s.Clip).First(group => group.Count() == 3).ToArray();
var attacker = map.CreateParty(1, levels);
void Strike(PartyHitTimeline.Sample s) => enemy.Apply(1, 1, 10, 140170, s, 11, 0, attacker, Vector2.UnitY);
foreach (var s in triple) Strike(s);
Check(!enemy.Alive && attacker.Resources(1)[110] == 45, "致死首段收益一次，后续两段不再回能");
var other = map.CreateParty(1, levels);
enemy.Apply(2, 1, 1, 140170, triple[0], 11, 0, other, Vector2.UnitY);
Check(other.Resources(1)[110] == 40, "另一队不能从已死亡目标获益");
graph["enemy"]!["specialStats"]!["initial_buffs"] = new JsonArray(9000);
enemy = Enemy();
Strike(triple[0]);
Check(enemy.Alive && attacker.Resources(1)[110] == 45, "无敌不扣血不回能");
enemy = new WorldEnemy(map, () => 101);
foreach (var s in sources.Single(a => a.Data.Number("id") == 140240).Hits.Samples)
    if (!s.DetectionOnly) Strike(s);
Check(attacker.Resources(1)[2000] == 1, "两个片段共享施放收益");
float hp = enemy.Describe().Hp;
var followup = sources.Single(a => a.Data.Number("id") == 140250).Hits.Samples.Single(s => s.EffectId == 1040013);
enemy.Apply(1, 1, 11, 140250, followup, 12, 0, attacker, Vector2.UnitY);
Check(attacker.Resources(1)[2000] == 2 && hp == enemy.Describe().Hp, "纯收益命中");
static long Measure(string name, Func<bool> read)
{
    for (int i = 0; i < 1000; ++i) read();
    var timer = Stopwatch.StartNew();
    long start = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 100000; i++) if (!read()) throw new Exception(name);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
    Console.WriteLine($"{name} 100000 次 {allocated} bytes {timer.Elapsed.TotalMilliseconds:F2} ms");
    return allocated;
}
Check(Measure("快照读生命", () => party.Resources(1)[10] > 0) >
      Measure("定向读生命", () => party.IsAlive(1)), "存活检查分配下降");
