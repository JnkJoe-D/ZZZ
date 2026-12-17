using System;
using System.Collections.Generic;
using UnityEngine;

namespace ATEditor
{
    /// <summary>默认根运动过滤及视觉补偿。状态按片段登记，实际移动仍通过 ITransformHandler。</summary>
    public sealed class DefaultRootMotionHandler : IMotionWindowHandler, IMotionWindowScopeHandler, IDisposable
    {
        private enum Kind { Motion, Filter, Collision, Rotation, Visual, Recover, VisualRotation }
        private sealed class Window
        {
            public object Owner;
            public Kind Kind;
            public ClipBase Clip;
            public Quaternion EnterRotation;
            public float Yaw, Sign, NormalizedTime, EnteredAt;
        }
        private readonly Transform _owner;
        private readonly ITransformHandler _motor;
        private readonly Animator _animator;
        private readonly AnimatorRootMotionBridge _bridge;
        private readonly bool _previousRootMotion;
        private readonly ProcessContext _context;
        private readonly Func<bool> _allowsRootMotion;
        private readonly IMotionAlignmentDirectionSource _alignmentDirections;
        private IDisposable _sourceBinding;
        private readonly List<Window> _windows = new List<Window>();
        private DefaultVisualOffsetController _visual;
        private RaycastHit[] _hits = new RaycastHit[16];
        private bool _disposed, _closed, _isSeeking;
        private float _alignTime, _alignDuration, _alignmentStartedAt;
        private Quaternion _alignStart, _alignTarget;

        public bool IsSeeking
        {
            get => _isSeeking || _context != null && _context.IsSeeking;
            set { _isSeeking = value; if (value) _alignDuration = 0f; }
        }
        public DefaultRootMotionHandler(Transform owner, ITransformHandler motor)
            : this(owner, motor, null, null) { }

        internal DefaultRootMotionHandler(Transform owner, ITransformHandler motor,
            ProcessContext context, Func<bool> allowsRootMotion, IRootMotionSource source = null)
        {
            _owner = owner;
            _motor = motor;
            _context = context;
            _allowsRootMotion = allowsRootMotion;
            _alignmentDirections = context?.GetService<IMotionAlignmentDirectionSource>() ?? motor as IMotionAlignmentDirectionSource;
            if (owner == null) return;
            _animator = ActionMotionBinding.FindAnimator(owner);
            if (source != null)
            {
                _sourceBinding = source.Bind(ApplySourceMotion, allowsRootMotion);
                return;
            }
            if (_animator == null) return;
            var bridge = _animator.GetComponent<AnimatorRootMotionBridge>();
            if (bridge == null) bridge = _animator.gameObject.AddComponent<AnimatorRootMotionBridge>();
            // 先确认所有权，失败时不得改变别的宿主的 Animator 状态。
            bridge.Bind(this, animator => ApplyRootMotion(animator.deltaPosition, animator.deltaRotation));
            _bridge = bridge;
            _previousRootMotion = _animator.applyRootMotion;
            _animator.applyRootMotion = true;
            // 窗口内外都经过同一个运动执行端；暂停／Seek 时也不能落回 Unity 自动位移。
            _bridge.Capture = true;
        }
        private bool ContextUnavailable => _disposed || _closed || IsSeeking ||
            _context != null && _context.IsInterrupted;
        private bool Suppressed => ContextUnavailable || _allowsRootMotion != null && !_allowsRootMotion();
        private Vector3 GetAlignmentDirection() => _alignmentDirections != null
            ? _alignmentDirections.GetAlignmentDirection() : _motor.GetInputDirection(true);
        private DefaultVisualOffsetController Visual => _visual ??= new DefaultVisualOffsetController(
            ActionMotionBinding.FindVisualRoot(_owner, _animator));

