using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 怪物急停刹车状态。
    /// 播放 RunEnd 动画表现急停惯性；动画结束后自决策切入 WalkState。
    /// 收到攻击指令或受击时允许瞬切打断。
    /// </summary>
    public class MonsterBrakeState : MonsterStateBase
    {
        private ActionConfigAsset _brakeAction;
        private global::ActionSystem.ActionConfigAsset _nativeBrake;

        public override void OnEnter()
        {
            _brakeAction = LocoConfig?.RunEnd;
            _nativeBrake = LocoConfig?.RunEnd;
            if (HasConfiguredAction(_brakeAction))
            {
                SendConfiguredAction(_brakeAction);
            }
            else
            {
                Machine.ChangeState<MonsterWalkState>();
            }
        }

        public override void OnUpdate(float deltaTime)
        {
            if (TryEnterHitStun()) return;
            if (TryEnterAttackFromContext()) return;

            // 刹车动作播放完毕，平滑切入走位
            if (Entity.ActionAccess != null ? LastActionRequest == null || LastActionRequest.IsTerminal :
                HasActionPlayback && CurrentPlayingAction != _brakeAction)
            {
                Machine.ChangeState<MonsterWalkState>();
            }
        }

        public override void OnExit()
        {
            _brakeAction = null;
            _nativeBrake = null;
        }
    }
}
