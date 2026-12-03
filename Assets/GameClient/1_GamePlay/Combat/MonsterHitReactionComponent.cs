using UnityEngine;
using Game.Framework;

namespace Game.GamePlay
{
    public abstract class MonsterHitReactionComponent : HitReactionComponent
    {
        public event System.Action OnHitTimestampChanged;
        protected void NotifyHitTimestampChanged() => OnHitTimestampChanged?.Invoke();


        public override void Init(CharacterEntity entity)
        {
            base.Init(entity);
        }


        public abstract void OnLogicTick(float logicDeltaTime);
    }
}
