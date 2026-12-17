using Game.Framework;
using System.Collections.Generic;
using UnityEngine;
using cfg.ZZZ;

namespace Game.GamePlay
{
    /// <summary>Buff 移除原因。</summary>
    public enum BuffRemoveReason
    {
        Expired,    // 到期
        Dispelled,  // 驱散
        Replaced,   // 替换
        Manual,     // 手动移除
    }

    /// <summary>
    /// Buff 容器。管理一个 Entity 上所有活跃 Buff 的生命周期。
    /// 同一完整配置、同一生命周期管理方式共享叠层与持续时间。
    /// 完整配置关联底层 Luban 逻辑定义与实例视觉，施加上下文决定生命周期。
    /// </summary>
    public class BuffContainer
    {
        private readonly List<BuffInstance> _activeBuffs = new(8);
        private readonly List<BuffInstance> _pendingRemove = new(4);
        private CharacterEntity _owner;

        public IReadOnlyList<BuffInstance> ActiveBuffs => _activeBuffs;

        public void Init(CharacterEntity owner)
        {
            _owner = owner;
        }

        /// <summary>外部使用完整配置 ID，Luban 定义仅用于创建逻辑效果。</summary>
        public BuffInstance AddBuff(int buffId, BuffApplyContext context = null)
        {
            var config = BuffConfigAsset.Find(buffId);
            if (config) return AddBuff(config, context);
            GLog.Warning(LogTags.Buff, $"未找到完整 Buff 配置 {buffId}，请检查 Resources/CombatBuffs。");
            return null;
        }

        public BuffInstance AddBuff(BuffConfigAsset config, BuffApplyContext context = null)
        {
            if (!config || config.configId <= 0) return null;
            var def = ConfigManager.Instance?.Tables?.TbBuff?.GetOrDefault(config.logicBuffId);
            if (def == null)
            {
                GLog.Warning(LogTags.Buff, $"Buff {config.configId} 引用的逻辑 {config.logicBuffId} 不存在。");
                return null;
            }
            return Apply(def, context, config);
        }

        internal BuffInstance AddBuff(cfg.ZZZ.Buff definition, BuffApplyContext context = null)
            => Apply(definition, context, null);

        private BuffInstance Apply(cfg.ZZZ.Buff definition, BuffApplyContext context, BuffConfigAsset config)
        {
            if (definition == null) return null;
            context ??= BuffApplyContext.Default;
            int id = config ? config.configId : definition.Id;
            if (config && config.exclusiveGroup > 0)
                for (int i = _activeBuffs.Count - 1; i >= 0; i--)
                    if (_activeBuffs[i].ConfigId != id && _activeBuffs[i].Config?.exclusiveGroup == config.exclusiveGroup)
                        RemoveAtIndex(i, BuffRemoveReason.Replaced);

            // 独立计时和片段托管分别持有实例，退出动作不得删除外部增益。
            foreach (var existing in _activeBuffs)
                if (existing.ConfigId == id && existing.ClipManaged == context.ManagedByClip &&
                    (!context.ManagedByClip || existing.Context.SourceClipId == context.SourceClipId))
                    return HandleExistingBuff(existing, definition, context);
            return ApplyNewBuff(definition, context, config);
        }

        public bool RemoveBuff(BuffInstance instance, BuffRemoveReason reason = BuffRemoveReason.Manual)
        {
            int index = _activeBuffs.IndexOf(instance);
            if (index < 0) return false;
            RemoveAtIndex(index, reason);
            return true;
        }

        /// <summary>按完整配置 ID 移除该配置的全部实例。释放单一来源请传实例。</summary>
        public bool RemoveBuff(int buffId, BuffRemoveReason reason = BuffRemoveReason.Manual)
        {
            bool removed = false;
            for (int i = _activeBuffs.Count - 1; i >= 0; i--)
            {
                if (_activeBuffs[i].ConfigId != buffId) continue;
                RemoveAtIndex(i, reason);
                removed = true;
            }
            return removed;
        }

        /// <summary>移除所有包含指定 Tag 的 Buff。</summary>
        public int RemoveByTag(string tag, BuffRemoveReason reason = BuffRemoveReason.Dispelled)
        {
            if (string.IsNullOrEmpty(tag)) return 0;
            int removed = 0;
            for (int i = _activeBuffs.Count - 1; i >= 0; i--)
            {
                if (_activeBuffs[i].Definition.Tags != null && _activeBuffs[i].Definition.Tags.Contains(tag))
                {
                    RemoveAtIndex(i, reason);
                    removed++;
                }
            }
            return removed;
        }

        /// <summary>是否拥有指定 BuffId 的 Buff。</summary>
        public bool HasBuff(int buffId)
        {
            return FindBuff(buffId) != null;
        }

        /// <summary>获取指定 Buff 的当前叠加层数。不存在返回 0。</summary>
        public int GetStack(int buffId)
        {
            BuffInstance inst = FindBuff(buffId);
            return inst?.CurrentStack ?? 0;
        }

