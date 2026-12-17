using Game.Framework;
using cfg.ZZZ;

namespace Game.GamePlay
{
    /// <summary>仅在判定片段与无敌片段重叠时升级为极限闪避。每个判定实例只通知一次。</summary>
    [BuffEffectBinding(BuffEffectType.PerfectEvade)]
    public sealed class PerfectEvadeBuffEffect : IBuffEffect, IHitDefenseModifier
    {
        public int DefensePriority { get; }
        private bool _confirmed;

        public PerfectEvadeBuffEffect(BuffEffectData cfg)
        {
            DefensePriority = cfg != null && cfg.ParamInt1 > 0 ? cfg.ParamInt1 : 300;
        }

        public bool TryInterceptHit(HitPipelineContext ctx, BuffInstance ownerBuff)
        {
            if (ctx?.Victim == null || ctx.Attacker == null || ctx.Victim == ctx.Attacker) return false;
            var buffs = ctx.Victim.StatusModule?.Buffs?.ActiveBuffs;
            if (buffs == null) return false;
            for (int i = 0; i < buffs.Count; i++)
            {
                if (!buffs[i].ActiveEffects.Exists(effect => effect is InvincibleBuffEffect)) continue;
                ctx.ThreatSession?.MarkResolved(ctx.Victim);
                ctx.ResultFlags |= HitResultFlags.Evaded;
                ctx.Abort("Perfect Evaded by Target", HitResultFlags.Evaded);
                if (!_confirmed)
                {
                    _confirmed = true;
                    ctx.Victim.DataModule?.Get<EvadeRuntimeData>().ConfirmPerfectEvade();
                    ctx.Victim.TargetFinder?.SetCombatContextTarget(ctx.Attacker);
                    EventCenter.Publish(new PerfectEvadeTriggeredEvent(ctx.Victim, ctx.Attacker));
                }
                return true;
            }
            return false;
        }

        public void OnApply(BuffInstance buff, CharacterEntity target) { }
        public void OnTick(BuffInstance buff, CharacterEntity target, float deltaTime) { }
        public void OnStack(BuffInstance buff, CharacterEntity target, int newStack) { }
        public void OnRemove(BuffInstance buff, CharacterEntity target) { }
    }
}
