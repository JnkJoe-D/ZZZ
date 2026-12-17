using System;
using System.Collections.Generic;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 属性集合容器。持有角色的所有运行时属性实例。
    /// 对外提供统一的查询/修改接口，内部处理 Max 属性联动和自然回复。
    /// </summary>
    public class AttributeSet
    {
        private readonly Dictionary<AttributeId, AttributeInstance> _attributes = new(16);
        private CharacterEntity _owner;
        private Dictionary<AttributeId, long> _lastActionReward;
        private long _strikePlayback;
        private HashSet<(AttributeId Attribute, string Clip, int Round, int Hit)> _strikeRewards;

        // Max → Current 的映射表（如 MaxHp → HP），用于联动 Clamp
        private static readonly Dictionary<AttributeId, AttributeId> MaxToCurrentMap = new()
        {
            { AttributeId.MaxHp, AttributeId.HP },
            { AttributeId.MaxEnergy, AttributeId.Energy },
        };

        public event Action<AttributeId, float, float> OnAttributeChanged;

        public void Init(CharacterEntity owner)
        {
            _owner = owner;
        }

        /// <summary>注册一个属性实例。</summary>
        public void Register(AttributeInstance instance)
        {
            if (instance == null) return;
            _attributes[instance.Id] = instance;
        }

        /// <summary>是否拥有指定属性。</summary>
        public bool Has(AttributeId id) => _attributes.ContainsKey(id);

        /// <summary>获取属性实例。不存在时返回 null。</summary>
        public AttributeInstance Get(AttributeId id)
        {
            _attributes.TryGetValue(id, out var instance);
            return instance;
        }

        /// <summary>获取当前值。属性不存在返回 0。</summary>
        public float GetCurrent(AttributeId id)
        {
            return _attributes.TryGetValue(id, out var inst) ? inst.CurrentValue : 0f;
        }

        /// <summary>获取最终值（应用修改器后）。属性不存在返回 0。</summary>
        public float GetFinal(AttributeId id)
        {
            return _attributes.TryGetValue(id, out var inst) ? inst.FinalValue : 0f;
        }

        /// <summary>
        /// 获取当前值占最大值的百分比 (0~1)。
        /// 需要同时存在对应的 Max 属性，否则返回 1。
        /// </summary>
        public float GetPercent(AttributeId id)
        {
            if (!_attributes.TryGetValue(id, out var inst)) return 1f;

            // 查找对应的 Max 属性
            AttributeId maxId = GetMaxIdFor(id);
            if (maxId != AttributeId.None && _attributes.TryGetValue(maxId, out var maxInst))
            {
                float max = maxInst.FinalValue;
                return max > 0f ? inst.CurrentValue / max : 0f;
            }

            return 1f;
        }

        // PlaybackId 由播放端单调分配。同一次施放跨片段和目标共享一次收益。
        internal void GrantOncePerAction(AttributeId id, float value, long playbackId)
        {
            if (playbackId <= 0 || !Has(id)) return;
            _lastActionReward ??= new Dictionary<AttributeId, long>();
            if (_lastActionReward.TryGetValue(id, out var last) && last >= playbackId) return;
            _lastActionReward[id] = playbackId;
            Modify(id, value);
        }

        // 一个攻击者只保留当前播放的记录。目标不参与键，避免一次挥击扫中多个敌人重复获益。
        internal void GrantOncePerStrike(AttributeId id, float value, long playbackId, string clip, int round, int hit)
        {
            if (playbackId <= 0 || playbackId < _strikePlayback || string.IsNullOrEmpty(clip) || !Has(id)) return;
            _strikeRewards ??= new HashSet<(AttributeId, string, int, int)>();
            if (_strikePlayback != playbackId)
            {
                _strikePlayback = playbackId;
                _strikeRewards.Clear();
            }
            if (!_strikeRewards.Add((id, clip, round, hit))) return;

            // 电压的最小配置单位为 0.001，避免逐击累加误差使恰好 75 点时无法强化。
            if (id == AttributeId.QingYi_Voltage)
                SetValue(id, (float)Math.Round((double)GetCurrent(id) + value, 3));
            else
                Modify(id, value);
        }

        /// <summary>修改当前值（增量），并发布事件。</summary>
        public void Modify(AttributeId id, float delta) => Modify(id, delta, false);

        internal void Modify(AttributeId id, float delta, bool isCorrection)
        {
            if (!_attributes.TryGetValue(id, out var inst)) return;

            float old = inst.CurrentValue;
            inst.ModifyCurrent(delta);

            // 如果有对应的 Max 属性，Clamp 到 Max
            ClampToMax(id);

            PublishChange(id, old, inst.CurrentValue, isCorrection);
        }

        /// <summary>设置当前值（绝对值），并发布事件。</summary>
        public void SetValue(AttributeId id, float value)
        {
            if (!_attributes.TryGetValue(id, out var inst)) return;

            float old = inst.CurrentValue;
            inst.SetCurrent(value);
            ClampToMax(id);
            PublishChange(id, old, inst.CurrentValue);
        }

        /// <summary>每帧驱动：自然回复。</summary>
        public void Tick(float deltaTime)
        {
            foreach (var pair in _attributes)
            {
                AttributeInstance inst = pair.Value;
                if (pair.Key == AttributeId.Energy && _attributes.TryGetValue(AttributeId.HP, out var hp) &&
                    hp.CurrentValue <= 0f) continue;
                float regen = inst.RegenPerSecond;
                if (Mathf.Approximately(regen, 0f)) continue;

                float old = inst.CurrentValue;
                inst.ModifyCurrent(regen * deltaTime);
                ClampToMax(pair.Key);

                if (!Mathf.Approximately(old, inst.CurrentValue))
                {
                    PublishChange(pair.Key, old, inst.CurrentValue);
                }
            }
        }

        /// <summary>清空所有属性。</summary>
        public void Clear()
        {
            _attributes.Clear();
            _lastActionReward?.Clear();
            _strikePlayback = 0;
            _strikeRewards?.Clear();
        }

        /// <summary>
        /// 当 Max 属性的修改器变化后，需要重新 Clamp 对应的 Current 属性。
        /// 由外部（如 BuffEffect 修改 MaxHp 后）主动调用。
        /// </summary>
        public void OnMaxAttributeChanged(AttributeId maxId)
        {
            if (MaxToCurrentMap.TryGetValue(maxId, out AttributeId currentId))
            {
                ClampToMax(currentId);
            }
        }

        // ────────────────── 内部 ──────────────────

        private void ClampToMax(AttributeId id)
        {
            AttributeId maxId = GetMaxIdFor(id);
            if (maxId == AttributeId.None) return;
            if (!_attributes.TryGetValue(maxId, out var maxInst)) return;
            if (!_attributes.TryGetValue(id, out var inst)) return;

            inst.ClampCurrentToMax(maxInst.FinalValue);
        }

        private static AttributeId GetMaxIdFor(AttributeId id)
        {
            return id switch
            {
                AttributeId.HP => AttributeId.MaxHp,
                AttributeId.Energy => AttributeId.MaxEnergy,
                AttributeId.Daze => AttributeId.MaxDaze,
                _ => AttributeId.None
            };
        }

        private void PublishChange(AttributeId id, float oldValue, float newValue, bool isCorrection = false)
        {
            if (Mathf.Approximately(oldValue, newValue)) return;
            if (_owner == null) return;

            // 查找 Max 用于事件
            AttributeId maxId = GetMaxIdFor(id);
            float maxValue = maxId != AttributeId.None && _attributes.TryGetValue(maxId, out var maxInst)
                ? maxInst.FinalValue
                : 0f;

            if (MapToStatType(id) is StatType stat)
            {
                EventCenter.Publish(new PlayerStatChangedEvent
                {
                    PlayerId = _owner.GetInstanceID(),
                    StatType = stat,
                    IsCorrection = isCorrection,
                    OldValue = oldValue,
                    NewValue = newValue,
                    MaxValue = maxValue
                });
            }
            else if (TryGetMechanic(id, out var data))
            {
                data.IsCorrection = isCorrection;
                EventCenter.Publish(new MechanicStatChangedEvent(_owner.GetInstanceID(), data));
            }

            OnAttributeChanged?.Invoke(id, oldValue, newValue);
        }

        public bool TryGetMechanic(out MechanicData data) =>
            TryGetMechanic(AttributeId.Ellen_FlashFreeze, out data) ||
            TryGetMechanic(AttributeId.Anbi_Voltage, out data) ||
            TryGetMechanic(AttributeId.QingYi_Voltage, out data);

        private bool TryGetMechanic(AttributeId id, out MechanicData data)
        {
            data = default;
            if (id != AttributeId.Ellen_FlashFreeze && id != AttributeId.Anbi_Voltage &&
                id != AttributeId.QingYi_Voltage) return false;
            if (!_attributes.TryGetValue(id, out var attr)) return false;
            data.Attribute = id;
            data.StackCount = Mathf.FloorToInt(attr.CurrentValue);
            data.Progress = Mathf.InverseLerp(attr.MinValue, attr.MaxValue, attr.CurrentValue);
            data.MaxProgress = attr.MaxValue;
            return true;
        }

        private static StatType? MapToStatType(AttributeId id)
        {
            return id switch
            {
                AttributeId.HP => StatType.HP,
                AttributeId.Energy => StatType.MP,
                AttributeId.Decibel => StatType.Stamina,
                _ => null
            };
        }
    }
}
