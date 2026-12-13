namespace Game.GamePlay
{
    public class ActionRuntimeData : EntityRuntimeDataBase
    {
        public bool IsShortMoveInput => Get<bool>(nameof(IsShortMoveInput));
        public AttackWarningMarker MatchedWarningMarker => Get<AttackWarningMarker>(nameof(MatchedWarningMarker));

        // 强化突刺与收招共用同一次扣费快照。当前电压在起手后已经归零。
        public float VoltageSpent => Get<float>(nameof(VoltageSpent));

        public override void Reset()
        {
            base.Reset();
        }
    }
}