        public void EnterWindow(object owner, ClipBase clip)
        {
            if (_disposed || _closed) return;
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            Kind kind;
            switch (clip)
            {
                case MotionFilterClip _: kind = Kind.Motion; break;
                case RotationFilterClip _: kind = Kind.Rotation; break;
                case VisualOffsetClip _: kind = Kind.Visual; break;
                case VisualOffsetRecoverClip _: kind = Kind.Recover; break;
                case VisualRotationOffsetClip _: kind = Kind.VisualRotation; break;
                default: throw new ArgumentException("不是受支持的运动窗口片段。", nameof(clip));
            }
            Open(owner, clip, kind);
        }
        private void Open(object owner, ClipBase clip, Kind kind)
        {
            if (_disposed || _closed) return;
            if (kind == Kind.Visual || kind == Kind.Recover || kind == Kind.VisualRotation) _ = Visual;
            var state = new Window { Owner = owner, Clip = clip, Kind = kind, EnteredAt = _context?.CurrentTime ?? 0f };
            if (kind == Kind.Rotation)
            {
                _alignDuration = 0f;
                state.EnterRotation = _motor?.GetRotation() ?? _owner.rotation;
            }
            _windows.Add(state);
            if (kind == Kind.VisualRotation)
            {
                var settings = (VisualRotationOffsetClip)clip;
                if (settings.snapRootOnEnter && !Suppressed && _motor != null)
                {
                    var direction = Vector3.ProjectOnPlane(GetAlignmentDirection(), Vector3.up);
                    if (direction.sqrMagnitude > 0.000001f) _motor.FaceToImmediately(direction);
                }
                ApplyVisualYaw();
            }
        }
        public void UpdateWindow(object owner, float normalizedTime)
        {
            foreach (var window in _windows)
                if (ReferenceEquals(window.Owner, owner)) window.NormalizedTime = Mathf.Clamp01(normalizedTime);
            ApplyVisualYaw();
        }
        public void ExitWindow(object owner)
        {
            int index = _windows.FindIndex(window => ReferenceEquals(window.Owner, owner));
            if (index < 0) return;
            var removed = _windows[index];
            bool topRotation = ReferenceEquals(Find(Kind.Rotation), removed);
            _windows.RemoveAt(index);
            if (IsSeeking) _alignDuration = 0f;
            if (topRotation && Find(Kind.Rotation) == null && !Suppressed) BeginAlignment(removed);
            if (removed.Kind == Kind.Recover && Find(Kind.Recover) == null) _visual?.ResetPosition();
            if (removed.Kind == Kind.VisualRotation) ApplyVisualYaw();
        }
        private Window Find(Kind kind)
        {
            for (int i = _windows.Count - 1; i >= 0; i--)
                if (_windows[i].Kind == kind || _windows[i].Kind == Kind.Motion &&
                    (kind == Kind.Filter || kind == Kind.Collision)) return _windows[i];
            return null;
        }
        private void CloseLatest(Kind kind)
        {
            var window = Find(kind);
            if (window != null) ExitWindow(window.Owner);
        }
        private void ApplyVisualYaw()
        {
            var window = Find(Kind.VisualRotation);
            if (window == null) { _visual?.SetYaw(0f); return; }
            var clip = (VisualRotationOffsetClip)window.Clip;
            float weight = clip.autoRecoverInWindow && clip.fadeCurve != null
                ? clip.fadeCurve.Evaluate(window.NormalizedTime) : 1f;
            Visual.SetYaw(clip.initialCounterYaw * weight);
        }
        private void BeginAlignment(Window window)
        {
            var clip = (RotationFilterClip)window.Clip;
            if (clip.axisMask.FilterY || clip.exitAlignMode == RotationExitAlignMode.None || _motor == null) return;
            Quaternion target;
            if (clip.exitAlignMode == RotationExitAlignMode.SnapToInputDirection)
            {
                var direction = Vector3.ProjectOnPlane(GetAlignmentDirection(), Vector3.up);
                if (direction.sqrMagnitude <= 0.000001f) return;
                target = Quaternion.LookRotation(direction);
            }
            else target = window.EnterRotation * Quaternion.Euler(0f, (window.Sign < 0f ? -1f : 1f) * clip.targetRelativeYaw, 0f);
            _alignTarget = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
            _alignStart = _motor.GetRotation();
            _alignTime = 0f;
            _alignmentStartedAt = _context?.CurrentTime ?? 0f;
            _alignDuration = Mathf.Max(0f, clip.alignBlendDuration);
            if (_alignDuration == 0f) _motor.SetRotation(_alignTarget);
        }
        public void Tick(float deltaTime) => Advance(deltaTime, deltaTime);
        internal void TickTimeline(float time, float deltaTime)
        {
            // 本步末尾才退出的窗口，不能倒用这一步的 dt 提前完成退出对齐。
            float alignmentDelta = Mathf.Clamp(time - _alignmentStartedAt - _alignTime, 0f, Mathf.Max(0f, deltaTime));
            var recover = Find(Kind.Recover);
            float recoveryDelta = recover != null
                ? Mathf.Clamp(time - recover.EnteredAt, 0f, Mathf.Max(0f, deltaTime)) : 0f;
            Advance(recoveryDelta, alignmentDelta);
        }
        private void Advance(float deltaTime, float alignmentDelta)
        {
            if (Suppressed) { if (IsSeeking) _alignDuration = 0f; return; }
            var recover = Find(Kind.Recover);
            if (recover != null) Visual.Recover(Vector3.zero, Mathf.Max(0f, ((VisualOffsetRecoverClip)recover.Clip).recoverySpeed) * deltaTime);
            if (_alignDuration <= 0f || _motor == null) return;
            _alignTime += alignmentDelta;
            _motor.SetRotation(Quaternion.Slerp(_alignStart, _alignTarget, Mathf.Clamp01(_alignTime / _alignDuration)));
            if (_alignTime >= _alignDuration) _alignDuration = 0f;
        }
        public void CompleteAlignment()
        {
            if (_disposed || IsSeeking || _alignDuration <= 0f || _motor == null) return;
            _motor.SetRotation(_alignTarget);
            _alignDuration = 0f;
        }
        internal void EndPlayback(bool interrupted)
        {
            if (!interrupted) CompleteAlignment();
            _closed = true;
            _alignDuration = 0f;
            _windows.Clear();
            try { _visual?.Dispose(); }
            finally
            {
                var binding = _sourceBinding;
                _sourceBinding = null;
                binding?.Dispose();
            }
        }

