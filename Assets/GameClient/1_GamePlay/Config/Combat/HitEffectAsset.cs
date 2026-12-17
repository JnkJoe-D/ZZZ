using System;
using System.Collections.Generic;
using cfg.ZZZ;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>一组命中效果的制作资产；ID保持与时间轴和招架配置的引用一致。</summary>
    public sealed class HitEffectAsset : ScriptableObject
    {
        [SerializeField] private int _id;
        [SerializeField] private string _displayName;
        [SerializeField] private string _workspaceId;
        [SerializeField, TextArea] private string _description;
        [SerializeField] private List<HitEffectEntry> _effects = new();
        public int Id => _id;
        public string Name => _displayName;
        public string WorkspaceId => _workspaceId;
        public string Desc => _description;
        public IReadOnlyList<HitEffectEntry> Effects => _effects;
    }

    /// <summary>顺序执行的效果项；按类型显示对应参数，保留现有结算语义。</summary>
    [Serializable]
    public sealed class HitEffectEntry
    {
        public HitEffectType EffectType = HitEffectType.Damage;
        public EffectTarget EffectTarget = EffectTarget.Victim;
        public EffectTriggerPolicy TriggerPolicy = EffectTriggerPolicy.EveryHit;

        [ShowIf(nameof(EffectType), HitEffectType.ModifyAttribute)]
        public AttributeId AttrId;

        [ShowIf(nameof(EffectType), HitEffectType.Damage, HitEffectType.ModifyAttribute)]
        public float Value = 1f;

        [ShowIf(nameof(EffectType), HitEffectType.Damage)]
        public ElementType DamageElement;
        [ShowIf(nameof(EffectType), HitEffectType.Damage)]
        public bool CanCrit;
        [ShowIf(nameof(EffectType), HitEffectType.Damage), Min(-1f)]
        public float DamageBonus;
        [ShowIf(nameof(EffectType), HitEffectType.Damage), Min(0f)]
        public float AnomalyBuildup;

        [ShowIf(nameof(EffectType), HitEffectType.ApplyBuff)]
        public int BuffId;
        [Range(0f, 1f)] public float Chance = 1f;
        public HitReactionType HitReaction;
        [Min(0)] public int InterruptLevel;
    }
}
