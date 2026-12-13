using Game.Online.Protocol;
using MServer.Online;

internal static class EvadeChecks
{
    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        string Symbol(string name) => map.Data.Items("symbols").Single(s => s.Text("name") == name).Text("guid");
        string evade = Symbol("Evade"), move = Symbol("Move"), next = Symbol("SwitchNext");
        var party = map.CreateParty(1, levels);
        uint sequence = 0;

        // 用待机的全程执行窗口隔离次数判定。输入时钟与世界时间刻意错开。
        bool Press(long worldMs, bool forward = false, bool wrongTarget = false)
        {
            int role = party.ActiveRole;
            var source = map.Action(map.Root(role));
            var route = source.Routes.First(r => r.Field("trigger").Text("RequiredInput") == evade &&
                r.Field("trigger").Number("RequiredPhase") == 0 &&
                r.Field("trigger").Items("InputConditions").Any() == forward);
            uint id = ++sequence;
            long now = worldMs + 3000;
            party.ObserveInput(role, move, 4, forward, 0, forward ? 1 : 0, id, now);
            party.ObserveInput(role, evade, 0, true, 0, 0, id, now, id, 100000, source.Guid, worldMs);
            var intent = new WorldPartyActionIntent
            {
                Role = role, SourceInstance = id, SourcePhaseUs = 100000, Sequence = id, InputSequence = id,
                TargetGuid = wrongTarget ? source.Guid : route.Items("targets").First().Text("Action"),
                Trigger = "input:" + evade, RouteKey = route.Text("routeKey")
            };
            return party.TryAccept(role, source.Guid, 100000, intent, now, out _, worldTimeMs: worldMs);
        }

        check(!Press(4900, wrongTarget: true) && Press(5000) && Press(5500, forward: true),
            "错误目标不扣次数，后闪和前闪可以连用");
        var state = new WorldPartyActionState();
        party.WriteEvadeState(1, state);
        check(state.EvadeCount == 2 && state.EvadeResetWorldMs == 6500 && !Press(5600),
            "第二闪按世界时间重置冷却，第三闪被拒绝");
        check(party.TryAcceptPartySwitch(1, next, null, 0, 8700) && Press(5750) && Press(6000, forward: true) &&
            !Press(6050) && party.TryAcceptPartySwitch(2, next, null, 0, 9200) && !Press(6499),
            "青衣独立连闪两次，切回艾莲不能刷新冷却");
        check(Press(6500) && Press(7500) && Press(7800) && !Press(8000),
            "到期当刻可闪，单闪后间隔一秒重开计数");
    }
}
