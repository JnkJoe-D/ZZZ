using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Game.Online.Protocol;
using Google.Protobuf;
using MServer.Online;

internal static class AnomalyChecks
{
    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        var stats = new PartyRoleStats(100, 100, 0, 110)
        {
            Level = 1, AnomalyMastery = 100, AnomalyProficiency = 100, StunMultiplier = 1.5
        };
        var state = new EnemyAnomaly();
        EnemyAnomaly.Reaction Hit(int element, double points, int actor = 1, bool heavy = false,
            double mastery = 100, double proficiency = 100, double resist = 0)
        {
            var owner = new EnemyAnomaly.Source(actor, element == 4 ? 2 : 1, 1, 1, "fixture", 1);
            var result = new PartyDirectDamage.Result(element, 0, true, 100, 1, 1.5, 0, 1, 1, 1, 150, 900);
            return state.Hit(owner, stats with { AnomalyMastery = mastery, AnomalyProficiency = proficiency },
                result, points, new PartyDirectDamage.Target(0, 0, 0, false, resist), heavy);
        }
        WorldEnemyClock Clock()
        {
            var clock = new WorldEnemyClock();
            state.Snapshot(clock);
            return WorldEnemyClock.Parser.ParseFrom(clock.ToByteArray());
        }

        check(Clock().LastDamageElement == 0, "初始快照没有最近命中");
        Hit(3, 100, resist: 1);
        check(Clock().IceBuildup == 0, "积蓄免疫不填槽");
        Hit(3, 30, mastery: 200);
        Hit(4, 40);
        check(Clock() is { IceBuildup: .6f, ElectricBuildup: .4f }, "掌控影响积蓄，冰电分槽");
        check(Clock().LastDamageElement == 4, "双槽同时非空时聚焦最近直伤，不选择更高槽");
        Hit(1, 0);
        check(Clock() is { LastDamageElement: 1, IceBuildup: .6f, ElectricBuildup: .4f },
            "物理切换读数但不清除冰电进度");
        check(Hit(3, 80, 2, proficiency: 200).Applied && state.Frozen, "第二人填满触发冻结");
        var shatter = Hit(1, 0, heavy: true);
        check(Clock().LastDamageElement == 1, "碎冰追加不抢占物理直伤的读数");
        check(shatter.FollowUp is { Kind: AnomalyDamageKind.Shatter, Damage: 700, Owner.Entity: 2 } &&
            !state.Frozen && state.Frostbite, "碎冰按实际 60/40 加权，截掉溢出，霜寒仍在");
        state.Advance(2_000_000, false, out _);
        var cross = Hit(4, 60);
        check(cross.Applied && cross.Disorder.Kind == AnomalyDamageKind.Disorder &&
            cross.Disorder.Element == 3 && Math.Abs(cross.Disorder.Damage - 714) < .001 &&
            cross.FollowUp == default && Clock().ActiveAnomaly == 4, "冰转电按旧冰剩余八秒结算，碎冰不重复");
        check(Hit(1, 0).FollowUp.Damage == 125 && Hit(1, 0).FollowUp == default,
            "感电由后续命中触发，同一秒至多一次");
        state.Advance(1_000_000, false, out _);
        check(Hit(1, 0).FollowUp.Kind == AnomalyDamageKind.Shock, "感电间隔结束后可再次触发");
        cross = Hit(3, 100);
        check(cross.Disorder is { Element: 4, Damage: 1575 } && cross.FollowUp == default &&
            state.Frozen, "电转冰按原感电九秒结算，不额外多跳感电");
        state.Advance(3_999_999, false, out var step);
        var timed = state.Advance(1, true, out var last);
        check(step == 0 && last == 0 && timed is { Kind: AnomalyDamageKind.Shatter, Damage: 750 } &&
            !state.Frozen && state.Frostbite, "自然解冻只结算一次，按结算时失衡计算");
        state.Advance(6_000_000, false, out step);
        check(step == 6_000_000 && !state.Frostbite && Clock().ActiveAnomaly == 0, "霜寒独立到期");
        state = new EnemyAnomaly();
        Hit(4, 100);
        check(!Hit(4, 100).Applied && Clock().ElectricBuildup == 1, "同属性冷却期保留满槽");
        state.Advance(3_000_000, false, out _);
        var refresh = Hit(4, 1);
        check(refresh.Applied && refresh.Disorder == default && Clock().AnomalyRemainingRatio == 1,
            "同属性刷新不触发紊乱");

        // 改内存副本，固定首击触发后自然碎冰致死。角色、技能和协议均取正式图。
        var graph = JsonNode.Parse(map.Data.GetRawText())!;
        graph["enemy"]!["hp"] = 1000;
        graph["enemy"]!["respawnSeconds"] = .05;
        foreach (var member in graph["roles"]!.AsArray()) member!["baseStats"]!["crit_rate_base"] = 0;
        var group = graph["hitEffects"]!.AsArray().Single(row => row!["id"]!.GetValue<int>() == 1040003)!;
        group["effects"]![0]!["AnomalyBuildup"] = 100;
        var catalog = new PartyActionCatalog(Encoding.UTF8.GetBytes(graph.ToJsonString()));
        long id = 100;
        var enemy = new WorldEnemy(catalog, () => ++id);
        var events = new List<WorldCombatHit>();
        enemy.Hit += message => events.Add(WorldCombatHit.Parser.ParseFrom(message.ToByteArray()));
        var sample = catalog.Definition(1).Actions.Select(catalog.Action).Single(a => a.Data.Number("id") == 140200)
            .Hits.Samples.First();
        enemy.Apply(1, 1, 1, 140200, sample, 0, 0, catalog.CreateParty(1, levels), Vector2.UnitY);
        var joined = WorldActorInfo.Parser.ParseFrom(enemy.DescribeActor().ToByteArray());
        check(joined.Pose.EnemyClock is { Frozen: true, ActiveAnomaly: 3, LastDamageElement: 3, IceBuildup: 0 } &&
            events.Single() is { AppliedAnomaly: true, Damage: 607 }, "入场快照保留冻结，不重播命中");
        enemy.Step(80, 4000, Array.Empty<WorldPartyActor>());
        check(!enemy.Alive && events.Count == 2 && events[1] is
            { Damage: 393, RemainingHp: 0, TargetRevision: 2, AnomalyKind: AnomalyDamageKind.Shatter,
              Critical: false, AppliedAnomaly: false }, "碎冰致死按剩余血量截断，不递归触发");
        var fixtures = Environment.GetEnvironmentVariable("ZZZ_DAMAGE_FIXTURES");
        if (!string.IsNullOrEmpty(fixtures))
        {
            Directory.CreateDirectory(fixtures);
            File.WriteAllBytes(Path.Combine(fixtures, "frozen-clock.bin"), joined.Pose.EnemyClock.ToByteArray());
            File.WriteAllBytes(Path.Combine(fixtures, "freeze.bin"), events[0].ToByteArray());
            File.WriteAllBytes(Path.Combine(fixtures, "shatter.bin"), events[1].ToByteArray());
        }
        var party = new WorldPartyActor(1, 1, levels, catalog, 0, 0);
        enemy.Step(81, 4050, new[] { party });
        check(enemy.Alive && enemy.EntityId == 102 && enemy.Pose().EnemyClock is
            { Frozen: false, ActiveAnomaly: 0, IceBuildup: 0, ElectricBuildup: 0, LastDamageElement: 0 } &&
            events.Count == 2, "重生清除积蓄和旧异常");
    }
}
