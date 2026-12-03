namespace Game.GamePlay
{
    public class ActionRuntimeData : EntityRuntimeDataBase
    {
        public bool IsShortMoveInput => Get<bool>(nameof(IsShortMoveInput));
        public AttackWarningMarker MatchedWarningMarker => Get<AttackWarningMarker>(nameof(MatchedWarningMarker));

        public override void Reset()
        {
            base.Reset();
        }
    }
}
