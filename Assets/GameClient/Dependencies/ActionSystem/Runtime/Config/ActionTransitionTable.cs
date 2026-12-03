using System;
using System.Collections.Generic;
using ATEditor;
using UnityEngine;

namespace ActionSystem
{
    [Serializable]
    public sealed class ActionTransitionItem
    {
        public ActionConfigAsset TargetAction;
        [Tooltip("负数表示使用目标时间轴片段的默认混合。")]
        public float BlendDuration = -1f;
        public bool HasStartTime;
        public float StartTime;
        [Tooltip("源动作以 TransitToAction 衔接本目标时，在 EndTime 提前切换；普通路由不因此延迟执行。")]
        public bool HasEndTime;
        public float EndTime;
    }

    /// <summary>每个源动作按目标维护一份过渡；路由和工作台不各存一份。</summary>
    [Serializable]
    public sealed class ActionTransitionTable
    {
        [SerializeField] private List<ActionTransitionItem> _items = new();
        public IReadOnlyList<ActionTransitionItem> Items => _items.AsReadOnly();

        public ActionTransitionItem GetTransition(ActionConfigAsset target)
        {
            if (target == null) return null;
            foreach (var item in _items)
                if (item != null && item.TargetAction == target) return item;
            return null;
        }

        public void SetOrUpdate(ActionConfigAsset target, float blendDuration,
            bool hasEndTime = false, float endTime = 0f, bool hasStartTime = false, float startTime = 0f)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var item = GetTransition(target);
            if (item == null)
            {
                item = new ActionTransitionItem { TargetAction = target };
                _items.Add(item);
            }
            item.BlendDuration = blendDuration;
            item.HasStartTime = hasStartTime;
            item.StartTime = startTime;
            item.HasEndTime = hasEndTime;
            item.EndTime = endTime;
        }

        internal void Resolve(ActionConfigAsset target, out TimelineTimeParameters time,
            out TimelineTransitionParameters transition)
        {
            var item = GetTransition(target);
            time = new TimelineTimeParameters(item != null && item.HasStartTime ? item.StartTime : 0f);
            transition = new TimelineTransitionParameters(item == null || item.BlendDuration < 0f
                ? (float?)null : item.BlendDuration);
        }
    }
}
