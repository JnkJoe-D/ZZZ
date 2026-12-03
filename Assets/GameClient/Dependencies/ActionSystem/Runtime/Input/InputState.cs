using System;
using System.Collections.Generic;

namespace ActionSystem
{
    /// <summary>唯一的输入状态与点击记录；物理采样不伪造路由阶段。</summary>
    public sealed class InputState
    {
        public const int TapHistoryCapacity = 8;

        private sealed class Entry
        {
            public InputPhysicalState Physical;
            public InputSignal LatestSignal;
            public bool HasSignal;
            public readonly double[] Taps = new double[TapHistoryCapacity];
            public int TapCount;
            public int NextTap;
        }

        private readonly Dictionary<InputDefinition, Entry> _entries = new();

        public void Record(InputPhysicalState state)
        {
            if (state.Definition == null)
                throw new ArgumentException("物理状态必须包含语义定义。", nameof(state));
            if (!_entries.TryGetValue(state.Definition, out var entry))
            {
                entry = new Entry();
                _entries.Add(state.Definition, entry);
            }
            // 真实按下边沿只计一次；随后 Started/Performed/Held 的相同状态不会重复计数。
            if (!state.IsBaseline && state.ValueKind == InputValueKind.Button && state.IsPressed && !entry.Physical.IsPressed)
            {
                entry.Taps[entry.NextTap] = state.Timestamp;
                entry.NextTap = (entry.NextTap + 1) % TapHistoryCapacity;
                entry.TapCount = Math.Min(entry.TapCount + 1, TapHistoryCapacity);
            }
            entry.Physical = state;
        }

        public void Record(InputSignal signal)
        {
            Record(new InputPhysicalState(signal.Definition, signal.Value, signal.IsPressed, signal.Timestamp));
            var entry = _entries[signal.Definition];
            entry.LatestSignal = signal;
            entry.HasSignal = true;
        }

        public bool TryGet(InputDefinition definition, out InputPhysicalState snapshot)
        {
            if (definition != null && _entries.TryGetValue(definition, out var entry))
            {
                snapshot = entry.Physical;
                return true;
            }
            snapshot = default;
            return false;
        }

        /// <summary>查询最近实际发生的交互事件；仅物理采样不会创建事件。</summary>
        public bool TryGetSignal(InputDefinition definition, out InputSignal signal)
        {
            if (definition != null && _entries.TryGetValue(definition, out var entry) && entry.HasSignal)
            {
                signal = entry.LatestSignal;
                return true;
            }
            signal = default;
            return false;
        }

        public bool IsPressed(InputDefinition definition) => TryGet(definition, out var state) && state.IsPressed;

        /// <summary>统计 [since, now] 内的最近八次点击，参数必须与状态使用相同时间域。</summary>
        public int GetTapCount(InputDefinition definition, double since, double now)
        {
            if (definition == null || !_entries.TryGetValue(definition, out var entry)) return 0;
            int count = 0;
            for (int i = 0; i < entry.TapCount; i++)
                if (entry.Taps[i] >= since && entry.Taps[i] <= now) count++;
            return count;
        }

        /// <summary>移除指定输入的状态与点击记录，不影响同一 Controller 的其他输入。</summary>
        public bool Remove(InputDefinition definition) => definition != null && _entries.Remove(definition);

        public void Clear() => _entries.Clear();
    }
}
