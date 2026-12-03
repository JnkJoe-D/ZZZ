using System;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration.Generated;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>
    /// 项目移动输入派生：借用 Player 输入，保留旧松手衰减和残留向量语义。
    /// 不采集设备、不驱动 Player；宿主从原输入更新点传入未缩放步长。
    /// </summary>
    [AS.InputAccessDependency(typeof(InputAccess), "Move", "LostMove", "LostRawMove")]
    public sealed class MovementInput : IDisposable
    {
        private readonly AS.ActionSystemPlayer _player;
        private readonly Func<RoleInputConfig> _configuration;
        private AS.ActionInputRuntime _input;
        private AS.InputDefinition _move;
        private AS.EventDefinition _lostMove;
        private AS.EventDefinition _lostRawMove;
        private Vector2 _raw;
        private Vector2 _smoothed;
        private Vector2 _residual;
        private Vector2 _smoothVelocity;
        private Vector2 _residualVelocity;
        private bool _isPressed;
        private bool _disposed;

        public bool IsAvailable { get; private set; }
        public string UnavailableReason { get; private set; }
        private bool CanRead => IsAvailable && _input.IsEnabled && !_input.IsDisposed;
        /// <summary>条件需先判断响应是否开启；输入关闭不应被误当作“没有移动”。</summary>
        public bool IsEnabled => CanRead;
        public Vector2 Raw => CanRead ? _raw : Vector2.zero;
        public Vector2 Smoothed => CanRead ? _smoothed : Vector2.zero;
        public Vector2 Residual => CanRead ? _residual : Vector2.zero;
        public bool IsPressed => CanRead && _isPressed;
        public bool HasMoveInput => Smoothed.sqrMagnitude > 0.001f;
        public bool HasRawMoveInput => Raw.sqrMagnitude > 0.001f;
        public bool HasResidualMoveInput => Residual.sqrMagnitude > 0.01f;

        /// <summary>
        /// 可在 Player 初始化前连接。configuration 返回现有 RoleConfigAsset.InputConfig，
        /// 未提供时沿用旧默认阻尼 0.08／0.12 秒，不增加角色按键或事件引用字段。
        /// </summary>
        public MovementInput(AS.ActionSystemPlayer player, Func<RoleInputConfig> configuration = null)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            _player = player;
            _configuration = configuration;
            _player.InputRuntimeChanged += Connect;
            Connect(_player.InputRuntime);
        }

        private void Connect(AS.ActionInputRuntime input)
        {
            if (_input != null)
            {
                _input.StateChanged -= OnPhysicalInput;
                _input.EnabledChanged -= OnEnabledChanged;
            }
            _input = null;
            _move = null;
            _lostMove = _lostRawMove = null;
            IsAvailable = false;
            UnavailableReason = null;
            Clear();
            if (input == null) return;

            if (!AS.InputAccessDependencies.TryValidate(typeof(MovementInput), input, out string reason))
            {
                ReportUnavailable(reason);
                return;
            }
            var access = new InputAccess(input);
            access.TryGetMove(out var move);
            if (move.ValueKind != AS.InputValueKind.Vector2)
            {
                ReportUnavailable("MovementInput 不可用：Move 必须是 Vector2 输入。");
                return;
            }
            access.TryGetLostMove(out _lostMove);
            access.TryGetLostRawMove(out _lostRawMove);
            _move = move;
            _input = input;
            IsAvailable = true;
            _input.StateChanged += OnPhysicalInput;
            _input.EnabledChanged += OnEnabledChanged;
            OnEnabledChanged(_input.IsEnabled);
        }

        private void OnEnabledChanged(bool enabled)
        {
            Clear();
            if (enabled && _input.Inputs.TryGet(_move, out var baseline))
                OnPhysicalInput(new AS.InputPhysicalState(baseline.Definition, baseline.Value,
                    baseline.IsPressed, baseline.Timestamp, isBaseline: true));
        }

        private void ReportUnavailable(string reason)
        {
            UnavailableReason = reason;
#if UNITY_EDITOR
            GLog.Warning(LogTags.Input, reason);
#endif
        }

        private void OnPhysicalInput(AS.InputPhysicalState state)
        {
            if (state.Definition != _move) return;
            bool wasPressed = _isPressed;
            _raw = state.Value;
            _isPressed = state.IsPressed;
            // 物理按住只来自系统采样；旧的 0.01 阈值仅用于移动向量派生。
            if (_raw.sqrMagnitude > 0.01f)
            {
                _smoothed = _raw;
                _smoothVelocity = Vector2.zero;
            }
            if (!state.IsBaseline && wasPressed && !state.IsPressed)
                _input.Controller.SignalEvent(_lostRawMove);
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (_disposed) return;
            if (!CanRead) { Clear(); return; }

            var configuration = _configuration?.Invoke();
            float deceleration = configuration?.MoveInputDecelerationDuration ?? 0.08f;
            float residualDuration = configuration?.MoveInputResidualDuration ?? 0.12f;
            bool hasRaw = _raw.sqrMagnitude > 0.01f;
            bool hadMove = _smoothed.sqrMagnitude > 0.001f;
            if (hasRaw)
            {
                _smoothed = _raw;
                _smoothVelocity = Vector2.zero;
            }
            else if (hadMove && deceleration > 0f)
            {
                _smoothed = Vector2.SmoothDamp(_smoothed, Vector2.zero, ref _smoothVelocity,
                    deceleration, float.MaxValue, unscaledDeltaTime);
                if (_smoothed.sqrMagnitude < 0.001f)
                {
                    _smoothed = Vector2.zero;
                    _smoothVelocity = Vector2.zero;
                }
            }
            else if (hadMove)
            {
                _smoothed = Vector2.zero;
                _smoothVelocity = Vector2.zero;
            }

            if (residualDuration > 0f)
            {
                _residual = Vector2.SmoothDamp(_residual, _raw, ref _residualVelocity,
                    residualDuration, float.MaxValue, unscaledDeltaTime);
                if (_residual.sqrMagnitude < 0.0001f && !hasRaw)
                { _residual = Vector2.zero; _residualVelocity = Vector2.zero; }
            }
            else
            {
                _residual = _raw;
                _residualVelocity = Vector2.zero;
            }

            // 派生状态全部更新后再通知，事件路由可以观察本次一致的向量状态。
            if (hadMove && _smoothed.sqrMagnitude <= 0.001f)
                _input.Controller.SignalEvent(_lostMove);
        }

        /// <summary>关闭或更换连接时清理，不合成输入阶段或停步事件。</summary>
        public void Clear()
        {
            _raw = _smoothed = _residual = _smoothVelocity = _residualVelocity = Vector2.zero;
            _isPressed = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _player.InputRuntimeChanged -= Connect;
            Connect(null);
        }
    }
}
