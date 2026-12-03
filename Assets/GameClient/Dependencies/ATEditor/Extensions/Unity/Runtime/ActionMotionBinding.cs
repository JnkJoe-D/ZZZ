using System;
using MAnimSystem;
using UnityEngine;

namespace ATEditor
{
    /// <summary>可选模型补偿节点绑定；不保存输入、相机或业务实体。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("ATEditor/Action Motion Binding")]
    public sealed class ActionMotionBinding : MonoBehaviour
    {
        [SerializeField, Tooltip("独立于角色权威根与动画骨骼的模型父节点。留空时使用 Animator 所在的顶层子节点。")]
        private Transform _visualRoot;
        public Transform VisualRoot { get => _visualRoot; set => _visualRoot = value; }

        internal static Animator FindAnimator(Transform owner)
        {
            var animation = owner.GetComponent<AnimComponent>();
            if (animation != null)
            {
                animation.Initialize();
                if (animation.Animator != null) return animation.Animator;
            }
            var animators = owner.GetComponentsInChildren<Animator>(true);
            if (animators.Length > 1)
                throw new InvalidOperationException("存在多个 Animator，请先在 AnimComponent 中绑定实际播放的 Animator。");
            return animators.Length == 1 ? animators[0] : null;
        }
        internal static Transform FindVisualRoot(Transform owner, Animator animator)
        {
            var binding = owner.GetComponent<ActionMotionBinding>();
            Transform visual = binding != null ? binding.VisualRoot : null;
            if (visual == null && animator != null && animator.transform != owner)
            {
                visual = animator.transform;
                while (visual.parent != null && visual.parent != owner) visual = visual.parent;
            }
            if (visual == null || visual == owner || !visual.IsChildOf(owner))
                throw new InvalidOperationException("视觉补偿需要角色根下独立的模型节点，请配置 ActionMotionBinding.VisualRoot。");
            return visual;
        }
    }
}
