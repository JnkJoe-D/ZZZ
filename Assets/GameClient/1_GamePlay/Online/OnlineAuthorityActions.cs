using System;
using System.Collections.Generic;
using ATEditor;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEngine;
using AS = global::ActionSystem;
using TimelineAnimation = ATEditor.AnimationClip;

namespace Game.GamePlay.Online
{
    /// <summary>从发布数据绑定正式动作，共享保留动画与根运动片段的播放副本。</summary>
    internal sealed class OnlineAuthorityActions : IDisposable
    {
        [Serializable]
        private sealed class Data
        {
            public int characterDefinitionId;
            public int rootActionId;
            public Entry[] actions;
            public Attack strike;
            public Attack[] attacks;
            public CombatTarget target;
        }

        [Serializable]
        private sealed class Entry
        {
            public int actionId;
            public string actionGuid;
            public int durationUs;
            public bool loop;
            public Transition[] transitions;
        }

        [Serializable]
        private sealed class Attack
        {
            public int actionId;
            public AnimationSlot[] animations;
        }

        [Serializable]
        private sealed class CombatTarget
        {
            public float aimRange;
        }

        [Serializable]
        private sealed class AnimationSlot
        {
            public int startUs;
            public int endUs;
            public int blendUs;
        }

        [Serializable]
        private sealed class Transition
        {
            public int targetActionId;
            public int blendUs;
        }

        private readonly Dictionary<int, ActionTimeline> _timelines = new();
        private readonly Dictionary<(int From, int To), float> _blends = new();
        private readonly Dictionary<int, float[]> _playbackBoundaries = new();
        private readonly int _characterDefinitionId;

        public OnlineMotionCatalog Motion { get; }
        public RoleConfigAsset Role { get; }
        public float CombatAimRange { get; }

        public OnlineAuthorityActions(string actionData, OnlineActionPilotSettings settings, bool includesCombat)
            : this(actionData, settings.CharacterDefinitionId, settings.Role, includesCombat) { }

