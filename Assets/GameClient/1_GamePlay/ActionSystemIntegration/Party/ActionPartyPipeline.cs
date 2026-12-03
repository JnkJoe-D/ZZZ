namespace Game.GamePlay.ActionSystemIntegration.Party
{
    /// <summary>只替换依赖旧播放器的 Pipe，原准入、空间及相机规则复用。</summary>
    public static class ActionPartyPipeline
    {
        public static SwitchPipeline Create() => new SwitchPipeline()
            .RegisterPipe(new SwitchValidationPipe())
            .RegisterPipe(new ActionPartyReadyPipe())
            .RegisterPipe(new TimeAndCameraPresentationPipe())
            .RegisterPipe(new ActionOutgoingHandlingPipe())
            .RegisterPipe(new IncomingPlacementPipe())
            .RegisterPipe(new ActionAuthorityHandoffPipe())
            .RegisterPipe(new ActionIncomingTriggerPipe());
    }
}
