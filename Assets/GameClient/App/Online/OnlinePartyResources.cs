using System;
using System.Collections.Generic;
using ActionSystem;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.Online.Protocol;

namespace Game.App
{
    /// <summary>按属性和归属记录预测扣费。确认包是全量资源快照，同序号也可能有后续命中。</summary>
    internal sealed class OnlinePartyResources
    {
        private readonly Dictionary<(int, AttributeId), uint> _pending = new();
        private readonly Dictionary<(int, AttributeId), uint> _confirmed = new();
        private readonly HashSet<(int, AttributeId)> _queued = new();

        private static (int, AttributeId) Key(int role, AttributeId id) =>
            (AttributeScopeRegistry.GetScope(id) == AttributeScope.Team ? 0 : role, id);

        internal static cfg.ZZZ.Skill CostOf(RouteCandidate candidate)
        {
            if (candidate.TargetAction == null) return null;
            for (int i = 0; i < candidate.CommitOperations.Count; ++i)
            {
                if (!(candidate.CommitOperations[i] is SkillCostOperation)) continue;
                return ConfigManager.Instance.Tables.TbSkill.GetOrDefault(candidate.TargetAction.ID);
            }
            return null;
        }

        internal void Sent(int role, cfg.ZZZ.Skill skill, uint sequence)
        {
            if (skill?.Cost == null) return;
            foreach (var cost in skill.Cost)
                if (Math.Abs(cost.Amount) > 0.0001f)
                    _pending[Key(role, (AttributeId)cost.AttrId)] = sequence;
        }

        internal void Apply(int role, IAttributeResolver attributes, WorldPartyActionState state,
            List<OnlinePartyMemberLink.Transition> ordered, bool joining = false)
        {
            // 预警只描述当前动作，序号 0 不能确认已发出的扣费。
            if (state.Sequence == 0 && state.Threat != null) return;
            _queued.Clear();
            foreach (var edge in ordered)
            {
                if (!edge.Committed || edge.CostSkill?.Cost == null) continue;
                foreach (var cost in edge.CostSkill.Cost)
                    if (Math.Abs(cost.Amount) > 0.0001f)
                        _queued.Add(Key(edge.Member.Definition, (AttributeId)cost.AttrId));
            }

            foreach (var pair in state.Resources)
            {
                var id = (AttributeId)pair.Key;
                var key = Key(role, id);
                if (_confirmed.TryGetValue(key, out var last) && state.Sequence < last) continue;
                if (_pending.TryGetValue(key, out var costSequence))
                {
                    if (state.Sequence < costSequence) continue;
                    _pending.Remove(key);
                }
                _confirmed[key] = state.Sequence;
                if (_queued.Contains(key)) continue;
                if (!attributes.HasAttribute(id))
                    throw new InvalidOperationException($"联机角色 {role} 缺少权威属性 {id}。");
                float delta = (float)pair.Value - attributes.GetAttribute(id);
                if (delta == 0f) continue;
                // 入场回填和拒绝后的返还仍需通知面板，但不属于命中获取。
                if ((joining || state.Rejected) && attributes is RoleAttributeResolver resolver)
                    resolver.ApplyCorrection(id, delta);
                else
                    attributes.ModifyAttribute(id, delta);
            }
        }

        internal void Clear()
        {
            _pending.Clear();
            _confirmed.Clear();
            _queued.Clear();
        }
    }
}
