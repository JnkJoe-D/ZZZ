using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Online.Protocol;
using Google.Protobuf;
using MServer.Online;

internal static class DirectDamageChecks
{
    internal static void Run(PartyActionCatalog source, Dictionary<int, int> levels, Action<bool, string> check)
    {
        var stats = PartyRoleStats.AtLevel(source.Definition(1).Data.GetProperty("baseStats"), 1);
        var normal = source.HitEffects[1040000].Items("effects").Single(e => e.Number("EffectType") == 1);
        var target = new PartyDirectDamage.Target(20, 0, 0, false);
        var hit = PartyDirectDamage.Resolve(stats, normal, target, 0, 99999, .05);
        check(!hit.Critical && hit.Element == 1 && hit.RemainingHp == 99392 &&
            Math.Abs(hit.Theory - 850 * 50d / 70) < 1e-6, "一级物理普攻按等级系数计算，等于暴击率不暴击");
        hit = PartyDirectDamage.Resolve(stats, normal, target, 0, 99999, .049);
        check(hit.Critical && hit.RemainingHp == 99088, "暴击乘区后只取整一次");
        var bonus = JsonSerializer.SerializeToElement(new { Value = 1, DamageBonus = .2, DamageElement = 4, CanCrit = false });
        hit = PartyDirectDamage.Resolve(stats with { PenRate = .5, PenValue = 10 }, bonus,
            target with { Resistance = .2, Stunned = true }, 25, 5000, 0);
        check(!hit.Critical && hit.EffectiveDefense == 0 && hit.RemainingHp == 3470,
            "无暴击资格，增伤、穿透、抗性、超额电压与失衡分别生效");
        check(PartyDirectDamage.Resolve(stats, normal, target with { Resistance = 1 }, 0, 10, 0).RemainingHp == 10 &&
            PartyDirectDamage.Resolve(stats, normal, target with { Defense = 1e8 }, 0, 10, .9).RemainingHp == 9,
            "属性免疫不扣血，非零极低伤害保底一点");
        check(PartyDirectDamage.Daze(1, 110, 25, 0, false) == 3.375 &&
            PartyDirectDamage.Daze(1, 220, 0, .5, false) == 3 &&
            PartyDirectDamage.Daze(20, 220, 25, .5, true) == 20, "攻击叠加冲击力与电压，招架维持固定值");

        var graph = JsonNode.Parse(source.Data.GetRawText())!;
        graph["enemy"]!["maxDaze"] = 1;
        graph["enemy"]!["hp"] = 1000;
        foreach (var member in graph["roles"]!.AsArray()) member!["baseStats"]!["crit_rate_base"] = 1;
        var map = new PartyActionCatalog(Encoding.UTF8.GetBytes(graph.ToJsonString()));
        var enemy = new WorldEnemy(map, () => 99);
        var party = map.CreateParty(2, levels);
        var sample = map.Definition(2).Actions.Select(map.Action).Single(a => a.Data.Number("id") == 141130).Hits.Samples.First();
        var events = new List<WorldCombatHit>();
        enemy.Hit += message => events.Add(WorldCombatHit.Parser.ParseFrom(message.ToByteArray()));
        enemy.Apply(1, 2, 1, 141130, sample, 1, 0, party, Vector2.UnitY);
        check(enemy.LastSettlement is { Damage.StunFactor: 1 } && enemy.CanChain &&
            events.Count == 1 && events[0] is { DamageElement: 4, Critical: true, SourceRoleId: 2, Damage: 911, RemainingHp: 89 },
            "致失衡首段无易伤，协议保留电属性、暴击、来源和真实扣血");
        var electric = events[0];
        enemy.Apply(1, 2, 2, 141130, sample, 2, 0, party, Vector2.UnitY);
        check(enemy.LastSettlement is { Damage.StunFactor: 1.5 } && events.Count == 2 &&
            events[1] is { Damage: 89, RemainingHp: 0, TargetRevision: 2 }, "失衡后下一段增伤，致死只广播剩余血量");

        // 同一账号的后台艾莲命中，归属不能被前台青衣覆盖。
        WorldCombatHit Strike(int role, int actionId)
        {
            var fresh = new WorldEnemy(map, () => 100 + actionId);
            var strike = map.Definition(role).Actions.Select(map.Action)
                .Single(a => a.Data.Number("id") == actionId).Hits.Samples.First();
            WorldCombatHit? received = null;
            fresh.Hit += message => received = message;
            fresh.Apply(1, role, 3, actionId, strike, 3, 0, party, Vector2.UnitY);
            return received ?? throw new InvalidOperationException($"动作 {actionId} 未产生扣血");
        }

        var ice = Strike(1, 140200);
        var physical = Strike(1, 140170);
        check(ice is { SourceRoleId: 1, DamageElement: 3, Critical: true, Damage: 911, HitEffectId: 1040003 } &&
            physical is { SourceRoleId: 1, DamageElement: 1, Critical: true, Damage: 911, HitEffectId: 1040002 },
            "艾莲后台冰伤和普通第三段保留实际来源与各自属性");
        check(Strike(2, 141210) is { SourceRoleId: 2, DamageElement: 1, HitEffectId: 1050150 },
            "青衣冲刺使用本角色物理命中，不混入冰伤");

        // 可选输出给 Unity 的反序列化与网格采样，使用真实服务端事件。
        if (Environment.GetEnvironmentVariable("ZZZ_DAMAGE_FIXTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var message in new[] { physical, electric, ice })
                File.WriteAllBytes(Path.Combine(folder, $"element-{message.DamageElement}.bin"), message.ToByteArray());
        }
    }
}
