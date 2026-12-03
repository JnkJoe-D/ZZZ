using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 怪物攻击执行状态。
    /// OnEnter：从 Context 安全消费 PendingAttack 动作资产，瞬时锁定正向并向动作管线压入指令。
    /// OnUpdate：两阶段生命周期跟踪，等待动作真正启动播放，并在动作播放完毕后退回 IdleState。
    /// </summary>
    public class MonsterAttackState : MonsterStateBase
    {
        private ActionConfigAsset _executingAttack;

        public override void OnEnter()
        {
            var intent = Context?.PendingAttackIntent;
            _executingAttack = Context?.ConsumePendingAttack();
            if (!HasConfiguredAction(_executingAttack))
            {
                Machine.ChangeState<MonsterIdleState>();
                return;
            }

            // 出刀瞬间瞬时锁定正向
            RotateTowardsTarget(0f);

            // 统一通过 OnInput 压指令驱动出刀动作
            bool accepted = SendConfiguredAction(_executingAttack);
            if (intent != null && intent.Action == _executingAttack) intent.Request = LastActionRequest;
            if (!accepted)
            {
                Machine.ChangeState<MonsterIdleState>();
                return;
            }
        }

        public override void OnUpdate(float deltaTime)
        {
            if (TryEnterStun()) return;
            if (TryEnterHitStun()) return;

            if (!HasConfiguredAction(_executingAttack) || !HasActionPlayback)
            {
                Machine.ChangeState<MonsterIdleState>();
                return;
            }

            // 等待本次请求实际开始或结束，不按同名动作猜测会话。
            if (LastActionRequest == null || LastActionRequest.IsTerminal)
                Machine.ChangeState<MonsterIdleState>();
        }

        public override void OnExit()
        {
            _executingAttack = null;
        }
    }
}
