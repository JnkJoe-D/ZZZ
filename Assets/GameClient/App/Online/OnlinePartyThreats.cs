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
        private sealed class Source
        {
            public OnlineThreatSource Entity;
            public Transform Origin;
            public AttackWarningMarker Marker;
            public ulong Instance;
            public string Clip;
        }

        private readonly Dictionary<long, Source> _sources = new();

        public void Apply(WorldPartyThreat update, long worldUs, GameObject knownOrigin)
        {
            _sources.TryGetValue(update.SourceEntityId, out var source);
            if (update.Closed)
            {
                if (source != null && update.SourceInstance == source.Instance && update.ClipId == source.Clip)
                    Close(source);
                return;
            }
            if (source != null && (source.Instance > update.SourceInstance ||
                source.Instance == update.SourceInstance && source.Clip == update.ClipId)) return;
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
            if (knownOrigin != null) source.Origin = knownOrigin.transform;
            if (source.Origin != null)
                FollowOrigin(source);
            else
                source.Entity.transform.SetPositionAndRotation(new Vector3(update.X, 0f, update.Z),
                    Quaternion.Euler(0f, update.Yaw, 0f));
            var clip = JsonUtility.FromJson<AttackWarningClip>(update.ClipDataJson);
            long step = Game.Online.Motion.WorldActionMotor.StepUs;
            float untilHit = Mathf.Max(0f, ((long)update.ImpactTick * step - worldUs) / 1000000f);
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

        public void Tick()
        {
            foreach (var source in _sources.Values)
                if (source.Marker != null && source.Origin != null) FollowOrigin(source);
        }

        private static void FollowOrigin(Source source) =>
            source.Entity.transform.SetPositionAndRotation(source.Origin.position, source.Origin.rotation);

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
            if (source.Entity != null) Object.Destroy(source.Entity.gameObject);
        }

        public void Dispose()
        {
            foreach (var source in _sources.Values) DisposeSource(source);
            _sources.Clear();
        }
    }
}
