using System;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>物理状态快照，不代表发生了路由事件；基线同步不计为新点击。</summary>
    public readonly struct InputPhysicalState
    {
        public InputDefinition Definition { get; }
        public InputValueKind ValueKind => Definition.ValueKind;
        public Vector2 Value { get; }
        public float Scalar => Value.x;
        public bool IsPressed { get; }
        public double Timestamp { get; }
        public bool IsBaseline { get; }

        public InputPhysicalState(InputDefinition definition, Vector2 value, bool isPressed,
            double timestamp, bool isBaseline = false)
        {
            Definition = definition != null ? definition : throw new ArgumentNullException(nameof(definition));
            Value = value;
            IsPressed = isPressed;
            Timestamp = timestamp;
            IsBaseline = isBaseline;
        }
    }
}