        /// <summary>是否拥有包含指定 Tag 的任意 Buff。</summary>
        public bool HasTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            for (int i = 0; i < _activeBuffs.Count; i++)
            {
                if (_activeBuffs[i].Definition.Tags != null && _activeBuffs[i].Definition.Tags.Contains(tag))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>每帧驱动：更新持续时间，到期移除，驱动效果 Tick。</summary>
        public void Tick(float deltaTime)
        {
            _pendingRemove.Clear();

            for (int i = 0; i < _activeBuffs.Count; i++)
            {
                BuffInstance buff = _activeBuffs[i];

                buff.Tick(deltaTime, _owner);

                if (buff.IsExpired)
                {
                    _pendingRemove.Add(buff);
                }
            }

            // 统一移除到期 Buff（避免迭代中修改列表）
            for (int i = 0; i < _pendingRemove.Count; i++)
            {
                int index = _activeBuffs.IndexOf(_pendingRemove[i]);
                if (index >= 0)
                {
                    RemoveAtIndex(index, BuffRemoveReason.Expired);
                }
            }

            _pendingRemove.Clear();
        }

        /// <summary>移除所有 Buff。</summary>
        public void Clear()
        {
            for (int i = _activeBuffs.Count - 1; i >= 0; i--)
            {
                RemoveAtIndex(i, BuffRemoveReason.Manual);
            }
        }

        // ────────────────── 内部实现 ──────────────────

        private BuffInstance FindBuff(int buffId)
        {
            for (int i = 0; i < _activeBuffs.Count; i++)
            {
                if (_activeBuffs[i].ConfigId == buffId)
                {
                    return _activeBuffs[i];
                }
            }
            return null;
        }

        private BuffInstance HandleExistingBuff(BuffInstance existing, cfg.ZZZ.Buff definition, BuffApplyContext context)
        {
            switch (definition.StackBehavior)
            {
                case BuffStackBehavior.RefreshDuration:
                    if (existing.TryStack())
                    {
                        existing.RefreshDuration();
                        NotifyStack(existing);
                    }
                    else
                    {
                        // 已满层，仅刷新时间
                        existing.RefreshDuration();
                    }
                    return existing;

                case BuffStackBehavior.NoRefresh:
                    if (existing.TryStack())
                    {
                        NotifyStack(existing);
                    }
                    return existing;

                case BuffStackBehavior.Reject:
                    // 已存在则拒绝
                    return existing;

                case BuffStackBehavior.Replace:
                    RemoveBuff(existing, BuffRemoveReason.Replaced);
                    return ApplyNewBuff(definition, context, existing.Config);

                default:
                    return existing;
            }
        }

        private BuffInstance ApplyNewBuff(cfg.ZZZ.Buff definition, BuffApplyContext context, BuffConfigAsset config)
        {
            BuffInstance buff = new BuffInstance(definition, context, config);
            // 同一底层属性逻辑只保留一份修改器。不同配置的独立表现仍各自持有。
            buff.OwnsAttributeModifiers = !_activeBuffs.Exists(other => other.LogicBuffId == buff.LogicBuffId);
            _activeBuffs.Add(buff);
            if (_owner && config) buff.Visuals = config.PlayVisuals(_owner.gameObject);

            // 执行 OnApply
            for (int i = 0; i < buff.ActiveEffects.Count; i++)
            {
                if (!buff.OwnsAttributeModifiers && buff.ActiveEffects[i] is ModifyAttributeEffect) continue;
                buff.ActiveEffects[i]?.OnApply(buff, _owner);
            }

            // 发布事件
            Game.Framework.EventCenter.Publish(new BuffAppliedEvent
            {
                Target = _owner,
                Buff = buff
            });

            return buff;
        }

        private void RemoveAtIndex(int index, BuffRemoveReason reason)
        {
            BuffInstance buff = _activeBuffs[index];
            _activeBuffs.RemoveAt(index);
            buff.Visuals?.Dispose();
            buff.Visuals = null;

            // 执行 OnRemove
            for (int i = 0; i < buff.ActiveEffects.Count; i++)
            {
                if (!buff.OwnsAttributeModifiers && buff.ActiveEffects[i] is ModifyAttributeEffect) continue;
                buff.ActiveEffects[i]?.OnRemove(buff, _owner);
            }

            if (buff.OwnsAttributeModifiers)
            {
                var next = _activeBuffs.Find(other => other.LogicBuffId == buff.LogicBuffId);
                if (next != null)
                {
                    next.OwnsAttributeModifiers = true;
                    foreach (var effect in next.ActiveEffects)
                        if (effect is ModifyAttributeEffect attribute) attribute.OnApply(next, _owner);
                }
            }

            // 发布事件
            Game.Framework.EventCenter.Publish(new BuffRemovedEvent
            {
                Target = _owner,
                Buff = buff,
                Definition = buff.Definition,
                Reason = reason
            });
        }

        private void NotifyStack(BuffInstance buff)
        {
            for (int i = 0; i < buff.ActiveEffects.Count; i++)
            {
                if (!buff.OwnsAttributeModifiers && buff.ActiveEffects[i] is ModifyAttributeEffect) continue;
                buff.ActiveEffects[i]?.OnStack(buff, _owner, buff.CurrentStack);
            }
        }

        /// <summary>
        /// 收集当前实体身上所有生效的防御拦截器（零 GC 填充进传入的 buffer 列表中，并按优先级降序排列）。
        /// </summary>
        public void GetActiveDefenseModifiers(List<(IHitDefenseModifier Modifier, BuffInstance Buff)> buffer)
        {
            if (buffer == null) return;
            buffer.Clear();

            for (int i = 0; i < _activeBuffs.Count; i++)
            {
                var buff = _activeBuffs[i];
                var effects = buff.ActiveEffects;
                if (effects == null) continue;

                for (int j = 0; j < effects.Count; j++)
                {
                    if (effects[j] is IHitDefenseModifier modifier)
                    {
                        buffer.Add((modifier, buff));
                    }
                }
            }

            if (buffer.Count > 1)
            {
                buffer.Sort((a, b) => b.Modifier.DefensePriority.CompareTo(a.Modifier.DefensePriority));
            }
        }
    }
}
