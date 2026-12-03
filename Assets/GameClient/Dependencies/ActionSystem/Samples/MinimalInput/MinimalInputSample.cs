using ActionSystem.InputSystem;
using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>只观察统一输入出口；原生资产及设备监听由 ActionSystem 内部处理。</summary>
    public sealed class MinimalInputSample : MonoBehaviour
    {
        [SerializeField] private InputBindingAsset _bindings;
        private IActionInputSource _source;
        private readonly InputState _state = new();

        private void OnEnable()
        {
            if (_bindings == null)
            {
                Debug.LogError("请指定输入绑定集。", this);
                return;
            }
            _source = ActionInputRuntime.CreateSource(_bindings);
            _source.StateChanged += _state.Record;
            _source.Signal += OnSignal;
            _source.SynchronizeState();
        }

        private void OnSignal(InputSignal signal)
        {
            _state.Record(signal);
            var now = Time.realtimeSinceStartupAsDouble;
            var taps = _state.GetTapCount(signal.Definition, now - 0.3, now);
            Debug.Log($"[ActionSystem Input] {signal.Definition.SemanticName} {signal.Phase}" +
                $" value={signal.Value} pressed={signal.IsPressed} time={signal.Timestamp:F3} taps(0.3s)={taps}", this);
        }

        private void OnDisable()
        {
            _source?.Dispose();
            _source = null;
            _state.Clear();
        }
    }
}
