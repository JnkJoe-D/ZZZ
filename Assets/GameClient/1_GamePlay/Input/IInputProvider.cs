using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>业务读取的移动派生视图。设备采集与输入状态归ActionSystem。</summary>
    public interface IInputProvider
    {
        Vector2 GetMovementDirection();
        Vector2 GetRawMovementDirection();
        Vector2 GetResidualMovementDirection();
        Vector2 GetLastMovementDirection();
        bool HasMoveInput();
        bool HasRawMoveInput();
        bool HasResidualMoveInput();
    }
}
