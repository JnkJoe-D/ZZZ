// 复制来源：ATAdapters/Service/ATBuffHandler.cs；仅在本副本补齐生命周期接点。
using System;
using System.Collections.Generic;
using ATEditor;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// ATEditor Buff 时间轴驱动适配器。
    /// 桥接 ATEditor 的 IBuffHandler 接口与具体的 CharacterEntity.StatusModule.Buffs 系统。
    /// 时间轴仅传递完整配置 ID，逻辑与视觉由实例共同管理。
    /// </summary>
    public sealed class TimelineBuffHandler : IBuffHandler, IBuffVisualSampler, IDisposable
    {
        private readonly CharacterEntity _entity;
        // 记录由时间轴片段生命周期管理的生效 Buff 实例映射 (clipId -> BuffInstance)
        private readonly Dictionary<string, BuffInstance> _activeClipBuffs = new(4);
        private bool _disposed;

        public TimelineBuffHandler(CharacterEntity entity)
        {
            _entity = entity;
        }

        public void OnBuffEnter(int buffId, string clipId, BuffClipLifetimeMode mode)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TimelineBuffHandler));
            if (_entity?.StatusModule?.Buffs == null) return;
            if (buffId <= 0) return;
            if (mode == BuffClipLifetimeMode.ManageByClip && string.IsNullOrEmpty(clipId))
                throw new ArgumentException("片段管理的 Buff 必须提供片段 ID。", nameof(clipId));
            if (!string.IsNullOrEmpty(clipId) && _activeClipBuffs.ContainsKey(clipId))
                OnBuffExit(buffId, clipId);

            var ctx = new BuffApplyContext
            {
                Instigator = _entity,
                SourceClipId = clipId,
                ManagedByClip = mode == BuffClipLifetimeMode.ManageByClip,
                OverrideDuration = (mode == BuffClipLifetimeMode.ManageByClip) ? -1f : null
            };

            var instance = _entity.StatusModule.Buffs.AddBuff(buffId, ctx);
            if (instance != null && mode == BuffClipLifetimeMode.ManageByClip && !string.IsNullOrEmpty(clipId))
            {
                _activeClipBuffs[clipId] = instance;
            }
        }

        public void OnBuffExit(int buffId, string clipId)
        {
            if (string.IsNullOrEmpty(clipId) || !_activeClipBuffs.TryGetValue(clipId, out var instance)) return;
            _activeClipBuffs.Remove(clipId);
            RemoveIfCurrent(instance);
        }

        private void RemoveIfCurrent(BuffInstance instance)
        {
            var buffs = _entity?.StatusModule?.Buffs;
            if (buffs == null || instance?.Definition == null) return;
            buffs.RemoveBuff(instance);
        }

        public void Sample(string clipId, float age, float duration)
        {
            if (_activeClipBuffs.TryGetValue(clipId, out var buff)) buff.Visuals?.Sample(age, duration);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var instances = new List<BuffInstance>(_activeClipBuffs.Values);
            _activeClipBuffs.Clear();
            foreach (var instance in instances) RemoveIfCurrent(instance);
        }
    }
}
