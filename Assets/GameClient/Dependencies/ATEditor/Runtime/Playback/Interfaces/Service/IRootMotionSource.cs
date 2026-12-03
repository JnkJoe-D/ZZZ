using System;
using UnityEngine;

namespace ATEditor
{
    /// <summary>可选外部采样源。源负责采样和附加位移，内置运动负责过滤及最终提交。</summary>
    public interface IRootMotionSource
    {
        /// <summary>
        /// 位移已处于世界空间、旋转为局部根旋转；不得再次乘时间倍率。
        /// allowAnimationRootMotion 只抑制动画部分，不抑制源自行维护的重力等附加位移。
        /// 返回值只解除本次连接，不释放借用的源。
        /// </summary>
        IDisposable Bind(Action<Vector3, Quaternion> consume, Func<bool> allowAnimationRootMotion);
    }
}
