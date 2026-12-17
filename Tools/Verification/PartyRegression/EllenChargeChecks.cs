using System.Text;
using System.Text.Json.Nodes;
using Game.Online.Protocol;
using MServer.Online;

internal static class EllenChargeChecks
{
    private const int Charge = 2000;
    private const int Energy = 110;

    internal static void Run(PartyActionCatalog map, Dictionary<int, int> levels, Action<bool, string> check)
    {
        var actions = map.Definition(1).Actions.Select(map.Action).ToDictionary(a => a.Data.Number("id"));
        WorldPartyActionIntent Press(int from, int to, int phaseUs, ulong instance, uint sequence,
            string tag = "Execute1", uint phase = 0)
        {
            var route = actions[from].Routes.Single(r =>
                r.Field("trigger").Field("RequiredWindow").Text("Tag") == tag &&
                r.Field("trigger").Number("RequiredPhase") == phase &&
                r.Items("targets").Any(t => t.Text("Action") == actions[to].Guid));
            var input = route.Field("trigger").Text("RequiredInput");
            return new WorldPartyActionIntent
            {
                Role = 1, SourceInstance = instance, SourcePhaseUs = phaseUs, Sequence = sequence, Phase = phase,
                TargetGuid = actions[to].Guid, RouteKey = route.Text("routeKey"),
                Trigger = "input:" + input, InputSequence = sequence
            };
        }

        // 继承的路由在来源动作自己的窗口上裁决。140330 和 140250 的窗口时刻不同。
        bool CardPress(int from, int to, string tag, int sample, int decision, int charge)
        {
            var party = map.CreateParty(1, levels);
            party.ModifyResource(1, 2000, charge - party.Resources(1)[2000]);
            string card = actions[140330].Guid;
            party.RecordActionStart(1, actions[from].Guid, card, 5000);
            var intent = Press(to == 140221 ? 140250 : from, to, decision, 2, 2, tag);
            party.ObserveInput(1, intent.Trigger[6..], 0, true, 0, 0, 2, 5000 + sample / 1000, 2, sample, card);
            return party.TryAccept(1, card, decision, intent, 5000 + decision / 1000, out _);
        }
        check(CardPress(140250, 140221, "Buffer1", 850000, 1000000, 1) &&
            CardPress(140250, 140221, "Execute1", 1100000, 1100000, 1) &&
            !CardPress(140250, 140200, "BackSwing1", 1100000, 1100000, 1),
            "强化特殊技二进入强化卡，缓存和执行窗口都优先派生急冻第三段");
        check(CardPress(140250, 140140, "BackSwing1", 1100000, 1100000, 0) &&
            CardPress(140250, 140200, "BackSwing1", 1500000, 1500000, 1) &&
            !CardPress(140221, 140221, "Execute1", 1100000, 1100000, 1),
            "无急冻或窗口已过时可接普攻一段，其他来源不能获得急冻第三段");

        // 权威确认与预测实例分开。费用取实际 Q 路由绑定的技能行。
        var authority = map.CreateParty(1, levels);
        bool Ultimate(uint sequence, bool wrongTarget = false)
        {
            var intent = Press(140000, 140410, 100000, sequence, sequence);
            if (wrongTarget) intent.TargetGuid = map.Root(1);
            long now = 5000 + sequence * 100L;
            authority.ObserveInput(1, intent.Trigger[6..], 0, true, 0, 0, sequence, now, sequence,
                100000, map.Root(1), now);
            return authority.TryAccept(1, map.Root(1), 100000, intent, now, out _, worldTimeMs: now);
        }
        const int decibel = 150;
        authority.ModifyResource(2, decibel, 3000);
        authority.ModifyResource(1, decibel, 2999);
        check(!Ultimate(1) && authority.Resources(1)[decibel] == 2999, "艾莲 2999 时拒绝，后台满值不能代付");
        authority.ModifyResource(1, decibel, 100);
        check(!Ultimate(2, true) && authority.Resources(1)[decibel] == 3000, "喧响封顶，错误目标不扣费");
        check(Ultimate(3) && authority.Resources(1)[decibel] == 0 && authority.Resources(2)[decibel] == 3000,
            "满值只扣艾莲个人喧响");
        check(!Ultimate(4) && authority.Resources(1)[decibel] == 0, "未充能前再次释放被拒绝");

        // 只在内存里把敌人移到正前方。背向时保持同样的距离，验证判定区外的挥空。
        var graph = JsonNode.Parse(map.Data.GetRawText())!;
        graph["enemy"]!["spawn"]!["x"] = 0;
        graph["enemy"]!["spawn"]!["z"] = 2;
        foreach (var (facing, initialEnergy) in new[] { (true, 40), (true, 80), (false, 80) })
        {
            // 40 测正式初值，80 独立验证两段的命中与挥空。
            if (initialEnergy == 80)
                graph["roles"]!.AsArray().Single(r => r!["roleId"]!.GetValue<int>() == 1003)!["energyStats"]!["energy_init"] = 80;
            var near = new PartyActionCatalog(Encoding.UTF8.GetBytes(graph.ToJsonString()));
            var enemy = new WorldEnemy(near, () => 101);
            ulong tick = 300;
            var actor = new WorldPartyActor(1, 1, levels, near, tick, 0, enemy);
            uint pose = 0, sequence = 0;
            var awards = new List<double>();
            actor.ResourcesChanged += state => awards.Add(state.Resources[Charge]);
            void Step(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    tick++;
                    var state = actor.Active;
                    actor.ApplyPose(new WorldPartyPoseSample
                    {
                        Role = 1, Instance = state.Instance, PlacementGeneration = state.Placement.Generation,
                        Sequence = ++pose, Yaw = facing ? 0 : 180
                    }, tick);
                    actor.Step(tick, (long)tick * 50);
                }
            }
            WorldPartyActionState Request(int from, int to, int phaseUs)
            {
                var intent = Press(from, to, phaseUs, actor.Active.Instance, ++sequence);
                long now = (long)tick * 50;
                actor.Input(new WorldPartyInput
                {
                    Role = 1, DefinitionGuid = intent.Trigger[6..], Pressed = true,
                    SampledPhaseUs = phaseUs, Instance = intent.SourceInstance, Sequence = sequence
                }, now, tick);
                return actor.Accept(intent, tick, now);
            }

            check(actor.Active.Resources[Charge] == 0 && actor.Active.Resources[Energy] == initialEnergy, $"艾莲入场 0 点、{initialEnergy} 能量");
            var first = Request(140000, 140240, 0);
            check(!first.Rejected && first.Resources[Energy] == initialEnergy - 40 && first.Resources[Charge] == 0,
                "强化特殊技起手先扣 40 能量，起手不加点");
            Step(18);
            check(actor.Active.Resources[Charge] == (facing ? 1 : 0) &&
                awards.SequenceEqual(facing ? new double[] { 1, 1, 1 } : Array.Empty<double>()),
                facing ? "横扫跨片段仅获得一点，连击快照保留" : "背向挥空不加点");
            check(actor.Active.Resources[decibel] == (facing ? 600 : 0),
                facing ? "强化特殊技多段命中只获一次 600 喧响" : "强化特殊技挥空不加喧响");
            var energy = actor.Active.Resources[Energy];
            var second = Request(140240, 140250, 900000);
            bool affordable = energy >= 40;
            check(second.Rejected == !affordable &&
                Math.Abs(second.Resources[Energy] - energy + (affordable ? 40 : 0)) < 1e-6,
                $"续段独立扣费 {energy:F2} → {second.Resources[Energy]:F2}，拒绝 {second.Rejected}");
            if (affordable)
            {
                Step(1);
                check(actor.Active.Resources[Charge] == (facing ? 2 : 0),
                    facing ? "两招各获得一点" : "续段挥空不加点");
            }
        }

