using System;
using System.Reflection;
using Game.GamePlay.ActionSystemIntegration.Generated;
using Game.Online.Motion;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.Online
{
    /// <summary>借用正式输入绑定，转发物理移动和已启用的攻击意图。</summary>
    internal sealed class OnlineAuthorityInput : IDisposable
    {
        private readonly AS.IActionInputSource _source;
        private readonly AS.InputDefinition _move;
        private readonly AS.InputDefinition _lightAttack;
        private readonly AS.InputDefinition _evade;
        private readonly bool _forwardMoveSemantics;
        private readonly Transform _camera;
        private bool _physicalPressed;
        private bool _evadePhysicalPressed;
        private Vector2 _raw;

        public event Action<bool, Vector2> Edge;
        public event Action Strike;
        public event Action<bool, bool> Evade;
        public event Action<WorldMoveIntentKind, Vector2> MoveSemantic;
        public Vector2 RawDirection => _raw;
        public Vector2 Direction => NetworkActionTimelineServices.ProjectMoveDirection(_raw, _camera);

        public OnlineAuthorityInput(AS.ActionSystemConfig config, Transform camera, bool includesCombat, bool supportsEvade,
            bool forwardMoveSemantics = false)
        {
            var bindings = config?.DefaultInputBindings;
            _move = Resolve(bindings, nameof(InputAccess.Move), AS.InputValueKind.Vector2);
            if (includesCombat)
                _lightAttack = Resolve(bindings, nameof(InputAccess.LightAttack), AS.InputValueKind.Button);
            if (supportsEvade)
                _evade = Resolve(bindings, nameof(InputAccess.Evade), AS.InputValueKind.Button);
            _camera = camera;
            _forwardMoveSemantics = forwardMoveSemantics;
            _source = AS.ActionInputRuntime.CreateSource(bindings);
            _source.SetEnabled(false);
            _source.StateChanged += OnPhysical;
            if (_forwardMoveSemantics || _lightAttack != null || _evade != null) _source.Signal += OnSignal;
        }

        private static AS.InputDefinition Resolve(AS.InputSystem.InputBindingAsset bindings, string member, AS.InputValueKind kind)
        {
            var entryId = typeof(InputAccess).GetProperty(member)?.GetCustomAttribute<AS.InputAccessMemberAttribute>()?.EntryId;
            if (bindings != null && entryId != null)
                foreach (var binding in bindings.Bindings)
                    if (binding?.EntryId == entryId && binding.Definition != null && binding.Definition.ValueKind == kind)
                        return binding.Definition;
            throw new InvalidOperationException($"联机动作试点缺少已生成的 {member} 输入定义。");
        }

        private void OnSignal(AS.InputSignal signal)
        {
            if (_forwardMoveSemantics && signal.Definition == _move && signal.IsPressed)
            {
                if (signal.Phase == AS.InputPhase.Performed)
                    MoveSemantic?.Invoke(WorldMoveIntentKind.Performed, Direction);
                else if (signal.Phase == AS.InputPhase.Held)
                    MoveSemantic?.Invoke(WorldMoveIntentKind.Held, Direction);
                return;
            }

            if (signal.Phase != AS.InputPhase.Started) return;
            if (_lightAttack != null && signal.Definition == _lightAttack) Strike?.Invoke();
            else if (_evade != null && signal.Definition == _evade && signal.IsPressed) Evade?.Invoke(true, true);
        }

        public void SetEnabled(bool enabled) => _source.SetEnabled(enabled);

        private void OnPhysical(AS.InputPhysicalState state)
        {
            if (_evade != null && state.Definition == _evade)
            {
                bool changedEvade = _evadePhysicalPressed != state.IsPressed;
                _evadePhysicalPressed = state.IsPressed;
                if (changedEvade && (state.IsBaseline || !state.IsPressed)) Evade?.Invoke(state.IsPressed, false);
                return;
            }
            if (state.Definition != _move) return;
            _raw = state.Value;
            bool changed = _physicalPressed != state.IsPressed;
            _physicalPressed = state.IsPressed;
            if (changed && !state.IsBaseline) Edge?.Invoke(state.IsPressed, Direction);
        }

        public void Dispose()
        {
            _source.StateChanged -= OnPhysical;
            _source.Signal -= OnSignal;
            _source.Dispose();
        }
    }
}
