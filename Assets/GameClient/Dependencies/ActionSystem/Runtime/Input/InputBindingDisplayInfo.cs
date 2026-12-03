using System;
using System.Collections.Generic;

namespace ActionSystem
{
    /// <summary>当前输入来源的只读展示快照，不泄露原生输入对象。</summary>
    public readonly struct InputBindingDisplayInfo
    {
        public string Text { get; }
        public IReadOnlyList<string> ControlPaths { get; }
        public InputBindingDisplayInfo(string text, params string[] controlPaths)
        {
            Text = text;
            ControlPaths = Array.AsReadOnly(controlPaths != null ? (string[])controlPaths.Clone() : Array.Empty<string>());
        }
    }

    /// <summary>可选的展示能力；不要求自定义／网络输入来源提供设备信息。</summary>
    public interface IInputBindingDisplaySource
    {
        bool TryGetBindingDisplay(InputDefinition definition, out InputBindingDisplayInfo display);
    }
}
