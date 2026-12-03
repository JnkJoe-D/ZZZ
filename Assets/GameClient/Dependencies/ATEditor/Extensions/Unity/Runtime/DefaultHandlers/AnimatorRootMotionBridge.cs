using System;
using UnityEngine;

namespace ATEditor
{
    /// <summary>将 Animator 提取的根运动交给绑定方，并支持由外部位姿驱动的宿主丢弃增量。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class AnimatorRootMotionBridge : MonoBehaviour
    {
        private object _owner;
        private Action<Animator> _consume;
        private Animator _animator;
        internal bool Capture { get; set; }
        // 属于 Animator 宿主，跨播放会话生效。
        internal bool DiscardRootMotion { get; set; }

        internal void Bind(object owner, Action<Animator> consume)
        {
            if (_owner != null && !ReferenceEquals(_owner, owner))
                throw new InvalidOperationException("同一 Animator 的根运动只能由一个 ActionDirector 持有。");
            _animator = GetComponent<Animator>();
            _owner = owner;
            _consume = consume;
        }

        internal void Unbind(object owner)
        {
            if (!ReferenceEquals(_owner, owner)) return;
            Capture = false;
            _consume = null;
            _owner = null;
        }

        private void OnAnimatorMove()
        {
            if (DiscardRootMotion || _animator == null) return;
            if (_owner != null && Capture) _consume?.Invoke(_animator);
            else if (_animator.applyRootMotion) _animator.ApplyBuiltinRootMotion();
        }
    }
}
