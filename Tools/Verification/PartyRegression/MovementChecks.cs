using Game.Online.Protocol;
using MServer.Online;

internal static class MovementChecks
{
    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        string Symbol(string name) => map.Data.Items("symbols").Single(s => s.Text("name") == name).Text("guid");
        string move = Symbol("Move");
        var back = map.Definition(1).Actions.Select(map.Action).Single(a => a.Data.Text("name") == "Ellen_Action_Evade_Back");
        var start = back.Routes.Single(r => r.Field("trigger").Text("RequiredInput") == move &&
            r.Field("trigger").Number("RequiredPhase") == 0 &&
            r.Field("trigger").Field("RequiredWindow").Text("Tag") == "BackSwing1");
        var actor = map.CreateParty(1, levels);
        actor.ObserveInput(1, move, 0, true, 0, 1, 1, 5000, 1, 500000, back.Guid);
        var begin = new WorldPartyActionIntent
        {
            Role = 1, SourceInstance = 1, SourcePhaseUs = 500000, InputSequence = 1,
            TargetGuid = start.Items("targets").First().Text("Action"),
            Trigger = "input:" + move, RouteKey = start.Text("routeKey")
        };
        actor.ObserveInput(1, move, 4, false, 0, 0, 1, 5005, 2);
        check(!actor.TryAccept(1, back.Guid, 500000, begin, 5010, out _), "艾莲后闪后摇松键作废旧起步");
        actor.ObserveInput(1, move, 0, true, 1, 0, 1, 5011, 3, 500000, back.Guid);
        check(!actor.TryAccept(1, back.Guid, 500000, begin, 5012, out _), "重按不能复活上轮移动序号");
        begin.InputSequence = 3;
        check(actor.TryAccept(1, back.Guid, 500000, begin, 5013, out _), "重按后的新方向仍能起步");

        foreach (int role in levels.Keys)
        foreach (string mode in new[] { "Walk", "Run" })
        {
            bool run = mode == "Run";
            string stop = Symbol(run ? "LostMove" : "LostRawMove");
            var source = map.Definition(role).Actions.Select(map.Action)
                .Single(a => a.Data.Text("name").EndsWith("_Action_" + mode + "_Loop", StringComparison.Ordinal));
            var route = source.Routes.First(r => r.Field("trigger").Text("EventType") == stop);
            var exit = new WorldPartyActionIntent
            {
                Role = role, SourceInstance = 1, SourcePhaseUs = 100000,
                TargetGuid = route.Items("targets").First().Text("Action"),
                Trigger = "event:" + stop, RouteKey = route.Text("routeKey")
            };
            var party = map.CreateParty(role, levels);
            bool Accept(long now) => party.TryAccept(role, source.Guid, 100000, exit, now, out _);
            string label = source.Data.Text("name");
            party.ObserveInput(role, move, 5, false, 0, 0, 1, 5000);
            check(!Accept(5001), label + " 基线不合成松键");
            party.ObserveInput(role, move, 4, true, 1, 0, 1, 5010);
            party.ObserveInput(role, move, 4, false, 0, 0, 1, 5020);
            if (run) check(!Accept(5021), label + " 跑步保留阻尼");
            party.ObserveInput(role, move, 4, true, 0, 1, 1, 5030);
            check(!Accept(5040), label + " 重按作废旧停步");
            party.ObserveInput(role, move, 4, false, 0, 0, 1, 5050);
            party.ObserveInput(role, move, 4, false, 0, 0, 1, 5500);
            check(!Accept(5900), label + " 过期物理采样不能恢复停步");
            party.ObserveInput(role, move, 4, false, 0, 0, 2, 5901);
            check(!Accept(5902), label + " 其他实例的采样无效");
            party.ObserveInput(role, move, 4, false, 0, 0, 1, 5903);
            check(Accept(5904) && !Accept(5905), label + " 补报只恢复一次停步");
            party = map.CreateParty(role, levels);
            party.ObserveInput(role, move, 4, false, 0, 0, 1, 6010);
            check(Accept(6011), label + " 预测回退后可用当前物理采样退出");
        }
    }
}