        var capped = map.CreateParty(1, levels);
        capped.ModifyResource(1, Charge, 5);
        var target = new WorldEnemy(map, () => 102);
        foreach (var sample in actions[140240].Hits.Samples)
            target.Apply(1, 1, 1, 140240, sample, 300, 0, capped, System.Numerics.Vector2.UnitY);
        check(capped.Resources(1)[Charge] == 6 && !capped.Resources(2).ContainsKey(Charge),
            "5 点连续命中封顶 6 点，队友不共享");

        // 分别以缓冲期和执行期的真实输入边沿申请，验证采集与裁决两个时点。
        bool Route(PartyActionAuthority party, int from, int to, int sampled, int execute,
            string tag = "Execute1", uint phase = 0)
        {
            var intent = Press(from, to, execute, 1, 1, tag, phase);
            party.ObserveInput(1, intent.Trigger[6..], phase, phase != 2, 0, 0, 1, 5000, 1, sampled, actions[from].Guid);
            return party.TryAccept(1, actions[from].Guid, execute, intent, 5000 + (execute - sampled) / 1000, out _);
        }

        foreach (int balance in new[] { 39, 40 })
        {
            var party = map.CreateParty(1, levels);
            party.ModifyResource(1, Energy, balance - 40);
            bool allowed = Route(party, 140240, 140250, 650000, 866667, "Buffer1");
            check(allowed == (balance == 40) && party.Resources(1)[Energy] == (allowed ? 0 : balance),
                $"续段预输入 {balance} 能量只在成功提交时扣费");
        }

        var low = map.CreateParty(1, levels);
        low.ModifyResource(1, Energy, -1);
        check(Route(low, 140240, 140230, 900000, 900000, "BackSwing1") && low.Resources(1)[Energy] == 39,
            "能量不足时直接执行窗口可回退到普通特殊技");
        var sweep = map.CreateParty(1, levels);
        var samples = actions[140240].Hits.Samples.Where(h => h.Hit == 0).ToArray();
        var firstTarget = new WorldEnemy(map, () => 201);
        var otherTarget = new WorldEnemy(map, () => 202);
        void Hit(WorldEnemy victim, PartyHitTimeline.Sample sample, ulong instance) =>
            victim.Apply(1, 1, instance, 140240, sample, 300, 0, sweep, System.Numerics.Vector2.UnitY);
        Hit(firstTarget, samples[1], 1);
        check(sweep.Resources(1)[Charge] == 1, "横扫第一段空、第二段中仍获一点");
        float hp = otherTarget.Describe().Hp;
        Hit(otherTarget, samples[1], 1);
        check(sweep.Resources(1)[Charge] == 1 && otherTarget.Describe().Hp < hp,
            "同一施放跨目标不重复充能，另一目标仍受伤");
        Hit(otherTarget, samples[0], 2);
        check(sweep.Resources(1)[Charge] == 2, "重新施放可再获一点");