        public void ApplyRootMotion(Vector3 worldDelta, Quaternion localRotationDelta)
        {
            if (Suppressed || _motor == null) return;
            ApplySample(worldDelta, localRotationDelta);
        }
        private void ApplySourceMotion(Vector3 worldDelta, Quaternion localRotationDelta)
        {
            // 源已经抑制暂停／关闭时的动画部分，剩余重力必须继续按业务时钟提交。
            if (ContextUnavailable || _motor == null) return;
            ApplySample(worldDelta, localRotationDelta);
        }
        // 外部位姿驱动的宿主关闭根运动后，只提交手动采样的模型增量，不移动或旋转实体。
        internal void ApplyVisualMotion(Vector3 worldDelta, float deltaTime)
        {
            if (ContextUnavailable || _motor == null || deltaTime <= 0f) return;
            ApplyVisualDelta(Vector3.ProjectOnPlane(worldDelta, Vector3.up), _motor.GetRotation(), deltaTime);
        }

        private void ApplyVisualDelta(Vector3 horizontal, Quaternion rotation, float manualDeltaTime = 0f)
        {
            var visual = Find(Kind.Visual);
            var recover = Find(Kind.Recover);
            if (visual == null && recover == null) return;
            var mode = visual != null ? ((VisualOffsetClip)visual.Clip).visualOffsetMode : MotionWindowVisualOffsetMode.None;
            Visual.ApplyDelta(horizontal, rotation, mode, recover != null);
            // 常规播放由 TickTimeline 推进回收。关闭根运动的手动播放由宿主提供同一步长。
            if (recover != null && manualDeltaTime > 0f)
                Visual.Recover(Vector3.zero, Mathf.Max(0f, ((VisualOffsetRecoverClip)recover.Clip).recoverySpeed) * manualDeltaTime);
        }

        private void ApplySample(Vector3 worldDelta, Quaternion localRotationDelta)
        {
            var rotation = _motor.GetRotation();
            var rawHorizontal = Vector3.ProjectOnPlane(worldDelta, Vector3.up);
            var vertical = worldDelta - rawHorizontal;
            var local = Quaternion.Inverse(rotation) * rawHorizontal;
            var filter = Find(Kind.Filter);
            var mode = filter != null ? ((MotionFilterClip)filter.Clip).localDeltaFilterMode : MotionWindowLocalDeltaFilterMode.None;
            if (mode == MotionWindowLocalDeltaFilterMode.ZeroLocalX || mode == MotionWindowLocalDeltaFilterMode.ZeroLocalXZ) local.x = 0f;
            if (mode == MotionWindowLocalDeltaFilterMode.ZeroLocalZ || mode == MotionWindowLocalDeltaFilterMode.ZeroLocalXZ) local.z = 0f;
            var horizontal = rotation * local;
            var collision = Find(Kind.Collision);
            if (collision != null && ((MotionFilterClip)collision.Clip).collisionMode == RootMotionCollisionMode.StopAtObstacle)
                horizontal = ClampToObstacle(horizontal, ((MotionFilterClip)collision.Clip).obstacleMask);
            var delta = horizontal + vertical;
            if (delta.sqrMagnitude > 0f) _motor.Move(delta);

            ApplyVisualDelta(rawHorizontal, rotation);

            var rotationWindow = Find(Kind.Rotation);
            if (rotationWindow != null)
            {
                var settings = (RotationFilterClip)rotationWindow.Clip;
                var euler = localRotationDelta.eulerAngles;
                float yaw = settings.axisMask.FilterY ? 0f : Mathf.DeltaAngle(0f, euler.y);
                if (settings.lockToSingleDirection && Mathf.Abs(yaw) > 0.0001f)
                {
                    if (rotationWindow.Sign == 0f && Mathf.Abs(yaw) > 0.01f) rotationWindow.Sign = Mathf.Sign(yaw);
                    else if (rotationWindow.Sign != 0f && Mathf.Sign(yaw) != rotationWindow.Sign) yaw = 0f;
                }
                if (settings.enableMaxAngleLimit && settings.maxAccumulatedAngle > 0f)
                    yaw = Mathf.Clamp(rotationWindow.Yaw + yaw, -settings.maxAccumulatedAngle, settings.maxAccumulatedAngle) - rotationWindow.Yaw;
                rotationWindow.Yaw += yaw;
                localRotationDelta = Quaternion.Euler(settings.axisMask.FilterX ? 0f : Mathf.DeltaAngle(0f, euler.x),
                    yaw, settings.axisMask.FilterZ ? 0f : Mathf.DeltaAngle(0f, euler.z));
            }
            _motor.SetRotation(_motor.GetRotation() * localRotationDelta);
        }

