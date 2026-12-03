namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>新动作路径的受击出口，招架反制无需区分玩家或怪物实现。</summary>
    public interface IActionHitReactionReceiver
    {
        CharacterEntity OwnerEntity { get; }
        ActorActionBridge Bridge { get; }
        ActorActionRequest LastRequest { get; }
        ActorActionRequest RequestReaction(global::ActionSystem.ActionConfigAsset action);
    }
}
