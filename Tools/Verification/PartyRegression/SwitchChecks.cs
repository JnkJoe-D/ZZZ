using Game.Online.Protocol;
using MServer.Online;

internal static class SwitchChecks
{
    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        string Symbol(string name) => map.Data.Items("symbols").Single(s => s.Text("name") == name).Text("guid");
        uint sequence = 0;
        WorldPartyActionState Switch(WorldPartyActor team, ulong tick, ulong press = 0)
        {
            var active = team.Active;
            uint id = ++sequence;
            long ms = (long)tick * WorldSettings.StepUs / 1000;
            team.Input(new WorldPartyInput
            {
                Role = active.Role, Instance = active.Instance, Sequence = id, DefinitionGuid = Symbol("SwitchNext"),
                Pressed = true, SampledPose = new WorldPartyPoseSample
                {
                    Role = active.Role, Instance = active.Instance, Sequence = id, X = active.Pose.X, Z = active.Pose.Z,
                    Yaw = active.Pose.YawDegrees, PlacementGeneration = active.Placement.Generation
                }
            }, ms, tick);
            var result = team.Accept(new WorldPartyActionIntent
            {
                Role = active.Role, Sequence = id, InputSequence = id, SourceInstance = active.Instance,
                Trigger = "party-switch", SwitchPressTick = press,
                SwitchThreat = press == 0 ? null : new() { SourceEntityId = 8, SourceInstance = 9, ClipId = "yellow" }
            }, tick, ms);
            if (result.Rejected || team.ActiveRole == active.Role) throw new InvalidOperationException("切人输入未被接受");
            return team.DescribeSwitchIncoming(id);
        }

        // 首次黄光日志中按键在命中前四帧，意图在命中后一帧到达。
        WorldPartyActor Warning(int role)
        {
            var team = new WorldPartyActor(1, role, levels, map, 280, 0);
            var clip = map.Enemy.Items("actions").Single(t => t.Number("id") == 200040)
                .Items("clips").Single(c => c.Text("type") == "AttackWarningClip");
            team.OpenThreat(new WorldPartyThreat
            {
                SourceEntityId = 8, SourceInstance = 9, ClipId = "yellow", Z = -2,
                ImpactTick = 309, ExpiresTick = 309, ClipDataJson = clip.Field("data").GetRawText()
            }, 298);
            return team;
        }
        foreach (int role in levels.Keys)
        {
            var team = Warning(role);
            var incoming = Switch(team, 310, 305);
            check(incoming.SwitchOutcome == PartySwitchOutcome.Parry &&
                team.TryResolveParry(incoming.Role, 8, 9, 313, 15650), $"首发 {role} 未切人，首次黄光可接刀并结算");
        }
        check(Switch(Warning(1), 310, 309).SwitchOutcome == PartySwitchOutcome.Normal, "黄光结束后按键不能追认招架");
        check(Switch(Warning(1), 313, 308).SwitchOutcome == PartySwitchOutcome.Normal, "已到结算点不能补招架");
        check(Switch(Warning(1), 310, 304).SwitchOutcome == PartySwitchOutcome.Normal, "超出渲染与收包合计预算不补招架");

        foreach (int role in levels.Keys)
        {
            var team = new WorldPartyActor(1, role, levels, map, 300, 0);
            var before = team.Active;
            var other = Switch(team, 301);
            check(team.Members.Single(m => m.Role == role).ExitPlaying, $"角色 {role} 已开始切出");
            var back = Switch(team, 306);
            var offset = map.Data.Items("switchInOffsets").First();
            check(back.Placement.Generation == before.Placement.Generation + 1 &&
                Math.Abs(back.Pose.X - other.Pose.X - offset.Real("x")) < .001 &&
                Math.Abs(back.Pose.Z - other.Pose.Z - offset.Real("z")) < .001 &&
                map.Action(back.ActionGuid).Data.Text("name").EndsWith("SwitchIn_Normal") && !back.ExitPlaying,
                $"角色 {role} 退场途中切回，按新前台位置重算落点并播放切入");
            team.Step(340, 17000);
            check(team.Active.Visible && team.Active.Role == role, "旧退场任务不会隐藏已切回的角色");
        }

