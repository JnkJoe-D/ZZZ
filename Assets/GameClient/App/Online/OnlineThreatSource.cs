using Game.GamePlay;

namespace Game.App
{
    /// <summary>供原队伍和镜头引用的权威威胁来源。预警的位置来自世界，不运行本地 AI。</summary>
    internal sealed class OnlineThreatSource : CharacterEntity
    {
        protected override void InitRequiredComponents() { }
        protected override void SetupGameplayModules() { }
        protected override void OnDestroy()
        {
            CombatWarningManager.HandleEntityRemoved(this);
            base.OnDestroy();
        }
    }
}