        public OnlineAuthorityActions(string actionData, int definitionId, RoleConfigAsset role, bool includesCombat,
            IReadOnlyDictionary<string, AS.ActionConfigAsset> published = null)
        {
            var data = JsonUtility.FromJson<Data>(actionData);
            Role = role;
            var root = Role?.Prefab?.GetComponent<ActionRoleEntity>()?.RootAction;
            if (data?.actions == null || root == null || data.rootActionId != root.ID ||
                data.characterDefinitionId != definitionId)
                throw new InvalidOperationException("联机动作包的角色或根动作与 Unity 角色配置不一致。");

            var attacks = new Dictionary<int, AnimationSlot[]>();
            if (data.strike != null)
                attacks.Add(data.strike.actionId, data.strike.animations);
            if (data.attacks != null)
                foreach (var attack in data.attacks)
                    attacks.Add(attack.actionId, attack.animations);
            if (includesCombat != (attacks.Count != 0))
                throw new InvalidOperationException("联机动作包的战斗配置与试点模式不一致。");

            Motion = new OnlineMotionCatalog(actionData);
            CombatAimRange = data.target?.aimRange ?? 0f;
            _characterDefinitionId = data.characterDefinitionId;
            var assets = published == null ? AS.ActionDependencyCollector.Collect(root) : null;
            if (published != null && published.Count != data.actions.Length)
                throw new InvalidOperationException($"角色 {definitionId} 的动作引用数量与发布包不一致。");
            try
            {
                foreach (var entry in data.actions)
                {
                    var matched = published == null
                        ? FindLegacyAction(assets, entry.actionId)
                        : FindPublishedAction(published, entry, root);
                    var source = matched?.Timeline;
                    if (source == null || source.isLoop != entry.loop ||
                        Mathf.Abs(source.Duration - entry.durationUs / 1_000_000f) > 0.0001f)
                        throw new InvalidOperationException($"联机动作 {entry.actionId} 的时间轴与发布数据不一致。");

                    var visual = UnityEngine.Object.Instantiate(source);
                    visual.name = source.name;
                    visual.Id = entry.actionId;
                    visual.hideFlags = HideFlags.DontSave;
                    if (!_timelines.TryAdd(entry.actionId, visual))
                    {
                        UnityEngine.Object.Destroy(visual);
                        throw new InvalidOperationException($"联机动作包重复登记 {entry.actionId}。");
                    }
                    bool attack = attacks.TryGetValue(entry.actionId, out var slots);
                    _playbackBoundaries.Add(entry.actionId, RetainPlayback(visual, slots, attack));
                    foreach (var edge in entry.transitions)
                        _blends.Add((entry.actionId, edge.targetActionId), edge.blendUs / 1_000_000f);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static AS.ActionConfigAsset FindLegacyAction(IReadOnlyList<AS.ActionConfigAsset> assets, int actionId)
        {
            AS.ActionConfigAsset matched = null;
            foreach (var asset in assets)
            {
                if (asset.ID != actionId) continue;
                if (matched != null)
                    throw new InvalidOperationException($"角色动作 ID {actionId} 重复。");
                matched = asset;
            }
            return matched;
        }

        private static AS.ActionConfigAsset FindPublishedAction(IReadOnlyDictionary<string, AS.ActionConfigAsset> published,
            Entry entry, AS.ActionConfigAsset root)
        {
            if (string.IsNullOrEmpty(entry.actionGuid) || !published.TryGetValue(entry.actionGuid, out var asset) ||
                asset == null || asset.ID != entry.actionId || (root.ID == entry.actionId && root != asset))
                throw new InvalidOperationException($"联机动作 {entry.actionId} 缺少精确发布引用，GUID {entry.actionGuid}。");
            return asset;
        }

        private static float[] RetainPlayback(ActionTimeline timeline, AnimationSlot[] expected, bool includesEffects)
        {
            timeline.beforePlayEvents.Clear();
            timeline.onCompleteEvents.Clear();
            timeline.Groups.RemoveAll(group => !group.isEnabled);
            var animations = new List<TimelineAnimation>();
            var boundaries = new SortedSet<float>();
            foreach (var group in timeline.Groups)
            {
                group.tracks.RemoveAll(track => !track.isEnabled || track.isMuted || !track.CanPlay);
                foreach (var track in group.tracks)
                {
                    // 保留动画与角色本地运动，权威命中和业务事件由网络结果处理。
                    track.clips.RemoveAll(clip => clip == null || !clip.isEnabled ||
                        !(clip is TimelineAnimation || clip is RotationClip || clip is MotionFilterClip ||
                          clip is RotationFilterClip || clip is VisualOffsetClip || clip is VisualOffsetRecoverClip ||
                          clip is VisualRotationOffsetClip || (includesEffects && clip is VFXClip)));
                    foreach (var clip in track.clips)
                    {
                        if (clip is TimelineAnimation animation && animation.animationClip != null)
                            animations.Add(animation);
                        boundaries.Add(clip.StartTime);
                        boundaries.Add(clip.EndTime);
                    }
                }
            }
            int count = includesEffects ? expected?.Length ?? 0 : 1;
            if (count == 0 || animations.Count != count)
                throw new InvalidOperationException($"联机动作 {timeline.Id} 的主动画槽位缺失。");

            animations.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
            for (int i = 0; i < animations.Count; i++)
            {
                var animation = animations[i];
                if (!includesEffects) continue;
                var slot = expected[i];
                if (Mathf.Abs(animation.StartTime - slot.startUs / 1_000_000f) > 0.0001f ||
                    Mathf.Abs(animation.EndTime - slot.endUs / 1_000_000f) > 0.0001f ||
                    Mathf.Abs(animation.BlendInDuration - slot.blendUs / 1_000_000f) > 0.0001f)
                    throw new InvalidOperationException($"联机动作 {timeline.Id} 的动画槽位 {i + 1} 已改变，请重新导出。");
            }
            var result = new float[boundaries.Count];
            boundaries.CopyTo(result);
            return result;
        }

        public IReadOnlyList<float> GetPlaybackBoundaries(int actionId) => _playbackBoundaries[actionId];
        public bool Supports(int definitionId) => definitionId == _characterDefinitionId;
        public bool TryGet(int actionId, out ActionTimeline timeline) => _timelines.TryGetValue(actionId, out timeline);
        public bool TryGetBlend(int from, int to, out float seconds) => _blends.TryGetValue((from, to), out seconds);

        public void Dispose()
        {
            foreach (var timeline in _timelines.Values) UnityEngine.Object.Destroy(timeline);
            _timelines.Clear();
            _blends.Clear();
            _playbackBoundaries.Clear();
        }
    }
}
