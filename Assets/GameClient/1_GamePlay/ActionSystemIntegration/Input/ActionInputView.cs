using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>供原业务运动与相机读取当前角色的移动派生数据，不采集或写入输入。</summary>
    public sealed class ActionInputView : IInputProvider
    {
        private readonly MovementInput _movement;
        public ActionInputView(MovementInput movement) => _movement = movement;
        public Vector2 GetMovementDirection() => _movement.Smoothed;
        public Vector2 GetRawMovementDirection() => _movement.Raw;
        public Vector2 GetResidualMovementDirection() => _movement.Residual;
        public Vector2 GetLastMovementDirection() => _movement.Residual;
        public bool HasMoveInput() => _movement.HasMoveInput;
        public bool HasRawMoveInput() => _movement.HasRawMoveInput;
        public bool HasResidualMoveInput() => _movement.HasResidualMoveInput;
    }
}
