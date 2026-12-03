using ATEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>动态借用实体的有效目标，不保存目标快照，也不启动默认物理索敌。</summary>
    public sealed class TimelineTargetFinder : IATTargetFinder
    {
        private readonly CharacterEntity _entity;

        public TimelineTargetFinder(CharacterEntity entity)
        {
            _entity = entity;
        }

        public Transform FindTarget(GameObject owner) =>
            _entity != null ? _entity.TargetFinder?.GetEffectiveTarget() : null;
    }
}
