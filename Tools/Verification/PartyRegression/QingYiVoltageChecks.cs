using System.Numerics;
using Game.Online.Protocol;
using MServer.Online;

internal static class QingYiVoltageChecks
{
    private const int Role = 2, Voltage = 2020;

    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        var actions = map.Definition(Role).Actions.Select(map.Action)
            .Where(a => a.Data.Number("id") is >= 141100 and <= 141290)
            .ToDictionary(a => a.Data.Number("id"));

        bool Input(PartyActionAuthority party, int from, int to, uint phase, uint sequence = 1)
        {
            var source = actions[from];
            var route = source.Routes.Single(r => r.Field("trigger").Number("RequiredPhase") == phase &&
                r.Items("targets").Any(t => t.Text("Action") == actions[to].Guid));
            var input = route.Field("trigger").Text("RequiredInput");
            const int time = 400000;
            long now = 5000 + sequence * 400;
            party.ObserveInput(Role, input, phase, phase != 2, 0, 0, sequence, now, sequence, time, source.Guid);
            return party.TryAccept(Role, source.Guid, time, new WorldPartyActionIntent
            {
                Role = Role, SourceInstance = sequence, SourcePhaseUs = time, Sequence = sequence,
                TargetGuid = actions[to].Guid, RouteKey = route.Text("routeKey"), Phase = phase,
                Trigger = "input:" + input, InputSequence = sequence
            }, now, out _);
        }

        var meter = map.CreateParty(Role, levels);
        var enemy = new WorldEnemy(map, () => 301);
        var other = new WorldEnemy(map, () => 302);
        void Hit(WorldEnemy target, PartyActionAuthority party, int id, ulong instance, PartyHitTimeline.Sample sample) =>
            target.Apply(1, Role, instance, id, sample, 300, 0, party, Vector2.UnitY);

        bool At(double expected) => Math.Abs(meter.Resources(Role)[Voltage] - expected) < .0001;
        var special = actions[141190].Hits.Samples;
        check(special.Count == 7 && At(0), "强化特殊技空挥不发电压");
        Hit(enemy, meter, 141190, 1, special[0]);
        Hit(other, meter, 141190, 1, special[0]);
        check(At(3.2), "第一击仅给该段电压，同一段跨目标去重");
        foreach (var sample in special.Skip(1))
        {
            Hit(enemy, meter, 141190, 1, sample);
            Hit(other, meter, 141190, 1, sample);
        }
        check(At(22.4) && !meter.Resources(1).ContainsKey(Voltage), "强化特殊技七段累加，艾莲不共享");
        var first = actions[141130].Hits.Samples;
        var loop = actions[141131].Hits.Samples;
        check(first.Count == 10 && loop.Count == 10, "第三段首轮和续打各十轮判定");
        for (int i = 0; i < first.Count; i++)
        {
            Hit(enemy, meter, 141130, 2, first[i]);
            Hit(other, meter, 141130, 2, first[i]);
            check(At(22.4 + (i + 1) * 2.375), $"第三段第 {i + 1} 击独立获电，重复目标不叠加");
        }
        foreach (var sample in loop) Hit(enemy, meter, 141131, 3, sample);
        check(At(67.4), "第三段首轮和续打共 1.8 秒，增加 45 点");
        foreach (var sample in loop.Take(3)) Hit(enemy, meter, 141131, 4, sample);
        check(At(73.775), "第三段续打阈值前保留小数");
        Hit(enemy, meter, 141131, 4, loop[3]);
        Hit(other, meter, 141131, 4, loop[0]);
        Hit(other, meter, 141130, 2, first[0]);
        check(At(75.9), "约 2.05 秒进入闪络，迟到的旧轮次和旧施放不重复发放");
        foreach (var sample in loop) Hit(enemy, meter, 141131, 5, sample);
        foreach (var sample in loop) Hit(enemy, meter, 141131, 6, sample);
        check(At(100), "第三段持续命中封顶 100");

        foreach (var (id, count, total) in new (int, int, double)[]
        {
            (141100, 1, 0), (141110, 1, 0), (141210, 1, 0), (141120, 4, 10),
            (141140, 1, 3.3), (141150, 4, 7.4), (141160, 1, 1.9), (141180, 3, 15),
            (141290, 6, 10.02)
        })
        {
            var isolated = map.CreateParty(Role, levels);
            var target = new WorldEnemy(map, () => 303);
            var samples = actions[id].Hits.Samples;
            foreach (var sample in samples) Hit(target, isolated, id, 1, sample);
            check(samples.Count == count && Math.Abs(isolated.Resources(Role)[Voltage] - total) < .0001,
                $"{id} 全中 {count} 段共获得 {total} 电压");
        }
        // 3.2 + 23.75 + 42.5 + 5.55 = 75，浮点直接累加可能略小于阈值。
        var exact = map.CreateParty(Role, levels);
        var exactTarget = new WorldEnemy(map, () => 308);
        Hit(exactTarget, exact, 141190, 1, special[0]);
        foreach (var sample in first) Hit(exactTarget, exact, 141130, 2, sample);
        for (ulong instance = 3; instance <= 4; instance++)
            foreach (var sample in loop) Hit(exactTarget, exact, 141131, instance, sample);
        foreach (var sample in actions[141150].Hits.Samples.Take(3)) Hit(exactTarget, exact, 141150, 5, sample);
        check(exact.Resources(Role)[Voltage] == 75 && Input(exact, 141150, 141170, 3),
            "混合逐击累加恰好 75 点时允许强化");
        check(actions[141170].Hits.Samples.Count == 5 && actions[141171].Hits.Samples.Count == 1,
            "强化突刺有五个独立命中，收招一个命中");