        // 旧直接调用接口继续保留；时间轴 Process 优先使用带所属实例的登记接口。
        public void EnableLocalDeltaFilter(MotionWindowLocalDeltaFilterMode mode) =>
            Open(new object(), new MotionFilterClip { localDeltaFilterMode = mode }, Kind.Filter);
        public void DisableLocalDeltaFilter() => CloseLatest(Kind.Filter);
        public void EnableCollisionMode(RootMotionCollisionMode mode, LayerMask mask) =>
            Open(new object(), new MotionFilterClip { collisionMode = mode, obstacleMask = mask }, Kind.Collision);
        public void DisableCollisionMode() => CloseLatest(Kind.Collision);
        public void EnableRotationFilter(RotationFilterClip clip) { if (clip != null) Open(new object(), clip, Kind.Rotation); }
        public void DisableRotationFilter() => CloseLatest(Kind.Rotation);
        public void EnableVisualOffset(MotionWindowVisualOffsetMode mode) =>
            Open(new object(), new VisualOffsetClip { visualOffsetMode = mode }, Kind.Visual);
        public void DisableVisualOffset() => CloseLatest(Kind.Visual);
        public void EnableVisualOffsetRecover(float speed) =>
            Open(new object(), new VisualOffsetRecoverClip { recoverySpeed = speed }, Kind.Recover);
        public void DisableVisualOffsetRecover() => CloseLatest(Kind.Recover);
        public void EnableVisualRotationOffset(VisualRotationOffsetClip clip) { if (clip != null) Open(new object(), clip, Kind.VisualRotation); }
        public void UpdateVisualRotationOffset(float normalizedTime)
        {
            var window = Find(Kind.VisualRotation);
            if (window != null) UpdateWindow(window.Owner, normalizedTime);
        }
        public void DisableVisualRotationOffset() => CloseLatest(Kind.VisualRotation);

        private Vector3 ClampToObstacle(Vector3 delta, LayerMask mask)
        {
            if (_owner == null || _motor == null) return delta;
            float distance = delta.magnitude;
            if (distance <= 0.000001f) return Vector3.zero;
            float radius = Mathf.Max(0.01f, _motor.GetRadius());
            float half = Mathf.Max(0f, _motor.GetHeight() * 0.5f - radius);
            var center = _owner.TransformPoint(_motor.GetCenter());
            int count;
            do
            {
                count = Physics.CapsuleCastNonAlloc(center + _owner.up * half, center - _owner.up * half, radius,
                    delta / distance, _hits, distance, mask, QueryTriggerInteraction.Ignore);
                if (count < _hits.Length) break;
                Array.Resize(ref _hits, _hits.Length * 2);
            } while (true);
            float allowed = distance;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider != null && !_hits[i].collider.transform.IsChildOf(_owner))
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, _hits[i].distance - 0.01f));
            }
            return delta * (allowed / distance);
        }


        public void Dispose()
        {
            if (_disposed) return;
            EndPlayback(true);
            _disposed = true;
            _bridge?.Unbind(this);
            if (_animator != null && _bridge != null) _animator.applyRootMotion = _previousRootMotion;
        }
    }
}
