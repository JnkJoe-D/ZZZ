using System;
using System.Collections.Generic;
using ATEditor;
using Game.GamePlay;
using Game.Online.Protocol;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.App
{
    /// <summary>把服务端的预警生命周期交还给单机队伍的危险感知和切入管线。</summary>
    internal sealed class OnlinePartyThreats : IDisposable
    {
        internal const int StepUs = Game.Online.Motion.WorldActionMotor.StepUs;
        internal const int RenderDelayUs = 2 * StepUs;
        internal sealed class Observation
        {
            public readonly WorldPartyThreatKey Key;
            public readonly AttackWarningMarker Marker;
            public readonly ulong PressTick;

            public Observation(WorldPartyThreatKey key, AttackWarningMarker marker, ulong pressTick)
            {
                Key = key;
                Marker = marker;
                PressTick = pressTick;
            }
        }
        private sealed class Source
        {
            public OnlineThreatSource Entity;
            public AttackWarningMarker Marker;
            public ulong Instance;
            public string Clip;
            public long ExpiresUs;

        }

        private readonly Dictionary<long, Source> _sources = new();
        private readonly Func<long, GameObject> _findEnemy;

        public OnlinePartyThreats(Func<long, GameObject> findEnemy) => _findEnemy = findEnemy;

        public void Apply(WorldPartyThreat update, long worldUs)
        {
            _sources.TryGetValue(update.SourceEntityId, out var source);
            if (update.Closed)
            {
                if (source != null && update.SourceInstance == source.Instance && update.ClipId == source.Clip)
                    Close(source);
                return;
            }
            if (source != null && source.Instance > update.SourceInstance) return;
            if (source != null && source.Instance == update.SourceInstance && source.Clip == update.ClipId)
            {
                // 同一预警只校正时刻，不重发闪光、音效或注册第二份契约。
                long expires = (long)update.ExpiresTick * StepUs;
                if (source.Marker == null || expires <= source.ExpiresUs) return;
                source.ExpiresUs = expires;
                source.Marker.ExpectedHitTime = Time.time + Mathf.Max(0f,
                    ((long)update.ImpactTick * StepUs - worldUs + RenderDelayUs) / 1000000f);
                source.Marker.Duration = source.Marker.ExpectedHitTime - source.Marker.StartTime;
                return;
            }
            if (source == null)
            {
                // CharacterEntity 会添加 AnimComponent，需避免给同一个模型再绑定动画图。
                var proxy = new GameObject("World attack origin " + update.SourceEntityId);
                source = new Source { Entity = proxy.AddComponent<OnlineThreatSource>() };
                _sources.Add(update.SourceEntityId, source);
            }
            Close(source);
            source.Instance = update.SourceInstance;
            source.Clip = update.ClipId;
            source.ExpiresUs = (long)update.ExpiresTick * StepUs;
            if (worldUs - RenderDelayUs >= source.ExpiresUs) return;
            source.Entity.gameObject.SetActive(true);
            if (FollowOrigin(update.SourceEntityId, source) == null)
                source.Entity.transform.SetPositionAndRotation(new Vector3(update.X, 0f, update.Z),
                    Quaternion.Euler(0f, update.Yaw, 0f));
            var clip = JsonUtility.FromJson<AttackWarningClip>(update.ClipDataJson);
            float untilHit = Mathf.Max(0f, ((long)update.ImpactTick * StepUs - worldUs + RenderDelayUs) / 1000000f);
            source.Marker = new AttackWarningMarker
            {
                Attacker = source.Entity, SignalType = (WarningSignalType)update.Signal, ParryWeight = clip.ParryWeight,
                DetectionRadius = clip.DetectionRadius, DetectionAngle = clip.DetectionAngle,
                CoverageShape = clip.CoverageShape, CoverageCenterOffset = clip.CoverageCenterOffset,
                ClashPositionOffset = clip.ClashPositionOffset, AllowInPlaceParry = clip.AllowInPlaceParry,
                RestrictedInnerRadius = clip.RestrictedInnerRadius, InPlaceLineTolerance = clip.InPlaceLineTolerance,
                StartTime = Time.time, Duration = untilHit, ExpectedHitTime = Time.time+untilHit,
                DirectClashTimeOffset = clip.DirectClashTimeOffset
            };
            CombatWarningManager.Register(source.Marker);
        }

        public void Tick(long worldUs, ITargetFinder finder)
        {
            foreach (var pair in _sources)
            {
                var source = pair.Value;
                if (source.Marker != null && worldUs - RenderDelayUs >= source.ExpiresUs) Close(source);
                // 预警可在命中前关闭，支援切入和反击仍可能持有同一攻击者。
                // 跟随插值后的怪物，只有预警期间才允许临时使用报文坐标。
                var origin = FollowOrigin(pair.Key, source);
                if (source.Marker != null) continue;
                // 常规锁定已接管同一敌人时，后续动作直接读取带碰撞体的模型根。
                // 不注销招架契约，也不覆盖其他攻击者的上下文。
                if (finder != null && finder.CombatContextTarget == source.Entity &&
                    (origin == null || finder.GetTarget() == origin))
                    finder.ClearCombatContextTarget();
                if (origin == null && source.Entity.gameObject.activeSelf)
                    source.Entity.gameObject.SetActive(false);
            }
        }

        public Observation Capture(CharacterEntity role, long worldUs)
        {
            var marker = CombatWarningManager.GetAnyValidWarning(role);
            if (marker == null) return null;
            long presentationUs = Math.Max(0L, worldUs - RenderDelayUs);
            foreach (var pair in _sources)
                if (ReferenceEquals(pair.Value.Marker, marker) && presentationUs < pair.Value.ExpiresUs)
                    return new Observation(new WorldPartyThreatKey
                    {
                        SourceEntityId = pair.Key, SourceInstance = pair.Value.Instance, ClipId = pair.Value.Clip
                    }, marker, (ulong)(presentationUs / StepUs));
            return null;
        }

        public bool IsSource(long entity, Transform target) =>
            _sources.TryGetValue(entity, out var source) && source.Entity.transform == target;

        public CharacterEntity Attacker(WorldPartyThreatKey key) =>
            key != null && _sources.TryGetValue(key.SourceEntityId, out var source) && source.Instance == key.SourceInstance
                ? source.Entity : null;



        public CrossFlashParameters? FilterFlash(long entity, ulong instance, long worldUs, CrossFlashParameters parameters)
        {
            if (!_sources.TryGetValue(entity, out var source) || source.Instance != instance ||
                source.Marker == null || worldUs - RenderDelayUs >= source.ExpiresUs) return null;
            parameters.Duration = Mathf.Min(parameters.Duration, (source.ExpiresUs - worldUs + RenderDelayUs) / 1000000f);
            if (source.Marker.SignalType == WarningSignalType.Red_Unparryable)
                parameters.FlashColor = new Color(1f, 0.08f, 0.05f, parameters.FlashColor.a);
            return parameters;
        }

        private Transform FollowOrigin(long entity, Source source)
        {
            var view = _findEnemy(entity);
            if (view == null || !view.activeInHierarchy) return null;
            var origin = view.transform;
            source.Entity.transform.SetPositionAndRotation(origin.position, origin.rotation);
            return origin;
        }

        private static void Close(Source source)
        {
            if (source.Marker == null) return;
            CombatWarningManager.Unregister(source.Marker);
            source.Marker = null;
        }

        public void Remove(long entity)
        {
            if (!_sources.Remove(entity, out var source)) return;
            DisposeSource(source);
        }

        private static void DisposeSource(Source source)
        {
            Close(source);
            if (source.Entity == null) return;
            source.Entity.gameObject.SetActive(false);
            Object.Destroy(source.Entity.gameObject);
        }

        public void Dispose()
        {
            foreach (var source in _sources.Values) DisposeSource(source);
            _sources.Clear();
        }
    }
}
