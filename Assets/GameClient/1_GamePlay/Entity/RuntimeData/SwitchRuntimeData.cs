namespace Game.GamePlay
{
    public class SwitchRuntimeData : EntityRuntimeDataBase
    {
        public bool IsSwitchOutPending => Get<bool>(nameof(IsSwitchOutPending));
        public bool HideOnSwitchExecute => Get<bool>(nameof(HideOnSwitchExecute));

        internal void SetPending(bool pending, bool hideOnExecute = false)
        {
            Set(nameof(HideOnSwitchExecute), pending && hideOnExecute);
            Set(nameof(IsSwitchOutPending), pending);
        }
    }
}
