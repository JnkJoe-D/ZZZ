using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    // 窗口与指令共用收集顺序、差异提示及写入逻辑。不依赖项目联机服务。
    internal static class RoutePriorityService
    {
        internal sealed class Row
        {
            internal ScriptableObject Owner;
            internal ActionRoute Route;
            internal int Index, Order;
            internal string Target, Input, Window, Search, Source;
            internal bool Mismatch;
        }

        private static IEnumerable<T> Find<T>() where T : ScriptableObject =>
            AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets" })
                .Select(id => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(id))).Where(a => a);

        internal static void Scan(List<ScriptableObject> assets,
            Dictionary<ActionRouteSetAsset, List<ActionConfigAsset>> users)
        {
            assets.Clear();
            users.Clear();
            foreach (var action in Find<ActionConfigAsset>().OrderBy(a => a.ID))
            {
                assets.Add(action);
                if (action.RouteSets == null) continue;
                foreach (var set in action.RouteSets)
                {
                    if (!set) continue;
                    if (!users.TryGetValue(set, out var list)) users[set] = list = new();
                    if (!list.Contains(action)) list.Add(action);
                }
            }
            assets.AddRange(Find<ActionRouteSetAsset>().OrderBy(s => s.name));
        }

        internal static string Label(ScriptableObject asset) =>
            asset is ActionConfigAsset a ? $"{a.ID}  {a.name}" : "集  " + asset.name;

        internal static List<ActionRoute> Routes(ScriptableObject asset) =>
            asset is ActionConfigAsset a ? a.Routes : ((ActionRouteSetAsset)asset).Routes;

        internal static void BuildRows(IEnumerable<ScriptableObject> assets, ScriptableObject selected,
            bool overview, bool byPriority, List<Row> rows)
        {
            rows.Clear();
            if (!overview && !selected) return;
            void Add(ScriptableObject owner)
            {
                var routes = Routes(owner);
                if (routes == null) return;
                for (int i = 0; i < routes.Count; i++)
                {
                    var route = routes[i];
                    if (route == null) continue;
                    var trigger = route.Trigger;
                    var input = trigger is IntentCommandTrigger cmd
                        ? (cmd.RequiredInput ? (string.IsNullOrWhiteSpace(cmd.RequiredInput.SemanticName) ? cmd.RequiredInput.name : cmd.RequiredInput.SemanticName) : "缺少输入") + " · " + cmd.RequiredPhase
                        : trigger?.GetType().Name ?? "缺少触发器";
                    var window = trigger?.RequiredWindow?.Tag ?? "无窗口";
                    string inputAsset = trigger is IntentCommandTrigger intent && intent.RequiredInput
                        ? intent.RequiredInput.name : "";
                    var target = route.Targets == null ? "" : string.Join(" + ", route.Targets.Select(t =>
                        t is ActionRouteTarget at && at.Action ? Label(at.Action) : t?.DisplayName ?? "空目标"));
                    string source = !overview && owner == selected ? "自身" : owner.name;
                    rows.Add(new Row
                    {
                        Owner = owner, Index = i, Route = route, Order = rows.Count, Target = target,
                        Input = input, Window = window, Source = source + "  #" + (i + 1),
                        Search = $"{Label(owner)} {inputAsset} {input} {window} {target}"
                    });
                }
            }

            var owners = new HashSet<ScriptableObject>();
            foreach (var asset in assets)
            {
                if (!asset || (!overview && asset != selected)) continue;
                if (owners.Add(asset)) Add(asset);
                if (asset is ActionConfigAsset action && action.RouteSets != null)
                    foreach (var set in action.RouteSets)
                        if (set && (!overview || owners.Add(set))) Add(set);
            }

            // 仅标记同输入、同目标的缓冲/执行差异。窗口和附加条件未必重叠，不能断定冲突。
            foreach (var group in rows.Where(r => r.Route.Trigger is IntentCommandTrigger &&
                         r.Route.GetActionTarget()?.Action != null &&
                         r.Route.Trigger.RequiredWindow is ATEditor.BufferRouteWindow or ATEditor.ExecuteRouteWindow)
                     .GroupBy(r => new { Scope = overview ? r.Owner : selected, Input = ((IntentCommandTrigger)r.Route.Trigger).RequiredInput,
                         Phase = ((IntentCommandTrigger)r.Route.Trigger).RequiredPhase, Target = r.Route.GetActionTarget().Action }))
            {
                if (!group.Any(r => r.Route.Trigger.RequiredWindow is ATEditor.BufferRouteWindow) ||
                    !group.Any(r => r.Route.Trigger.RequiredWindow is ATEditor.ExecuteRouteWindow) ||
                    group.Select(r => r.Route.Priority).Distinct().Count() < 2) continue;
                foreach (var row in group) row.Mismatch = true;
            }
            if (byPriority) rows.Sort((a, b) => a.Route.Priority == b.Route.Priority
                ? a.Order.CompareTo(b.Order) : b.Route.Priority.CompareTo(a.Route.Priority));
        }

        internal static void SetPriority(Row row, int priority)
        {
            var routes = Routes(row.Owner);
            if (routes == null || row.Index >= routes.Count || routes[row.Index] != row.Route)
                throw new InvalidOperationException("路由来源已变动，请重新查询。");
            Undo.RecordObject(row.Owner, "修改路由优先级");
            row.Route.Priority = priority;
            EditorUtility.SetDirty(row.Owner);
        }
    }
}
