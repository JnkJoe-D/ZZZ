using System;
using UnityEngine;

namespace ActionSystem
{
    public enum InputPhase
    {
        Started,
        Performed,
        Canceled,
        Held
    }

    /// <summary>按值复制的输入采样。时间戳为输入源指定的单调秒数，与动作时间无关。</summary>
    public readonly struct InputSignal
    {
        public InputDefinition Definition { get; }
        public InputValueKind ValueKind { get; }
        public InputPhase Phase { get; }
        public Vector2 Value { get; }
        public float Scalar => Value.x;
        /// <summary>当前是否按住；按下即时为真，与 Held 长按事件分开。</summary>
        public bool IsPressed { get; }
        public double Timestamp { get; }

        // Canceled 表示交互取消，不推断物理松手；由输入源提供真实状态。
        public InputSignal(InputDefinition definition, InputPhase phase, Vector2 value,
            bool isPressed, double timestamp)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            Definition = definition;
            ValueKind = definition.ValueKind;
            Phase = phase;
            Value = value;
            IsPressed = isPressed;
            Timestamp = timestamp;
        }
    }
}
