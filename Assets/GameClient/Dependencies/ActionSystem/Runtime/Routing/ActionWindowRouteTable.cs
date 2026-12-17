// 提炼来源：Assets/GameClient/1_GamePlay/Action/Route/ActionWindowRouteTable.cs。
using System;
using System.Collections.Generic;
using ATEditor;

namespace ActionSystem
{
    public readonly struct RouteWindowKey : IEquatable<RouteWindowKey>
    {
        public readonly Type WindowType;
        public readonly string Tag;

        public RouteWindowKey(RouteWindow window)
        {
            if (window == null)
            {
                WindowType = null;
                Tag = string.Empty;
            }
            else
            {
                WindowType = window.GetType();
                Tag = window.Tag ?? string.Empty;
            }
        }

        public RouteWindowKey(Type windowType, string tag)
        {
            WindowType = windowType;
            Tag = tag ?? string.Empty;
        }

        /// <summary> 全局/无窗口键：表示未挂载任何特定窗口的全局事件/直接切换路由 </summary>
        public static readonly RouteWindowKey Global = new(null, string.Empty);

        public bool IsGlobal => WindowType == null;

        public bool Equals(RouteWindowKey other)
        {
            return WindowType == other.WindowType && string.Equals(Tag, other.Tag, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => obj is RouteWindowKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((WindowType != null ? WindowType.GetHashCode() : 0) * 397)
                    ^ (Tag != null ? StringComparer.Ordinal.GetHashCode(Tag) : 0);
            }
        }

        public override string ToString() => IsGlobal ? "[Global]" : $"[{WindowType?.Name}] {Tag}";
    }

    internal readonly struct WindowRouteEntry
    {
        public ActionRoute Route { get; }
        public int Order { get; }
        public WindowRouteEntry(ActionRoute route, int order) { Route = route; Order = order; }
    }

    /// <summary>每个播放会话构建一次分桶快照；集合顺序来自旧继承合并规则。</summary>
    internal sealed class ActionWindowRouteTable
    {
        private readonly Dictionary<RouteWindowKey, WindowRouteEntry[]> _windowBuckets = new();
        private WindowRouteEntry[] _globalRoutes = Array.Empty<WindowRouteEntry>();

        public void SetBucket(RouteWindowKey key, WindowRouteEntry[] routes)
        {
            if (key.IsGlobal) _globalRoutes = routes;
            else _windowBuckets[key] = routes;
        }

        // 仅查询本会话是否配置事件，不绕过提交时的窗口和条件检查。
        internal bool ContainsEvent(EventDefinition definition)
        {
            bool Matches(WindowRouteEntry[] entries)
            {
                foreach (var entry in entries)
                    if (entry.Route.Trigger is SystemEventTrigger trigger && trigger.EventType == definition)
                        return true;
                return false;
            }
            if (Matches(_globalRoutes)) return true;
            foreach (var entries in _windowBuckets.Values)
                if (Matches(entries)) return true;
            return false;
        }

        public void CollectRoutes(RouteWindow activeWindow, RouteWindowRouter windows, List<WindowRouteEntry> results)
        {
            results.Clear();
            results.AddRange(_globalRoutes);
            foreach (var bucket in _windowBuckets)
            {
                bool matches = activeWindow != null
                    ? bucket.Key.Equals(new RouteWindowKey(activeWindow)) : windows.IsOpen(bucket.Key);
                if (matches) results.AddRange(bucket.Value);
            }
            // 字典枚举顺序不能替代原配置顺序，跨窗口仍按合并后的稳定序号裁决。
            results.Sort((a, b) => a.Order.CompareTo(b.Order));
        }
    }

    internal static class ActionRouteTableBuilder
    {
        public static ActionWindowRouteTable BuildTable(ActionConfigAsset action, ActionConfigAsset previousAction)
        {
            var table = new ActionWindowRouteTable();
            var effectiveRoutes = new List<ActionRoute>();
            ActionRouteRuntimeResolver.ResolveEffectiveRoutes(action, previousAction, effectiveRoutes);
            var bucketMap = new Dictionary<RouteWindowKey, List<WindowRouteEntry>>();
            var globalList = new List<WindowRouteEntry>();
            for (int i = 0; i < effectiveRoutes.Count; i++)
            {
                var route = effectiveRoutes[i];
                if (route?.Trigger == null || !route.IsValid()) continue;
                var entry = new WindowRouteEntry(route, i);
                var window = route.Trigger.RequiredWindow;
                if (window == null || !window.IsValid) globalList.Add(entry);
                else
                {
                    var key = new RouteWindowKey(window);
                    if (!bucketMap.TryGetValue(key, out var list))
                    {
                        list = new List<WindowRouteEntry>();
                        bucketMap.Add(key, list);
                    }
                    list.Add(entry);
                }
            }
            table.SetBucket(RouteWindowKey.Global, globalList.ToArray());
            foreach (var bucket in bucketMap) table.SetBucket(bucket.Key, bucket.Value.ToArray());
            return table;
        }
    }

    /// <summary>从旧动态窗口解析器提炼合并顺序；直接前置资产只展开私有路由和共享路由集。</summary>
    internal static class ActionRouteRuntimeResolver
    {
        public static void ResolveEffectiveRoutes(ActionConfigAsset currentAction,
            ActionConfigAsset previousAction, List<ActionRoute> outResults)
        {
            outResults.Clear();
            var selfRoutes = new List<ActionRoute>();
            currentAction.CollectEffectiveRoutes(selfRoutes);
            if (currentAction.InheritMode != RouteInheritMode.None && previousAction != null)
            {
                var previousRoutes = new List<ActionRoute>();
                previousAction.CollectEffectiveRoutes(previousRoutes);
                bool inheritedFirst = currentAction.InheritMode == RouteInheritMode.InheritPrioritizeInherited;
                bool overrideSelf = currentAction.InheritMode == RouteInheritMode.InheritAndOverrideSelf;
                if (inheritedFirst)
                {
                    AppendInheritedRoutes(previousRoutes, currentAction, outResults);
                    if (!overrideSelf) AppendRoutes(selfRoutes, outResults);
                }
                else
                {
                    if (!overrideSelf) AppendRoutes(selfRoutes, outResults);
                    AppendInheritedRoutes(previousRoutes, currentAction, outResults);
                }
                return;
            }
            AppendRoutes(selfRoutes, outResults);
        }

        private static void AppendRoutes(IReadOnlyList<ActionRoute> source, List<ActionRoute> target)
        {
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null) target.Add(source[i]);
        }

        private static void AppendInheritedRoutes(IReadOnlyList<ActionRoute> source,
            ActionConfigAsset currentAction, List<ActionRoute> target)
        {
            for (int i = 0; i < source.Count; i++)
            {
                var route = source[i];
                // 旧版通过 ID 和单目标字段排除返回当前动作；改为资产身份和唯一动作槽。
                if (route != null && route.GetActionTarget()?.Action != currentAction) target.Add(route);
            }
        }
    }
}
