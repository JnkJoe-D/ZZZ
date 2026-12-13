// 仅随验收构建临时加入客户端，运行于已装配队伍的真实 PlayerLoop。
using System;
using System.Collections.Generic;
using System.Linq;
using Game.App;
using Game.Framework;
using Game.GamePlay;
using Game.GamePlay.Online;
using Game.Online.Protocol;
using Game.Presentation;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

public sealed class PartyPlayerProbe : MonoBehaviour
{
    public int Generation;
    public int Observed;
    public Vector3 Position;

    private void OnEnable()
    {
        Observed = Generation;
        Position = transform.position;
    }

    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
    }

    private sealed class Resolver : IAttributeResolver
    {
        public readonly Dictionary<AttributeId, float> Values = new();
        public float GetAttribute(AttributeId id) => Values.TryGetValue(id, out var v) ? v : 0;
        public void ModifyAttribute(AttributeId id, float delta) => Values[id] = GetAttribute(id) + delta;
        public bool HasAttribute(AttributeId id) => true;
    }

    public static async System.Threading.Tasks.Task Run(Action<string> log)
    {
        var target = new OnlineCombatTarget(99, 0, 0, 0, 1, 1, 100, 100, 5);
        bool Hit(ulong seq) => target.Apply(new OnlineCombatHit(1, 1, 1, "a", 99, 1, 1, 105 - seq, seq, 1, 0));
        Check(!Hit(5) && Hit(8) && Hit(6) && !Hit(6) && Hit(7) && !Hit(8) && target.Hp == 97 &&
            target.LastHit?.Revision == 8, "命中去重");
        log("PASS A09");

        var resolver = new Resolver();
        var resources = new OnlinePartyResources();
        var queued = new List<OnlinePartyMemberLink.Transition>();
        var tables = ConfigManager.Instance.Tables;
        var state = new WorldPartyActionState { Sequence = 1 };
        state.Resources.Add(10, 89);
        state.Resources.Add(110, 100);
        state.Resources.Add(2000, 3);
        state.Resources.Add(300, 5);
        resources.Sent(1, tables.TbSkill.GetOrDefault(140240), 2);
        resources.Sent(1, tables.TbSkill.GetOrDefault(140250), 3);
        resources.Sent(2, tables.TbSkill.GetOrDefault(141260), 4);
        resources.Apply(1, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.HP) == 89 && resolver.GetAttribute(AttributeId.Ellen_FlashFreeze) == 3 &&
            resolver.GetAttribute(AttributeId.Energy) == 0 && resolver.GetAttribute(AttributeId.AssistPoint) == 0, "费用隔离");
        state.Sequence = 2;
        resources.Apply(1, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.Energy) == 0, "后续费用");
        state.Sequence = 3;
        state.Rejected = true;
        resources.Apply(1, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.Energy) == 100, "拒绝回填");
        state.Sequence = 4;
        resources.Apply(2, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.AssistPoint) == 5, "共享点数");
        state.Sequence = 1;
        state.Resources[110] = 0;
        resources.Apply(1, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.Energy) == 100, "迟到回包");
        resources.Clear();
        resources.Apply(1, resolver, state, queued);
        Check(resolver.GetAttribute(AttributeId.Energy) == 0, "重新入场");
        log("PASS A04 A10");
        // 固定四属性、空待发送队列，在相同快照上比较原查询模式和新回填。
        void Legacy()
        {
            foreach (var pair in state.Resources)
            {
                var attribute = (AttributeId)pair.Key;
                bool shared = AttributeScopeRegistry.GetScope(attribute) == AttributeScope.Team;
                if (queued.Any(edge => edge.Committed && edge.CostSkill != null &&
                    (shared || edge.Member.Definition == 1))) continue;
                float delta = (float)pair.Value - resolver.GetAttribute(attribute);
                if (delta != 0) resolver.ModifyAttribute(attribute, delta);
            }
        }
        void Sample(string name, Action action)
        {
            var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int i = 0; i < 100; ++i) action();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long start = counter();
            for (int i = 0; i < 10000; ++i) action();
            long bytes = counter() - start;
            sw.Stop();
            log($"A11 {name} bytes={bytes} ms={sw.Elapsed.TotalMilliseconds:F3}");
        }
        Sample("legacy", Legacy);
        Sample("current", () => resources.Apply(1, resolver, state, queued));

        var owner = TeamManager.Instance.LocalCharacter;
        var attrs = new AttributeSet();
        attrs.Init(owner);
        const AttributeId id = AttributeId.Ellen_FlashFreeze;
        attrs.Register(new AttributeInstance(id, 0, 0, 6));
        int changes = 0, wrong = 0;
        void Changed(MechanicStatChangedEvent e)
        {
            if (e.PlayerId == owner.GetInstanceID() && e.Data.Attribute == id) changes++;
        }
        void Stat(PlayerStatChangedEvent e) { if (e.StatType == StatType.Experience) wrong++; }
        EventCenter.Subscribe<MechanicStatChangedEvent>(Changed);
        EventCenter.Subscribe<PlayerStatChangedEvent>(Stat);
        try
        {
            foreach (int value in new[] { 0, 1, 5, 6, 7, 5, 0 }) attrs.SetValue(id, value);
            Check(changes == 5 && wrong == 0 && attrs.TryGetMechanic(out var data) && data.StackCount == 0, "机制通知");
        }
        finally
        {
            EventCenter.Unsubscribe<MechanicStatChangedEvent>(Changed);
            EventCenter.Unsubscribe<PlayerStatChangedEvent>(Stat);
        }
        log("PASS A08");

        var prefab = new GameObject("PoolProbe");
        prefab.AddComponent<PartyPlayerProbe>();
        var pool = GlobalPoolManager.GetPool(prefab);
        GameObject prior = null;
        for (int n = 1; n <= 2; ++n)
        {
            Vector3 point = new Vector3(1, 2, n);
            var item = GlobalPoolManager.SpawnConfigured(prefab, point, Quaternion.identity, null,
                obj => obj.GetComponent<PartyPlayerProbe>().Generation = n);
            var probe = item.GetComponent<PartyPlayerProbe>();
            Check(probe.Observed == n && probe.Position == point && (n == 1 || item == prior), "出池顺序");
            prior = item;
            GlobalPoolManager.Return(item);
        }
        try
        {
            GlobalPoolManager.SpawnConfigured(prefab, Vector3.zero, Quaternion.identity, null,
                obj => throw new InvalidOperationException("预期失败"));
        }
        catch (InvalidOperationException ex) when (ex.Message == "预期失败") { }
        Check(pool.CountActive == 0, "初始化失败回收");
        Object.Destroy(prefab);
        log("PASS A07");

        var main = Camera.main;
        var mask = main.cullingMask;
        var bg = main.backgroundColor;
        var flags = main.clearFlags;
        var host = new GameObject("CameraProbe");
        var controller = host.AddComponent<RoleCameraController>();
        var timeline = Resources.Load<TimelineAsset>("PartyProbeShot");
        Check(timeline != null && timeline.duration > 0, "既有相机时间轴");
        int ended = 0;
        GameObject StartShot(int layer)
        {
            var go = new GameObject("Shot");
            var args = new ATEditor.CameraControlParams { timelineAsset = timeline, overrideSettings = true,
                backgroundColor = Color.red, cullingMask = layer };
            controller.PlayCameraTimeline(go, args, ignored => ended++);
            return go;
        }
        var first = StartShot(1);
        var second = StartShot(2);
        Check(!first.activeSelf && ended == 1 && main.cullingMask == 2, "交接");
        second.GetComponent<PlayableDirector>().Stop();
        Check(ended == 2 && main.cullingMask == mask && main.backgroundColor == bg && main.clearFlags == flags, "镜头停止");
        var third = StartShot(3);
        controller.DestroyCamera(third);
        Check(ended == 3 && main.cullingMask == mask, "强制中断");
        var fourth = StartShot(4);
        var director = fourth.GetComponent<PlayableDirector>();
        director.time = timeline.duration - 0.05;
        var limit = Time.realtimeSinceStartup + 3;
        while (ended < 4 && Time.realtimeSinceStartup < limit) await System.Threading.Tasks.Task.Yield();
        Check(ended == 4 && main.cullingMask == mask, "自然结束");
        StartShot(5);
        host.SetActive(false);
        Check(ended == 5 && main.cullingMask == mask, "宿主停用");
        Object.Destroy(host);
        log("PASS A06");
    }
}