        // 闪避与普攻都存在捕获早于执行的窗口，只有普攻允许原地接回。
        WorldPartyActor Start(bool evade)
        {
            var team = new WorldPartyActor(1, 1, levels, map, 300, 0);
            string trigger = Symbol(evade ? "Evade" : "LightAttack");
            if (evade)
                team.Input(new WorldPartyInput { Role = 1, Sequence = ++sequence, Instance = 1,
                    DefinitionGuid = Symbol("Move"), Phase = 4, Pressed = true, RawY = 1 }, 15050, 301);
            var route = map.Action(map.Root(1)).Routes.First(r =>
                r.Field("trigger").Text("RequiredInput") == trigger && r.Field("trigger").Number("RequiredPhase") == 0 &&
                (evade ? r.Field("trigger").Items("InputConditions").Any() : r.Number("priority") == 0));
            uint input = ++sequence;
            team.Input(new WorldPartyInput { Role = 1, Sequence = input, Instance = 1, DefinitionGuid = trigger,
                Pressed = true, SampledPhaseUs = 50000 }, 15050, 301);
            var result = team.Accept(new WorldPartyActionIntent
            {
                Role = 1, Sequence = input, InputSequence = input, SourceInstance = 1, SourcePhaseUs = 50000,
                Trigger = "input:" + trigger, RouteKey = route.Text("routeKey"),
                TargetGuid = route.Items("targets").First().Text("Action")
            }, 301, 15050);
            check(!result.Rejected && map.Action(result.ActionGuid).Data.Number("id") == (evade ? 140100 : 140140),
                evade ? "通过正式路由进入前闪" : "通过正式路由进入普攻");
            return team;
        }
        var focus = new WorldCombatTarget { EntityId = 99, Hp = 100, X = 0, Z = 2.4f, Radius = .5f };
        double radius = map.Data.Field("assistEntry").Real("radius");
        var chain = Start(false);
        var initial = chain.Active;
        check(chain.TryStartChain(2, focus, 302, 15100, [chain]) &&
            chain.Members.Single(m => m.Role == 1) is { Visible: true, ExitPlaying: false } held &&
            held.Instance == initial.Instance && held.ActionGuid == initial.ActionGuid &&
            held.SwitchOutcome == PartySwitchOutcome.ChainAttack &&
            chain.Active.Pose.X > .5 && Math.Abs(double.Hypot(chain.Active.Pose.X, chain.Active.Pose.Z - focus.Z) - radius) < .001,
            "连携在目标右侧切入，原前台捕获后保留攻击实例");
        chain.Step(308, 15400);
        check(chain.Members.Single(m => m.Role == 1) is { Visible: false, ExitPlaying: false } hidden &&
            hidden.ActionGuid == map.Root(1), "合轴连携到执行窗口直接隐藏并回待机");
        chain.Step(345, 17250);
        check(!chain.Members.Single(m => m.Role == 1).Visible, "合轴退场结束后隐藏");
        var free = new WorldPartyActor(2, 1, levels, map, 300, 0);
        var blocker = new WorldPartyActor(3, 1, levels, map, 300, chain.Active.Pose.X);
        blocker.ApplyPose(new WorldPartyPoseSample { Role = 1, X = chain.Active.Pose.X, Z = chain.Active.Pose.Z,
            Sequence = 1, PlacementGeneration = blocker.Active.Placement.Generation }, 302);
        check(free.TryStartChain(2, focus, 302, 15100, [free, blocker]) && free.Active.Pose.X < -.5 &&
            !free.Members.Single(m => m.Role == 1).Visible, "右侧被另一队占用时选择左侧，非合轴直接隐藏");
        var full = new WorldPartyActor(4, 1, levels, map, 300, 0);
        var impossible = focus.Clone();
        impossible.Radius = 200;
        check(!full.TryStartChain(2, impossible, 302, 15100, [full]) && full.ActiveRole == 1 &&
            full.Active.Visible && full.Active.Instance == 1, "无可用落点时不提交切人");
        foreach (int role in levels.Keys)
        {
            var enemy = new WorldEnemy(map, () => 55);
            var team = new WorldPartyActor(8, role, levels, map, 300, enemy.Pose().X, enemy);
            WorldPartyActionState? reaction = null;
            team.ResourcesChanged += s => reaction = s;
            team.ReceiveHit(role, 9000000, 0, 1, System.Numerics.Vector2.UnitY, 301, 15050, 55, 1);
            string launch = reaction?.RequestedReactionGuid ?? "";
            var route = map.Action(map.Root(role)).Routes.First(r => r.Field("trigger").Text("type") == "DirectAssetTrigger" &&
                r.Items("targets").Any(t => t.Text("Action") == launch));
            var state = team.Accept(new WorldPartyActionIntent { Role = role, Sequence = ++sequence, SourceInstance = 1,
                SourcePhaseUs = 50000, TargetGuid = launch, Trigger = "direct", RouteKey = route.Text("routeKey") }, 301, 15050);
            check(!state.Rejected && state.QuickAidUntilTick > 302, $"角色 {role} 击飞打开快速支援");
            var entry = Switch(team, 302);
            var dest = entry.Placement;
            double dx = enemy.Pose().X - dest.X, dz = enemy.Pose().Z - dest.Z;
            check(entry.SwitchOutcome == PartySwitchOutcome.QuickAid && dx < -.5 &&
                Math.Abs(double.Hypot(dx, dz) - radius) < .001 &&
                (dx * Math.Sin(dest.Yaw * Math.PI / 180) + dz * Math.Cos(dest.Yaw * Math.PI / 180)) / radius > .999 &&
                !map.Action(entry.ActionGuid).Data.Items("clips").Any(c => c.Text("type") == "MovementClip"),
                $"角色 {role} 快速支援从圆周侧面朝目标切入，无时间轴二次寻位");
        }

