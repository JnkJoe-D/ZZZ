using Game.Framework;
using NPBehave;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 行为树攻击指令下发任务。
    /// 向 Context 写入待播放的动作资产，等待状态机消费并在动作播放完毕后返回 Success。
    /// </summary>
    public class MonsterAttackTask : Task
    {
        private readonly TreeActionAgent _agent;
        private readonly global::ActionSystem.ActionConfigAsset _attackAction;
        private global::ActionSystem.ActionConfigAsset _actualAction;

        public MonsterAttackTask(TreeActionAgent agent, global::ActionSystem.ActionConfigAsset nativeAction) 
            : base("MonsterAttackTask")
        {
            _agent = agent;
            _attackAction = nativeAction;
        }

        private double _startTime;
        private bool _hasStartedPlaying;
        private MonsterAttackIntent _intent;
        private const float TimeoutSeconds = 8.0f;

        protected override void DoStart()
        {
            _actualAction = _attackAction;
            if (_actualAction == null && Blackboard != null && Blackboard.Isset("NextAttackAction"))
            {
                _actualAction = Blackboard.Get<global::ActionSystem.ActionConfigAsset>("NextAttackAction");
            }

            if (_actualAction == null || _agent.Context == null)
            {
                Stopped(false);
                return;
            }

            _startTime = RootNode.Clock.ElapsedTime;
            _hasStartedPlaying = false;
            _agent.Context.Strategy = MonsterStrategy.Attack;
            _intent = _agent.Context.QueueAttack(_actualAction);

            RootNode.Clock.AddUpdateObserver(OnTick);
        }

        private void OnTick()
        {
            var ctx = _agent.Context;
            if (ctx == null || (_agent != null && _agent.IsInHitStun()))
            {
                Finish(false);
                return;
            }

            // 1. 等待真正开始播放该动作
            if (_agent.ActionAccess != null)
            {
                var request = _intent?.Request;
                if (request != null && request.IsTerminal)
                { Finish(request.State == MonsterActionState.Completed); return; }
                _hasStartedPlaying = request?.State == MonsterActionState.Playing;
                if (!_hasStartedPlaying && RootNode.Clock.ElapsedTime - _startTime >= 3f)
                { Finish(false); return; }
            }
            // 3. 超时保护
            if (RootNode.Clock.ElapsedTime - _startTime >= TimeoutSeconds)
            {
                GLog.Warning(LogTags.AI, $"MonsterAttackTask timed out waiting for {_actualAction?.name}");
                Finish(false);
            }
        }

        private void Finish(bool success)
        {
            RootNode.Clock.RemoveUpdateObserver(OnTick);
            _agent.Context?.CancelAttack(_intent);
            Stopped(success);
        }

        protected override void DoStop() => Finish(false);
    }
}
