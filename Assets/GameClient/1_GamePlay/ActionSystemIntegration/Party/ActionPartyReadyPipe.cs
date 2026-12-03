namespace Game.GamePlay.ActionSystemIntegration.Party
{
    /// <summary>复用旧准入规则后、改变显隐／输入前核对新角色就绪。</summary>
    public sealed class ActionPartyReadyPipe : ISwitchPipe
    {
        public string PipeName => nameof(ActionPartyReadyPipe);
        public int Priority => 150;
        public void Process(SwitchPipelineContext context)
        {
            var access = context.Manager?.ActionAccess;
            if (access == null || !access.IsReady(context.OutgoingEntity) || !access.IsReady(context.IncomingEntity))
            {
                context.Abort("新动作队伍成员尚未就绪或已死亡。");
                return;
            }
            if (context.IsIncomingPendingSwitchOut && context.Type != SwitchType.ParryAid) return;
            // PlayingExit 切回先走原取消出口恢复根动作；Pending 切回保留当前动作。
            context.Manager.SwitchExecutor.TryCancelSwitchOut(context.IncomingMember);
            if (context.WarningMarker != null)
            {
                var state = context.IncomingEntity.DataModule.Get<ActionRuntimeData>();
                state.Set(nameof(state.MatchedWarningMarker), context.WarningMarker);
                var parry = context.IncomingEntity.DataModule.Get<ParryRuntimeData>();
                parry.Set(nameof(parry.LastParryWeight), context.WarningMarker.ParryWeight != 0
                    ? context.WarningMarker.ParryWeight : ATEditor.ParryWeight.Light);
            }
            if (!ActionIncomingTriggerPipe.TryGetEvent(context.Type, out var signal))
            { context.Abort("未登记此切入类型的动作事件。"); return; }
            if (!access.CanRequestEvent(context.IncomingEntity, signal, out string reason))
                context.Abort("切入动作尚不允许，未交接控制权：" + reason);
        }
    }
}
