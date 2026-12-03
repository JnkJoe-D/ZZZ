// 复制来源：ATAdapters/Service/ATBuffHandler.cs；仅在本副本补齐生命周期接点。
using System;
using System.Collections.Generic;
using ATEditor;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// ATEditor Buff 时间轴驱动适配器。
    /// 桥接 ATEditor 的 IBuffHandler 接口与具体的 CharacterEntity.StatusModule.Buffs 系统。
    /// 纯粹通过 Luban 配表 ID (buffId) 与动态上下文驱动，彻底解耦 ScriptableObject 资产。
    /// </summary>
    public sealed class TimelineBuffHandler : IBuffHandler, IDisposable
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
            // 同一播放中多个片段可能取得容器合并后的同一实例；等最后一个登记退出。
            if (!_activeClipBuffs.ContainsValue(instance)) RemoveIfCurrent(instance);
        }

        private void RemoveIfCurrent(BuffInstance instance)
        {
            var buffs = _entity?.StatusModule?.Buffs;
            if (buffs == null || instance?.Definition == null) return;
            foreach (var active in buffs.ActiveBuffs)
            {
                if (!ReferenceEquals(active, instance)) continue;
                // 只移除仍存活的原实例，不按旧 ID 删除已经被替换的新 Buff。
                buffs.RemoveBuff(instance.Definition.Id);
                return;
            }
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
