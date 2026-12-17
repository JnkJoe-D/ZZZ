using Game.Framework;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 业务层玩法时间管理器。
    /// 继承自 FrameworkTimeManager，装配玩法专属分块时钟（RoleClock, MonsterClock, EnvironmentClock），
    /// 提供纯粹的子弹时间与受击顿帧（Hit-Stop）时钟调度服务。
    /// </summary>
    public class TimeManager : FrameworkTimeManager
    {
        private static TimeManager _instance;
        public new static TimeManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new TimeManager();
                    FrameworkTimeManager.Instance = _instance;
                }
                return _instance;
            }
        }

        // ─── 玩法阵营分块时钟（挂载在 GameplayClock 下） ───
        public TimeClock RoleClock { get; private set; }
        public TimeClock MonsterClock { get; private set; }
        public TimeClock EnvironmentClock { get; private set; }

        public float MonsterTimeScale
        {
            get => MonsterClock != null ? MonsterClock.LocalScale : 1.0f;
            set { if (MonsterClock != null) MonsterClock.LocalScale = value; }
        }

        public float RoleTimeScale
        {
            get => RoleClock != null ? RoleClock.LocalScale : 1.0f;
            set { if (RoleClock != null) RoleClock.LocalScale = value; }
        }

        public TimeManager()
        {
            _instance = this;
            FrameworkTimeManager.Instance = this;

            RoleClock = new TimeClock("Role", GameplayClock);
            MonsterClock = new TimeClock("Monster", GameplayClock);
            EnvironmentClock = new TimeClock("Environment", GameplayClock);

            Initialize();
        }

        public void Initialize()
        {
            UnsubscribeEvents(); SubscribeEvents();
        }
        public void Shutdown()
        {
            UnsubscribeEvents(); ResetToNormal();
        }
        private void UnsubscribeEvents()
        {
            EventCenter.Unsubscribe<EntityHitInterruptedEvent>(OnEntityHitInterrupted);
            EventCenter.Unsubscribe<BuffAppliedEvent>(OnVisionApplied);
            EventCenter.Unsubscribe<BuffRemovedEvent>(OnVisionRemoved);
            EventCenter.Unsubscribe<HitStopRequestEvent>(OnHitStopRequested);
        }

        private void SubscribeEvents()
        {
            EventCenter.Subscribe<EntityHitInterruptedEvent>(OnEntityHitInterrupted);
            EventCenter.Subscribe<BuffAppliedEvent>(OnVisionApplied);
            EventCenter.Subscribe<BuffRemovedEvent>(OnVisionRemoved);
            EventCenter.Subscribe<HitStopRequestEvent>(OnHitStopRequested);
        }

        // ─── 管理器生命周期装配入口 (Assembler API) ───

        /// <summary>
        /// 供 TeamCharacterSpawner / TeamManager 在生成角色时装配时钟树
        /// </summary>
        public void RegisterRoleClock(TimeClock clock)
        {
            if (clock != null && RoleClock != null)
            {
                RoleClock.AddChild(clock);
            }
        }

        /// <summary>
        /// 供 MonsterManager 在怪物出池时装配时钟树
        /// </summary>
        public void RegisterMonsterClock(TimeClock clock)
        {
            if (clock != null && MonsterClock != null)
            {
                MonsterClock.AddChild(clock);
            }
        }

        // ─── 领域事件闭环响应（私有内聚裁决） ───

        private void OnEntityHitInterrupted(EntityHitInterruptedEvent evt)
        {
            if (_activeBulletTime == null || _activeBulletTime.RemainingDuration <= 0f) return;

            bool isTargetUnderBulletTime = (evt.Victim != null && evt.Victim.Clock != null && evt.Victim.Clock.Parent == MonsterClock)
                                           || evt.Victim is MonsterEntity;
            if (isTargetUnderBulletTime)
            {
                GLog.Info(LogTags.Combat, $"[TimeManager] 监听到怪物 {evt.Victim.name} 受击打断，自发触发打醒并解除子弹时间！");
                ClearBulletTime();
            }
        }

        private BuffInstance _vision;

        private void OnVisionApplied(BuffAppliedEvent evt)
        {
            var buff = evt.Buff;
            if (buff?.Config == null || !buff.Config.scaleMonsters || buff.RemainingTime <= 0f) return;
            TriggerBulletTime(buff.Config.monsterScale, buff.RemainingTime, evt.Target, buff.Config.smoothRecover);
            _vision = buff;
        }

        private void OnVisionRemoved(BuffRemovedEvent evt)
        {
            if (_vision != null && evt.Buff == _vision) ClearBulletTime();
        }

        private void OnHitStopRequested(HitStopRequestEvent evt)
        {
            RegisterHitStop(evt.AttackerClock, evt.VictimClock, evt.Duration, evt.Scale, evt.OnComplete);
        }

        // ─── 受击顿帧（Hit-Stop）调度 ───
        private class HitStopSession
        {
            public int SessionId;
            public float RemainingTime;
            public TimeClock AttackerClock;
            public TimeClock VictimClock;
            public Action OnComplete;
            public float Scale;
            public bool NetworkStep;
        }

        private readonly List<HitStopSession> _activeHitStops = new List<HitStopSession>();
        private int _hitStopSessionCounter = 0;
        private readonly Dictionary<TimeClock, float> _hitStopBaseScales = new Dictionary<TimeClock, float>();

        /// <summary>
        /// 全局注册实体时钟的受击顿帧（Hit-Stop）。
        /// 顿帧期间采用重叠会话中的最小倍率，全部结束后还原首次会话前的局部倍率。
        /// 在父节点处于子弹时间 (如 0.1x) 时，顿帧结束会自动链式恢复为 0.1x，零互斥状态覆盖。
        /// </summary>
        public int RegisterHitStop(TimeClock attackerClock, TimeClock victimClock, float duration, float scale = 0f, Action onComplete = null)
        {
            if (duration <= 0f)
            {
                onComplete?.Invoke();
                return -1;
            }

            _hitStopSessionCounter++;
            int sessionId = _hitStopSessionCounter;

            if (attackerClock != null && !_hitStopBaseScales.ContainsKey(attackerClock)) _hitStopBaseScales.Add(attackerClock, attackerClock.LocalScale);
            if (victimClock != null && !_hitStopBaseScales.ContainsKey(victimClock)) _hitStopBaseScales.Add(victimClock, victimClock.LocalScale);

            _activeHitStops.Add(new HitStopSession
            {
                SessionId = sessionId,
                RemainingTime = duration,
                AttackerClock = attackerClock,
                VictimClock = victimClock,
                OnComplete = onComplete,
                Scale = Mathf.Max(0f, scale)
            });
            ApplyHitStopScale(attackerClock); ApplyHitStopScale(victimClock);

            return sessionId;
        }

        /// <summary>
        /// 单时钟简易顿帧接口
        /// </summary>
        public int RegisterHitStop(TimeClock targetClock, float duration, float scale = 0f, Action onComplete = null)
        {
            return RegisterHitStop(targetClock, null, duration, scale, onComplete);
        }

        // 网络消息在本帧 Update 前抵达，不能先扣掉整个渲染帧，否则短顿帧可能一次都未参与动作更新。
        public void RegisterNetworkHitStop(TimeClock clock, float duration, float scale)
        {
            if (clock == null || duration <= 0f || scale >= 1f) return;
            RegisterHitStop(clock, duration, Mathf.Clamp01(scale));
            _activeHitStops[_activeHitStops.Count - 1].NetworkStep = true;
        }

        public void ClearNetworkHitStops(TimeClock clock)
        {
            if (clock == null) return;
            for (int i = _activeHitStops.Count - 1; i >= 0; i--)
                if (_activeHitStops[i].NetworkStep && _activeHitStops[i].AttackerClock == clock)
                    _activeHitStops.RemoveAt(i);
            ApplyHitStopScale(clock);
        }

        protected override void OnBeforeLogicStep(float logicDelta)
        {
            base.OnBeforeLogicStep(logicDelta);
            // 联机动作按固定步进，父时钟的连携慢放已在实体树上叠乘。
            for (int i = _activeHitStops.Count - 1; i >= 0; i--)
            {
                var session = _activeHitStops[i];
                if (!session.NetworkStep) continue;
                if (session.RemainingTime <= 0.0000001f)
                {
                    _activeHitStops.RemoveAt(i);
                    ApplyHitStopScale(session.AttackerClock);
                    continue;
                }
                // 末步只扣实际覆盖的部分，例如 25ms 定格在 60Hz 下覆盖一步半。
                if (session.RemainingTime < logicDelta)
                {
                    session.Scale = Mathf.Lerp(1f, session.Scale, session.RemainingTime / logicDelta);
                    ApplyHitStopScale(session.AttackerClock);
                }
                session.RemainingTime -= logicDelta;
            }
        }

        private void TickHitStops(float realDeltaTime)
        {
            for (int i = _activeHitStops.Count - 1; i >= 0; i--)
            {
                var session = _activeHitStops[i];
                if (session.NetworkStep) continue;
                session.RemainingTime -= realDeltaTime;

                if (session.RemainingTime <= 0f)
                {
                    _activeHitStops.RemoveAt(i);

                    var atk = session.AttackerClock;
                    var vic = session.VictimClock;

                    // 检查该时钟是否还有其他未完成的顿帧会话
                    ApplyHitStopScale(atk);
                    if (vic != atk) ApplyHitStopScale(vic);

                    // 顿帧结束，触发回调
                    session.OnComplete?.Invoke();
                }
            }
        }

        private void ApplyHitStopScale(TimeClock clock)
        {
            if (clock == null || !_hitStopBaseScales.TryGetValue(clock, out float original)) return;
            float scale = original; bool active = false;
            for (int j = 0; j < _activeHitStops.Count; j++)
            {
                var s = _activeHitStops[j];
                if (s.AttackerClock == clock || s.VictimClock == clock)
                {
                    active = true; scale = Mathf.Min(scale, s.Scale);
                }
            }
            if (!active) _hitStopBaseScales.Remove(clock);
            clock.LocalScale = scale;
        }