        // 首段单独命中已经得点。迟到的上一轮和本轮第二个片段都不能重复结算。
        Hit(firstTarget, samples[0], 1);
        Hit(firstTarget, samples[1], 2);
        check(sweep.Resources(1)[Charge] == 2, "重放旧施放和当前后段不重复加点");

        foreach (int from in new[] { 140080, 140090, 140040 })
        {
            var party = map.CreateParty(1, levels);
            check(Route(party, from, 140280, 50000, 50000) && party.Resources(1)[Charge] == 0,
                $"{from} 轻攻击进入剪击前置，按下不加点");
        }
        var interrupted = map.CreateParty(1, levels);
        var spinningTarget = new WorldEnemy(map, () => 204);
        foreach (var sample in actions[140280].Hits.Samples)
            spinningTarget.Apply(1, 1, 1, 140280, sample, 300, 0, interrupted, System.Numerics.Vector2.UnitY);
        check(actions[140280].Hits.Samples.Any() && interrupted.Resources(1)[Charge] == 0,
            "只命中前置旋转、未进入剪击时不加点");

        foreach (var (start, finish, tag) in new[] { (100000, 566667, "Buffer1"), (700000, 700000, "Execute1") })
        {
            var party = map.CreateParty(1, levels);
            check(Route(party, 140280, 140300, start, finish, tag, 2), $"松手 {start} 微秒进入快剪");
        }
        var held = map.CreateParty(1, levels);
        var complete = new WorldPartyActionIntent { Role = 1, SourceInstance = 1, Trigger = "complete",
            SourcePhaseUs = actions[140280].Duration, TargetGuid = actions[140310].Guid };
        check(held.TryAccept(1, actions[140280].Guid, complete.SourcePhaseUs, complete, 5000, out _),
            "持续按住至动作完成进入蓄力剪");
        foreach (var (action, gain) in new[] { (140300, 1), (140310, 3) })
        foreach (int before in new[] { 0, 5, 6 })
        {
            var party = map.CreateParty(1, levels);
            party.ModifyResource(1, Charge, before);
            var victim = new WorldEnemy(map, () => 203);
            var sample = actions[action].Hits.Samples.Single();
            var body = victim.Describe();
            bool Strike(float distance)
            {
                if (!victim.Overlaps(body.X, body.Z - distance, 0, 0, sample)) return false;
                victim.Apply(1, 1, 1, action, sample, 300, 0, party, System.Numerics.Vector2.UnitY);
                return true;
            }
            check(!Strike(50) && party.Resources(1)[Charge] == before && Strike(1) &&
                party.Resources(1)[Charge] == Math.Min(6, before + gain), $"{action} 挥空不加，命中从 {before} 加 {gain} 并封顶");
        }
        foreach (int from in new[] { 140100, 140110, 140120 })
        foreach (int before in new[] { 0, 1, 6 })
        {
            var party = map.CreateParty(1, levels);
            party.ModifyResource(1, Charge, before);
            int to = before > 0 ? 140270 : 140260;
            int other = before > 0 ? 140260 : 140270;
            var invalid = map.CreateParty(1, levels);
            invalid.ModifyResource(1, Charge, before);
            check(!Route(invalid, from, other, 50000, 50000) && invalid.Resources(1)[Charge] == before &&
                Route(party, from, to, 50000, 50000) && party.Resources(1)[Charge] == Math.Max(0, before - 1) &&
                actions[to].Hits.Samples.Single().EffectId == (before > 0 ? 1040007 : 1040006),
                $"{from} 冲刺选择 {to}，起始点数 {before}");
        }

        // 固定来源动作，单独走正式输入窗口和胜出裁决，避免把表内费用等同于实际扣费。
        foreach (var (from, to, phase, cost) in new[]
        {
            (140000, 140200, 100000, 1), (140200, 140210, 450000, 1),
            (140210, 140221, 700000, 1), (140310, 140320, 350000, 2)
        })
        {
            foreach (int initial in new[] { cost - 1, cost, 6 })
            {
                var party = map.CreateParty(1, levels);
                party.ModifyResource(1, Charge, initial);
                var intent = Press(from, to, phase, 1, 1);
                party.ObserveInput(1, intent.Trigger[6..], 0, true, 0, 0, 1, 5000, 1, phase, actions[from].Guid);
                bool accepted = party.TryAccept(1, actions[from].Guid, phase, intent, 5000, out _);
                double expected = initial >= cost ? initial - cost : initial;
                check(accepted == (initial >= cost) && party.Resources(1)[Charge] == expected,
                    $"{from} → {to} 起始 {initial}，裁决后 {expected}");
            }
        }
    }
}