        // 按发布图回放同一目标的受击位移。对照即时姿态与晚一个世界步的姿态，
        // 防止只调用 Apply 的数值断言掩盖连刺把目标推离判定区的问题。
        float Forward(int id, int time) => actions[id].Data.Items("rawMotion")
            .Last(p => p.Number("timeUs") <= Math.Max(time, 0)).Number("zMicrounits") / 1_000_000f;
        foreach (int delay in new[] { 0, WorldSettings.StepUs })
        foreach (float distance in new[] { 1.6f, 3.7f })
        {
            var target = new WorldEnemy(map, () => 307);
            var party = map.CreateParty(Role, levels);
            var start = target.Describe();
            float origin = start.Z - distance;
            ulong tick = 0;
            int count = 0;
            target.Hit += _ => count++;
            void Strike(int action, ulong instance, int startUs, float z, PartyHitTimeline.Sample sample)
            {
                int time = startUs + sample.Time;
                while ((long)tick * WorldSettings.StepUs < time)
                {
                    tick++;
                    target.Step(tick, (long)tick * WorldSettings.StepUs / 1000, Array.Empty<WorldPartyActor>());
                }
                float at = z + Forward(action, sample.Time - delay);
                if (target.Overlaps(start.X, at, 0, 0, sample))
                    target.Apply(1, Role, instance, action, sample, tick, 0, party, -Vector2.UnitY);
            }
            var thrust = actions[141170];
            foreach (var sample in thrust.Hits.Samples)
                Strike(141170, 2, 0, origin, sample);
            check(count == 5 && Math.Abs(target.Describe().Z - start.Z) < .2,
                $"同一目标五刺连续命中且不累积击退，起距 {distance}，姿态延后 {delay} 微秒");
            Strike(141171, 3, thrust.Duration, origin + Forward(141170, thrust.Duration),
                actions[141171].Hits.Samples.Single());
            check(count == 6 && target.DescribeActor().PartyAction.ActionGuid == map.Enemy.Items("hitReactions")
                .Single(r => r.Number("reactionType") == 20).Text("frontAction"),
                $"收招覆盖前冲并恢复击退，起距 {distance}，姿态延后 {delay} 微秒");
        }

        var box = actions[141171].Hits.Samples.Single();
        var body = enemy.Describe();
        bool InPath(float side, float forward) =>
            enemy.Overlaps(body.X - side, body.Z - forward, 0, 0, box);
        check(InPath(0, 1) && InPath(1.25f, 4.7f) && !InPath(2.5f, 4.7f) &&
            !InPath(0, -1) && !InPath(0, 6.1f), "收招覆盖近身与前冲路径，侧移脱离、背后和远处不命中");

        foreach (int from in new[] { 141100, 141110, 141120, 141130, 141131, 141140, 141150, 141210 })
        {
            var low = map.CreateParty(Role, levels);
            low.ModifyResource(Role, Voltage, 74);
            check(!Input(low, from, 141170, 3) && low.Resources(Role)[Voltage] == 74 &&
                Input(low, from, 141160, 3, 2) && low.Resources(Role)[Voltage] == 74,
                $"{from} 电压 74 拒绝强化，普通长按不扣电");
            var ready = map.CreateParty(Role, levels);
            ready.ModifyResource(Role, Voltage, 75);
            check(Input(ready, from, 141170, 3) && ready.Resources(Role)[Voltage] == 0,
                $"{from} 电压 75 长按进入强化并清空");
        }

        foreach (bool early in new[] { true, false })
        {
            var party = map.CreateParty(Role, levels);
            party.ModifyResource(Role, Voltage, 100);
            var rush = actions[141170];
            check(Input(party, 141100, 141170, 3) && party.Resources(Role)[Voltage] == 0,
                "满电压强化起手扣除 100");
            foreach (var sample in rush.Hits.Samples.Take(early ? 1 : 5))
                Hit(new WorldEnemy(map, () => 304), party, 141170, 2, sample);
            check(party.Resources(Role)[Voltage] == 0, "突刺不自回电");
            // 模拟扣费后由其他来源取得的资源，收招不会再次扣除，也不重读当前值。
            party.ModifyResource(Role, Voltage, 10);
            bool finished = early ? Input(party, 141170, 141171, 2, 2) :
                party.TryAccept(Role, rush.Guid, rush.Duration, new WorldPartyActionIntent
                {
                    Role = Role, SourceInstance = 2, Trigger = "complete", SourcePhaseUs = rush.Duration,
                    TargetGuid = actions[141171].Guid
                }, 7000, out _);
            check(finished && party.Resources(Role)[Voltage] == 10, early ? "提前松手收招不重扣" : "完整五段自动收招不重扣");
            var victim = new WorldEnemy(map, () => 305);
            var baseline = new WorldEnemy(map, () => 306);
            var finisher = actions[141171].Hits.Samples.Single();
            float hp = victim.Describe().Hp;
            Hit(victim, party, 141171, 3, finisher);
            Hit(baseline, map.CreateParty(Role, levels), 141171, 3, finisher);
            check(Math.Abs((hp - victim.Describe().Hp) - (hp - baseline.Describe().Hp) * 1.25) < .01 &&
                  Math.Abs(victim.DescribeActor().PartyAction.Resources[310] - 1.125) < .001 &&
                  party.Resources(Role)[Voltage] == 10, "收招使用满电快照，伤害与失衡加成正确且不回电");
        }
    }
}
