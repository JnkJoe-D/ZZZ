using UnityEngine;

namespace ATEditor
{
    /// <summary>可选的即时世界对齐方向，与一般转向所用的平滑方向分离；零表示当前无方向。</summary>
    public interface IMotionAlignmentDirectionSource
    {
        Vector3 GetAlignmentDirection();
    }
}
