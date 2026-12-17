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
using Game.GamePlay.ActionSystemIntegration.Timeline;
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

        var main = GameCameraManager.Instance.MainCamera;
        var mask = main.cullingMask;
        var flags = main.clearFlags;
        var shot = Resources.Load<GameObject>("PartyProbeShot");
        Check(shot != null && shot.GetComponent<BattleCinematic>()?.Timeline != null, "缺少艾莲演出预制体");
        var timeline = ScriptableObject.CreateInstance<ATEditor.ActionTimeline>();
        var group = new ATEditor.Group("演出");
        timeline.Groups.Add(group);
        var track = group.AddTrack<ATEditor.CameraTrack>();
        track.clips.Add(new ATEditor.CameraAnimationClip { cameraPrefab = shot, StartTime = .25f, Duration = .5f });
        timeline.RecalculateDuration();
        var runner = new ATEditor.ActionRunner(ATEditor.PlayMode.Runtime);
        TimelineCameraHandler StartShot()
        {
            var camera = new TimelineCameraHandler(owner);
            camera.SetCinematicAllowed(false);
            var context = new ATEditor.ProcessContext(owner.gameObject, ATEditor.PlayMode.Runtime);
            context.AddService<ATEditor.ICameraHandler>(camera);
            context.RegisterCleanup(camera.Dispose);
            runner.Play(timeline, context);
            return camera;
        }
        bool Restored() => main.cullingMask == mask && main.clearFlags == flags &&
                           owner.GetComponentInChildren<BattleCinematic>() == null;
        try
        {
            var first = StartShot();
            runner.Tick(.375f);
            Check(Restored(), "未确认不能接管相机");
            first.SetCinematicAllowed(true);
            var activeShot = owner.GetComponentInChildren<BattleCinematic>();
            Check(activeShot != null && main.cullingMask == 1 << LayerMask.NameToLayer("Camera") &&
                  Math.Abs(activeShot.GetComponentInChildren<PlayableDirector>().time - .125) < .001, "延迟确认按片段相位进入");
            runner.Tick(.375f);
            Check(Restored(), "片段自然结束");

            var second = StartShot();
            second.SetCinematicAllowed(true);
            Check(Restored(), "非零起点前保持战斗视角");
            runner.Tick(.25f);
            activeShot.Release();
            Check(owner.GetComponentInChildren<BattleCinematic>() != null, "旧实例不能释放新镜头");
            runner.Stop();
            Check(Restored(), "强制中断");

            var missed = StartShot();
            runner.Tick(.8f);
            missed.SetCinematicAllowed(true);
            Check(Restored(), "跨过片段后不补播");
        }
        finally
        {
            runner.Stop();
            Object.Destroy(timeline);
        }
        await System.Threading.Tasks.Task.Yield();
        log("PASS A06");
    }
}