        // 仅在内存中缩短到达 05 的普攻链。05 的窗口、条件、自动路由和 06 使用正式图。
        var data = System.Text.Json.Nodes.JsonNode.Parse(map.Data.GetRawText())!;
        var actions = data["roles"]!.AsArray().Single(r => (int)r!["characterDefinitionId"]! == 2)!["actions"]!.AsArray();
        string GuidOf(int id) => actions.Single(a => (int)a!["id"]! == id)!["guid"]!.GetValue<string>();
        var root = actions.Single(a => (string?)a!["guid"] == map.Root(2))!;
        foreach (var target in root["routes"]!.AsArray().SelectMany(r => r!["targets"]!.AsArray()))
            if ((string?)target!["Action"] == GuidOf(141100)) target["Action"] = GuidOf(141130);
        var fixture = new PartyActionCatalog(System.Text.Encoding.UTF8.GetBytes(data.ToJsonString()));
        var combo = new WorldPartyActor(9, 2, levels, fixture, 300, 0);
        var first = fixture.Action(fixture.Root(2)).Routes.First(r => r.Number("priority") == 0 &&
            r.Items("targets").Any(t => t.Text("Action") == GuidOf(141130)));
        var light = first.Field("trigger").Text("RequiredInput");
        combo.Input(new WorldPartyInput { Role = 2, Sequence = ++sequence, Instance = 1, DefinitionGuid = light,
            Pressed = true, SampledPhaseUs = 50000 }, 15050, 301);
        var five = combo.Accept(new WorldPartyActionIntent { Role = 2, Sequence = sequence, InputSequence = sequence,
            SourceInstance = 1, SourcePhaseUs = 50000, Trigger = "input:" + light, RouteKey = first.Text("routeKey"),
            TargetGuid = GuidOf(141130) }, 301, 15050);
        check(!five.Rejected && combo.TryStartChain(1, focus, 302, 15100, [combo]), "青衣 05 捕获窗口允许连携切入");
        var follow = fixture.Action(five.ActionGuid).Routes.Single(r =>
            r.Field("trigger").Field("RequiredWindow").Text("Tag") == "Auto2" &&
            r.Items("targets").Any(t => t.Text("Action") == GuidOf(141140)));
        var six = combo.Accept(new WorldPartyActionIntent { Role = 2, Sequence = ++sequence, SourceInstance = five.Instance,
            Trigger = "auto", RouteKey = follow.Text("routeKey"), TargetGuid = GuidOf(141140), SourcePhaseUs = 950000,
            SourcePose = new WorldPartyPoseSample { Role = 2, Instance = five.Instance, Sequence = sequence,
                PlacementGeneration = five.Placement.Generation } }, 320, 16000);
        check(!six.Rejected && six.Visible && six.ActionGuid == GuidOf(141140) && combo.ActiveRole == 1,
            "青衣待切出时保留 05 → 06 自动衔接");
        combo.Step(324, 16200);
        check(combo.Members.Single(m => m.Role == 2) is { Visible: true, ExitPlaying: false },
            "合轴超过一秒不强制隐藏");
        var exitRoute = fixture.Action(six.ActionGuid).Routes.Single(r =>
            r.Field("trigger").Field("RequiredWindow").Text("Tag") == "SwitchAuto");
        var exit = combo.Accept(new WorldPartyActionIntent { Role = 2, Sequence = ++sequence, SourceInstance = six.Instance,
            Trigger = "auto", RouteKey = exitRoute.Text("routeKey"), TargetGuid = GuidOf(141230), SourcePhaseUs = 416667 },
            328, 16400);
        combo.Step(329, 16450);
        check(exit.Rejected && !exit.ExitPlaying && exit.ActionGuid == GuidOf(141140) &&
            combo.Members.Single(m => m.Role == 2) is { Visible: false, ExitPlaying: false } retired &&
            retired.ActionGuid == fixture.Root(2) && retired.Instance == six.Instance + 1,
            "青衣 06 禁止提前进入普通切出，执行窗直接隐藏且仅切回一次待机");
        combo.Step(355, 17750);
        check(!combo.Members.Single(m => m.Role == 2).Visible, "连携已回收，后续不再启动切出");

        var dodge = Start(true);
        Switch(dodge, 302);
        check(dodge.Members.Single(m => m.Role == 1) is { Visible: true, ExitPlaying: false } &&
            Switch(dodge, 306).Placement.Generation == 2, "前闪延迟退场不能当作攻击合轴");

        var attack = Start(false);
        var hit = attack.Active;
        Switch(attack, 302);
        var resumed = Switch(attack, 306);
        check(resumed.ActionGuid == hit.ActionGuid && resumed.Instance == hit.Instance &&
            resumed.Placement.Generation == hit.Placement.Generation, "合轴窗口切回保留原攻击实例和落点");
    }
}