#if UNITY_EDITOR
        internal (int Count, float Remaining) GetHitStopTrace(TimeClock clock)
        {
            int count = 0;
            float remaining = 0;
            foreach (var session in _activeHitStops)
            {
                for (var affected = clock; affected != null; affected = affected.Parent)
                {
                    if (session.AttackerClock != affected && session.VictimClock != affected) continue;
                    count++;
                    remaining = Mathf.Max(remaining, session.RemainingTime);
                    break;
                }
            }
            return (count, remaining);
        }
#endif

        public void ClearAllHitStops()
        {
            _activeHitStops.Clear();
            foreach (var pair in _hitStopBaseScales) pair.Key.LocalScale = pair.Value;
            _hitStopBaseScales.Clear();
        }

        // ─── 子弹时间（Bullet Time）集中管理 ───
        private class BulletTimeSession
        {
            public CharacterEntity Instigator;
            public float TargetScale;
            public float RemainingDuration;
            public float TotalDuration;
            public bool SmoothRecover;
        }

        private BulletTimeSession _activeBulletTime;

        public bool IsBulletTimeActive => _activeBulletTime != null && _activeBulletTime.RemainingDuration > 0f;
        public float CurrentBulletTimeScale => MonsterClock != null ? MonsterClock.EffectiveScale : 1.0f;
        public CharacterEntity BulletTimeInstigator => _activeBulletTime?.Instigator;

        /// <summary>
        /// 触发定向怪物子弹时间（仅修改 MonsterClock，玩家角色 100% 保持全速）
        /// 全场所有挂载在 MonsterClock 下的怪物时钟瞬间自动级联减速，动态生成的新怪天然继承！
        /// </summary>
        public void TriggerBulletTime(float scale, float duration, CharacterEntity instigator = null, bool smoothRecover = true)
        {
            if (duration <= 0f) return;

            ClearBulletTime();
            float targetScale = Mathf.Clamp(scale, 0.001f, 1.0f);
            if (instigator && instigator.DataModule != null)
                instigator.DataModule.Get<EvadeRuntimeData>().IsInBulletTimeWindow = true;
            MonsterClock.LocalScale = targetScale; // 一行核心驱动全场怪物！

            _activeBulletTime = new BulletTimeSession
            {
                Instigator = instigator,
                TargetScale = targetScale,
                RemainingDuration = duration,
                TotalDuration = duration,
                SmoothRecover = smoothRecover
            };
        }

        public void ClearBulletTime()
        {
            if (_activeBulletTime != null)
            {
                var owner = _activeBulletTime.Instigator;
                if (owner && owner.DataModule?[typeof(EvadeRuntimeData)] is EvadeRuntimeData evade)
                    evade.IsInBulletTimeWindow = false;
                var vision = _vision;
                _vision = null;
                _activeBulletTime = null;
                if (MonsterClock != null) MonsterClock.LocalScale = 1.0f;
                // 怪物被打醒或会话被替换时，同时终止对应增益和视觉。
                if (vision != null && owner) owner.StatusModule?.Buffs?.RemoveBuff(vision);
            }
        }

        private void TickBulletTime(float unscaledDelta)
        {
            if (_activeBulletTime == null) return;

            _activeBulletTime.RemainingDuration -= unscaledDelta;
            if (_activeBulletTime.RemainingDuration <= 0f)
            {
                ClearBulletTime();
            }
            else if (_activeBulletTime.SmoothRecover)
            {
                // 后 35% 时间平滑缓出插值恢复至 1.0
                float recoverThreshold = _activeBulletTime.TotalDuration * 0.35f;
                if (_activeBulletTime.RemainingDuration < recoverThreshold && recoverThreshold > 0.001f)
                {
                    float t = 1.0f - (_activeBulletTime.RemainingDuration / recoverThreshold);
                    MonsterClock.LocalScale = Mathf.Lerp(_activeBulletTime.TargetScale, 1.0f, t);
                }
            }
        }

        protected override void OnBeforeUpdate(float unscaledDelta)
        {
            // 顿帧使用不受时间缩放影响的物理真实时间倒计时，确保视觉定格时长真实可靠
            TickHitStops(unscaledDelta);

            // 驱动全局怪物子弹时间倒计时与缓动恢复
            TickBulletTime(unscaledDelta);
        }

        /// <summary>
        /// 供单测或脱机模拟推进真实时间（驱动顿帧与子弹时间计时）
        /// </summary>
        public void ManualTick(float unscaledDelta)
        {
            OnBeforeUpdate(unscaledDelta);
        }

        public override void ResetToNormal()
        {
            ClearAllHitStops();
            ClearBulletTime();
            if (RoleClock != null) RoleClock.LocalScale = 1.0f;
            if (MonsterClock != null) MonsterClock.LocalScale = 1.0f;
            if (EnvironmentClock != null) EnvironmentClock.LocalScale = 1.0f;
            base.ResetToNormal();
        }
    }
}
