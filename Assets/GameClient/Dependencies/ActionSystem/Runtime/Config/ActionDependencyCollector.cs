using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ActionSystem
{
    /// <summary>收集静态可达动作；不读取条件、配额或动作 ID，不创建播放实例。</summary>
    public static class ActionDependencyCollector
    {
        private sealed class AssetComparer : IEqualityComparer<ActionConfigAsset>
        {
            public bool Equals(ActionConfigAsset x, ActionConfigAsset y) => ReferenceEquals(x, y);
            public int GetHashCode(ActionConfigAsset value) => RuntimeHelpers.GetHashCode(value);
        }

        internal static IEqualityComparer<ActionConfigAsset> ReferenceComparer { get; } = new AssetComparer();

        public static IReadOnlyList<ActionConfigAsset> Collect(params ActionConfigAsset[] roots)
        {
            if (roots == null) throw new ArgumentNullException(nameof(roots));
            var visited = new HashSet<ActionConfigAsset>(ReferenceComparer);
            var pending = new Stack<ActionConfigAsset>();
            foreach (var root in roots)
            {
                if (root == null) throw new ArgumentException("预加载入口不能包含空动作。", nameof(roots));
                pending.Push(root);
            }
            var actions = new List<ActionConfigAsset>();
            var routes = new List<ActionRoute>();
            var dependencies = new List<ActionConfigAsset>();
            while (pending.Count > 0)
            {
                var action = pending.Pop();
                if (action == null || !visited.Add(action)) continue;
                actions.Add(action);
                if (action.CompleteAction != null) pending.Push(action.CompleteAction);
                action.CollectEffectiveRoutes(routes);
                dependencies.Clear();
                foreach (var route in routes)
                {
                    if (route?.Targets == null) continue;
                    foreach (var target in route.Targets) target?.CollectActionDependencies(dependencies);
                }
                foreach (var dependency in dependencies)
                    if (dependency != null) pending.Push(dependency);
            }
            return actions.AsReadOnly();
        }
    }
}
