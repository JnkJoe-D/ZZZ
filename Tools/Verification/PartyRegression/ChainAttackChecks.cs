using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using MServer.Online;
using Game.Online.Protocol;
using Google.Protobuf;

internal static class ChainAttackChecks
{
    internal static void Run(PartyActionCatalog source, Dictionary<int, int> levels, Action<bool, string> check)
    {
        // 正式动作与隔离窗口用例分开，避免模拟动作掩盖角色漏配或双向选择失败。
        if (source.HasChainActions)
        {
            Published(1, 2, 140410, 141420, 5, 1850000);
            Published(2, 1, 141410, 140420, 6, 3350000);
        }

        void Published(int from, int to, int heavyId, int skill, int hits, int recovery)
        {
            var simulation = new WorldSimulation(partyCatalog: source);
            var party = simulation.Spawn(1, new ControlSessions.Admission(
                "1", new ControlSessions.Session(), 1, from, levels)).Party!;
            var other = simulation.Spawn(2, new ControlSessions.Admission(
                "2", new ControlSessions.Session(), 2, to, levels)).Party!;
            var heavy = source.Definition(from).Actions.Select(source.Action).Single(x => x.Data.Number("id") == heavyId);
            var sample = heavy.Hits.Samples.Last(s => s.IsHeavyHit);
            var resources = new PartySkillResources(source, new[] { from, to }, levels);
            resources.Modify(from, 300, -6);
            check(!resources.CanCommit(from, heavyId) && resources.Snapshot(to)[300] == 0,
                $"正式图 {heavyId} 喧响不足不能获得支援点");
            resources.Modify(from, 150, 3000);
            if (!resources.CanCommit(from, heavyId)) throw new InvalidOperationException("终结技未能发动");
            resources.Commit(from, heavyId);
            check(resources.Snapshot(to)[300] == 1 && resources.Snapshot(from)[150] == 0,
                $"正式图 {heavyId} 发动回复全队一点支援且扣除喧响");
            var authority = source.CreateParty(from, levels);
            authority.ModifyResource(from, 300, -6);
            string chain = source.Definition(to).Data.Text("chainAttackActionGuid");
            check(authority.TryCommitChain(to, source.Root(to), chain, 0) &&
                !authority.TryCommitChain(to, source.Root(to), chain, 0) &&
                authority.Resources(from)[300] == 1 && authority.Resources(to)[300] == 1 && other.Active.Resources[300] == 6,
                $"正式图 {skill} 连携回复一次，重复、另一队不受影响");
            var enemy = new WorldEnemy(source, () => 905);
            int effect = sample.EffectId;
            double Daze(int id) => source.HitEffects[id].Items("effects")
                .Where(e => e.Number("AttrId") == 310 && e.Number("EffectTarget") == 1)
                .Sum(e => e.Real("Value")) / source.Enemy.Real("maxDaze");
            enemy.Apply(1, from, 1, heavyId, sample, 1, 0, authority, Vector2.UnitY);
            check(Daze(effect) > 0 && Math.Abs(enemy.Pose().EnemyClock.DazeRatio - Math.Min(1, 3 * Daze(effect))) < .00001,
                $"正式图 {heavyId} 直接命中失衡为表值三倍");
            // 拉近测试怪物与队伍的距离，让反制路径使用真实攻击样本。
            foreach (var weight in new[] { "ParryLight", "ParryHeavy" })
            {
                var attacker = new WorldEnemy(source, () => 906);
                var pos = attacker.Pose();
                var team = new WorldPartyActor(101, from, levels, source, 0, pos.X);
                for (uint i = 1; i <= 40; i++)
                {
                    team.ApplyPose(new WorldPartyPoseSample { Role = from, Sequence = i,
                        PlacementGeneration = team.Active.Placement.Generation, X = pos.X, Z = pos.Z * i / 40 }, i);
                }
                attacker.Step(40, 2000, new[] { team });
                int counter = source.Definition(from).Data.Field("assistConfig").Field(weight).Number("HitEffectId");
                attacker.Counter(attacker.EntityId, counter, team);
                check(Daze(counter) > 0 && Math.Abs(attacker.Pose().EnemyClock.DazeRatio - Daze(counter)) < .00001,
                    $"正式图 {from} {weight} 反制失衡保持原值");
            }
            // 注入已命中的末击，不改正式失衡阈值、角色表、动作和时间配置。
            for (int n = 1; n <= 10 && simulation.ChainWindow == null; n++)
            {
                party.Chains!.Queue(party, from, party.Active.Instance, heavy.Guid, sample, 0, Vector2.UnitY);
                simulation.Step(n * 50);
            }
            var choice = simulation.ChainWindow;
            check(choice != null && choice.OwnerEntity == party.EntityId &&
                choice.Candidates.SequenceEqual(new[] { to }) && choice.DeadlineTick - choice.StartTick == 48,
                $"正式图 {from} → {to} 只有本队后台候选，限制 48 tick");
            var result = simulation.ChooseChain(1, choice!.Id, choice.EnemyEntity, to, (long)simulation.Tick * 50);
            check(party.Active.Resources[300] == 6, $"正式图 {skill} 支援点不超过六点");
            var action = source.Action(party.Active.ActionGuid);
            check(result == ChainOutcome.Selected && party.ActiveRole == to && action.Data.Number("id") == skill &&
                party.Members.Count(m => m.Visible) == 1 && !party.Members.Single(m => m.Role == from).ExitPlaying &&
                other.ActiveRole == to && simulation.ChainWindow == null,
                $"正式图 {skill} 切入正确，无合轴时原前台立即退场");
            var spot = party.Active.Placement;
            var target = simulation.DescribeCombatTarget()!;
            double dx = target.X - spot.X, dz = target.Z - spot.Z;
            var facing = spot.Yaw * Math.PI / 180;
            var turns = action.Data.Items("clips").Where(c => c.Text("type") == "RotationClip").ToArray();
            var turn = turns.Single(c => c.Number("startUs") == 0);
            if (skill == 140420)
            {
                var handoff = turns.Single(c => c.Number("startUs") > 0);
                var settings = handoff.Field("data");
                check(handoff.Number("startUs") > action.Hits.Samples.Max(s => s.Time) &&
                    handoff.Number("startUs") < recovery && settings.Number("referenceDirection") == 6 &&
                    settings.Number("updateFrequency") == 0 && settings.Number("rotationMode") == 1 &&
                    settings.Field("localRotationOffset").Real("y") == 180,
                    "艾莲末次命中后、后摇开放前相对转身一次");
                var targets = action.Data.Items("routes").SelectMany(route => route.Items("targets"))
                    .Select(item => item.Text("Action")).ToHashSet();
                var fades = source.Definition(to).Data.Items("actions")
                    .Where(a => targets.Contains(a.Text("guid")) &&
                        a.Items("motionBlends").Any(b => b.Number("startUs") == 0 && b.Number("fadeUs") > 0))
                    .Select(a => a.Text("guid")).ToArray();
                check(fades.Length > 0 && fades.All(guid => action.Data.Items("transitions")
                    .Any(edge => edge.Text("target") == guid && edge.Number("blendUs", -1) == 0)),
                    "艾莲连携退出时不混入已失去视觉补偿的旧姿势");
            }
            var data = turn.Field("data");
            var previous = party.Members.Single(m => m.Role == from).Pose;
            double ax = target.X - previous.X, az = target.Z - previous.Z;
            check(Math.Abs(double.Hypot(dx, dz) - source.Data.Field("assistEntry").Real("radius")) < .001 &&
                Math.Abs(ax * dz - az * dx) > double.Hypot(ax, az) * .5 &&
                (dx * Math.Sin(facing) + dz * Math.Cos(facing)) / double.Hypot(dx, dz) > .9999 &&
                party.VisiblePoses.Concat(other.VisiblePoses).Where(p => p.EntityId != party.EntityId || p.PartyRole != to)
                    .All(p => double.Hypot(p.X - spot.X, p.Z - spot.Z) > .78) &&
                turn.Number("startUs") == 0 && data.Number("updateFrequency") == 0 &&
                data.Number("rotationMode") == 1 && data.Number("referenceDirection") == 2,
                $"正式图 {skill} 环绕目标避让队员，首帧立即面向目标");
            var role = source.Definition(to).Data;
            check(action.Hits.Samples.Count == hits && action.Hits.Samples.Last().IsHeavyHit &&
                action.Hits.Samples.Take(hits - 1).All(s => !s.IsHeavyHit) &&
                PartyDefense.At(source, role, action, 0).Interception == PartyHitOutcome.Invincible &&
                PartyDefense.At(source, role, action, recovery - 1).Interception == PartyHitOutcome.Invincible &&
                PartyDefense.At(source, role, action, recovery).Interception == PartyHitOutcome.Hit,
                $"正式图 {skill} 含 {hits} 段且主段无敌，收招解除保护");
            for (int i = 0; i < 20; i++) simulation.Step(((long)simulation.Tick + 1) * 50);
            check(party.Members.Single(m => m.Visible).Role == to && simulation.ChainWindow == null,
                $"正式图 {skill} 原失衡轮次不重复开窗");
        }

        // 只在内存中复制非循环动作做选择入口。跳过碰撞取样，从服务端已命中的样本开始。
        var graph = JsonNode.Parse(source.Data.GetRawText())!;
        // 最后的击杀场景要用先前一击的扣血反推目标血量，排除两次抽样不同的影响。
        foreach (var role in graph["roles"]!.AsArray()) role!["baseStats"]!["crit_rate_base"] = 0;
        graph["enemy"]!["maxDaze"] = 1;
        graph["enemy"]!["stun"]!["seconds"] = 15;
        graph["chainWindowUs"] = 2_400_000;
        graph["chainEnemyScalePermille"] = 50;
        var qingYi = graph["roles"]!.AsArray().Single(r => r!["characterDefinitionId"]!.GetValue<int>() == 2)!;
        var actions = qingYi["actions"]!.AsArray();
        var entry = actions.Single(a => a!["id"]!.GetValue<int>() == 141140)!.DeepClone();
        const string guid = "80c41e4fff154b989048feec90cba145";
        entry["guid"] = guid;
        actions.Add(entry);
        qingYi["chainAttackActionGuid"] = guid;
        var catalog = new PartyActionCatalog(Encoding.UTF8.GetBytes(graph.ToJsonString()));
        var ellen = catalog.Definition(1).Actions.Select(catalog.Action).ToDictionary(a => a.Data.Number("id"));
        check(ellen[140230].Hits.Samples.Single().IsHeavyHit && !ellen[140140].Hits.Samples.Any(s => s.IsHeavyHit),
            "片段重击资格能区分特殊技和普攻起手");

        (WorldSimulation World, WorldPartyActor A, WorldPartyActor B) Spawn(bool solo = false)
        {
            var sim = new WorldSimulation(partyCatalog: catalog);
            WorldPartyActor Join(int peer) => sim.Spawn(peer, new ControlSessions.Admission(
                peer.ToString(), new ControlSessions.Session(), peer, 1,
                solo ? new Dictionary<int, int> { [1] = 1 } : levels)).Party!;
            return (sim, Join(1), Join(2));
        }

        void Hit(WorldPartyActor party, int offset = 0, int action = 140230)
        {
            var asset = ellen[action];
            party.Chains!.Queue(party, 1, party.Active.Instance, asset.Guid, asset.Hits.Samples.Single(), offset, Vector2.UnitY);
        }

        var (world, a, b) = Spawn();
        Hit(a, 0, 140140);
        world.Step(50);
        check(world.ChainWindow == null && world.EnemyStunRemainingUs == 15_000_000, "普通段打满只进失衡");
        Hit(b, 900);
        Hit(a, 900);
        world.Step(100);
        var window = world.ChainWindow!;
        check(window.OwnerEntity == a.EntityId && window.Candidates.SequenceEqual(new[] { 2 }) &&
            window.DeadlineTick == window.StartTick + 48, "同偏移按实体序仲裁，双人队只给一个候选");
        var ownerMessage = WorldHost.OwnerMessage(a.EntityId, window, ChainOutcome.Opened, 0)!;
        var received = WorldChainState.Parser.ParseFrom(ownerMessage.ToByteArray());
        check(received.OwnerEntity == a.EntityId && received.WindowId == window.Id &&
            received.Candidates.SequenceEqual(new[] { 2 }) && received.Status == ChainStatus.Opened &&
            WorldHost.OwnerMessage(b.EntityId, window, ChainOutcome.Opened, 0) == null,
            "可靠选人消息只给所有者，序列化保留候选与窗口");
        WorldEnemyClock Clock() => world.Snapshot().Actors.Single(p => p.EntityId == window.EnemyEntity).EnemyClock;
        var opened = Clock();
        var startPhase = a.Active.Pose.PartyPhaseUs;
        check(opened.ScalePermille == 50 && opened.ObservedTick == window.StartTick &&
            opened.SlowUntilTick == window.DeadlineTick &&
            world.Snapshot().Actors.Where(p => p.EntityId != window.EnemyEntity).All(p => p.EnemyClock == null),
            "只有目标怪物的位姿携带慢放时间");
        ChainOutcome Choose(int peer, int? role) =>
            world.ChooseChain(peer, window.Id, window.EnemyEntity, role, (long)world.Tick * 50);
        check(Choose(2, null) == ChainOutcome.Rejected && Choose(2, 2) == ChainOutcome.Rejected &&
            Choose(1, 1) == ChainOutcome.Rejected && world.ChainWindow == window, "越权和无效候选不改变窗口");
        long remaining = world.EnemyStunRemainingUs;
        float hp = world.DescribeCombatTarget()!.Hp;
        Hit(b);
        for (int i = 1; i <= 20; i++) world.Step(100 + i * 50);
        float damage = hp - world.DescribeCombatTarget()!.Hp;
        check(damage > 0 && world.ChainWindow == window &&
            remaining - world.EnemyStunRemainingUs == 50_000, "B 重击扣血，A 窗口内怪物一秒推进 50 ms");
        check(Clock().ClockUs - opened.ClockUs == 50_000 &&
            Clock().StunEndUs - Clock().ClockUs == world.EnemyStunRemainingUs,
            "观察端动画和失衡剩余时间来自同一时钟");
        check(a.Active.Pose.PartyDelayUs == 950000 && a.Active.Pose.PartyPhaseUs - startPhase == 50000 &&
            b.Active.Pose.PartyDelayUs == 0 && a.Members.Single(m => m.Role == 2).Pose.PartyDelayUs == 0,
            "开窗一秒仅触发者前台和目标推进 50 ms，另一队及后台不扣时");
        WorldPartyActionState? switched = null;
        a.ActionChanged += state => switched = state;
        check(Choose(1, 2) == ChainOutcome.Selected && a.ActiveRole == 2 && a.Active.ActionGuid == guid &&
            Choose(1, 2) == ChainOutcome.Rejected && world.ChainWindow == null, "选择只提交一次并进入专用动作");
        check(switched?.SwitchIncoming?.SwitchOutcome == PartySwitchOutcome.ChainAttack &&
            switched.SwitchIncoming.ActionGuid == guid && Clock().ScalePermille == 1000 &&
            Clock().SlowUntilTick == 0, "连携切出和切入同包确认，时间倍率即时恢复");
        Hit(b);
        world.Step(1150);
        check(world.ChainWindow == null && remaining - world.EnemyStunRemainingUs == 100_000,
            "选择后下一个 tick 正常推进，同轮不再开窗");

        (world, a, b) = Spawn();
        Hit(a);
        world.Step(50);
        window = world.ChainWindow!;
        for (int i = 2; i <= 49; i++) world.Step(i * 50);
        long lost = a.Active.Pose.PartyDelayUs;
        int phase = a.Active.Pose.PartyPhaseUs;
        world.Step(2500);
        check(lost == 2280000 && a.Active.Pose.PartyDelayUs == lost &&
            a.Active.Pose.PartyPhaseUs == phase + 50000 && world.ChainWindow == null,
            "48 个慢放步到期后角色恢复原速，不追补已扣时间");
        Hit(a, 0, 140140);
        world.Step(2550);
        check(world.ChainWindow == null, "超时后普通段不会重开连携");
        Hit(a);
        world.Step(2600);
        check(world.ChainWindow is { } retry && retry.Id != window.Id && retry.StunRound == window.StunRound &&
            retry.DeadlineTick == retry.StartTick + 48 && Choose(1, 2) == ChainOutcome.Rejected,
            "超时保留同轮次数，下一次重击开启新窗口，原窗口选择已失效");
        window = world.ChainWindow!;
        check(Choose(1, 2) == ChainOutcome.Selected, "重开后允许实际发动连携");
        Hit(b);
        world.Step(2650);
        check(world.ChainWindow == null, "实际发动后本轮次数才耗尽");

        (world, a, b) = Spawn();
        Hit(a, 800);
        Hit(b, 100);
        world.Step(50);
        window = world.ChainWindow!;
        check(window.OwnerEntity == b.EntityId && Choose(2, null) == ChainOutcome.Declined &&
            world.ChainWindow == null && b.ActiveRole == 1, "较早重击直接打满优先，主动放弃不切人");
        Hit(a);
        world.Step(100);
        check(world.ChainWindow is { } reopened && reopened.OwnerEntity == a.EntityId &&
            reopened.StunRound == window.StunRound, "放弃不扣次数，同轮另一队重击也能重新触发");

        (world, a, b) = Spawn();
        Hit(a);
        world.Step(50);
        window = world.ChainWindow!;
        world.TryRemove(1, out _);
        for (int i = 2; i <= 48; i++) world.Step(i * 50);
        check(world.ChainWindow == window, "所有者断开不提前释放");
        world.Step(2450);
        check(world.ChainWindow == null && world.EnemyStunRemainingUs == 14_880_000 &&
            Choose(2, 2) == ChainOutcome.Rejected, "截止 tick 结完 48 个慢放步，旧选择失效");

        (world, a, b) = Spawn();
        Hit(a);
        world.Step(50);
        window = world.ChainWindow!;
        world.TryRemove(1, out _);
        world.Step(100);
        var stranger = world.Spawn(3, new ControlSessions.Admission("3", new ControlSessions.Session(), 3, 1, levels));
        check(world.ChainWindow?.OwnerEntity != stranger.EntityId && Choose(3, null) == ChainOutcome.Rejected,
            "不同账号入场不继承窗口");
        var rejoined = world.Spawn(4, new ControlSessions.Admission("4", new ControlSessions.Session(), 1, 1, levels));
        check(world.ChainWindow?.OwnerEntity == rejoined.EntityId &&
            world.ChainWindow.DeadlineTick == window.DeadlineTick && Choose(4, null) == ChainOutcome.Declined,
            "同账号同前台恢复窗口，不延长原截止时间");
        (world, a, b) = Spawn(true);
        Hit(a);
        world.Step(50);
        check(world.ChainWindow == null, "无后台候选不减速");

        graph["enemy"]!["hp"] = damage * 1.5f;
        graph["enemy"]!["respawnSeconds"] = .05;
        catalog = new PartyActionCatalog(Encoding.UTF8.GetBytes(graph.ToJsonString()));
        (world, a, b) = Spawn();
        Hit(a);
        world.Step(50);
        window = world.ChainWindow!;
        Hit(b);
        world.Step(100);
        check(world.DescribeCombatTarget()!.Hp == 0 && world.ChainWindow == window &&
            Choose(1, 2) == ChainOutcome.Rejected, "B 击杀仍保留窗口，禁止向死亡目标出招");
        world.Step(150);
        check(world.DescribeCombatTarget()!.EntityId != window.EnemyEntity &&
            Choose(1, 2) == ChainOutcome.Rejected && Choose(1, null) == ChainOutcome.Declined,
            "旧窗口不能操作重生怪物，所有者仍可放弃");
    }
}
