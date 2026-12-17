using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ATEditor;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;
using AS = global::ActionSystem;
using Clip = ATEditor.AnimationClip;
using Object = UnityEngine.Object;
using static Game.Editor.Online.WorldActionExporter;

namespace Game.Editor.Online
{
    internal static class WorldCombatActionExporter
    {
        internal const int SchemaVersion = 2;
        internal const string PayloadName = "world-actions-v2.json";
        internal const string ManifestName = "world-combat-manifest.json";

        [MenuItem("Tools/Online/Export World Combat", true)]
        private static bool CanExport() =>
            !EditorApplication.isPlayingOrWillChangePlaymode && Selection.activeObject is WorldCombatExportProfile;

        [MenuItem("Tools/Online/Export World Combat")]
        private static void ExportSelected()
        {
            var folder = EditorUtility.OpenFolderPanel("导出联机战斗数据", "", "");
            if (!string.IsNullOrEmpty(folder)) Export((WorldCombatExportProfile)Selection.activeObject, folder);
        }

        internal static WorldActionExportManifest Export(WorldCombatExportProfile profile, string folder,
            bool sampleMotion = true, bool compactPayload = false)
        {
            if (!CanBuild(profile)) throw new InvalidOperationException("联机战斗导出配置缺少动作、路由、输入或命中效果。");

            var movement = Build(profile.Movement, sampleMotion);
            var attacks = new HashSet<AS.ActionConfigAsset>(profile.Attacks);
            var allowed = new HashSet<AS.ActionConfigAsset>(profile.Movement.Actions);
            allowed.UnionWith(attacks);
            if (allowed.Count != profile.Movement.Actions.Length + profile.Attacks.Length ||
                allowed.Select(action => action.ID).Distinct().Count() != allowed.Count)
                throw new InvalidOperationException("联机战斗导出包含重复动作或动作 ID。");

            var definitions = allowed.ToDictionary(action => action.ID);
            var sources = new HashSet<Object> { profile, profile.LightAttack, profile.HitEffects };
            var skills = new cfg.ZZZ.TbSkill(SimpleJSON.JSON.Parse(profile.Movement.SkillTable.text));
            var effects = profile.HitEffects.BuildIndex();
            var attackClips = new Dictionary<AS.ActionConfigAsset, Clip[]>();
            var attackData = new List<WorldCombatExportAttack>();
            var entries = new List<WorldActionExportEntry>(movement.actions);

            using var sampler = sampleMotion ? new WorldActionMotionSampler(profile.Movement.Role.Prefab) : null;
            foreach (var attack in profile.Attacks)
            {
                ValidateSkill(attack, skills);
                var enabled = ReadEnabledClips(attack, includeCombat: true);
                var slots = enabled.OfType<Clip>().OrderBy(clip => clip.StartTime).ToArray();
                int duration = ToMicroseconds(attack.Timeline.Duration);
                ValidateSlots(attack, slots, duration);
                var filter = RequireSingle<MotionFilterClip>(attack, enabled, "运动过滤");
                if (ToMicroseconds(filter.StartTime) != 0 || ToMicroseconds(filter.EndTime) != duration ||
                    filter.localDeltaFilterMode != MotionWindowLocalDeltaFilterMode.ZeroLocalX ||
                    filter.collisionMode is not (RootMotionCollisionMode.DefaultSlide or RootMotionCollisionMode.StopAtObstacle))
                    throw Error(attack, "联机攻击需要全程的局部 X 过滤和已登记的碰撞模式。");

                var complete = ReadCompletion(attack, profile.Movement.RootAction, allowed);
                var windows = ReadWindows(attack, enabled.OfType<RouteWindowClip>(), includeBuffer: true);
                var routes = ReadRoutes(attack, profile.Movement, allowed, windows, sources, profile.LightAttack);
                var descriptor = ReadAttack(attack, enabled, duration, effects, sources);
                descriptor.animations = slots.Select(DescribeSlot).ToArray();
                attackClips.Add(attack, slots);
                attackData.Add(descriptor);
                sources.UnionWith(new Object[] { attack, attack.Timeline, slots[0].animationClip, slots[1].animationClip });
                entries.Add(new WorldActionExportEntry
                {
                    actionId = attack.ID,
                    actionGuid = GuidOf(attack),
                    timelineGuid = GuidOf(attack.Timeline),
                    animationGuid = descriptor.animations[0].guid,
                    animationFileId = descriptor.animations[0].fileId,
                    durationUs = duration,
                    // 战斗根运动曲线以整条时间轴为相位，客户端仍使用原动画槽位播放。
                    animationDurationUs = duration,
                    completeActionId = complete != null ? complete.ID : 0,
                    localDeltaFilter = filter.localDeltaFilterMode.ToString(),
                    filterEndUs = duration,
                    stopAtObstacle = filter.collisionMode == RootMotionCollisionMode.StopAtObstacle,
                    windows = SelectPublishedWindows(windows, routes),
                    routes = routes,
                    rawMotion = sampler?.SampleTimeline(slots[0], slots[1], attack.Timeline.Duration)
                });
            }

            foreach (var entry in entries)
            {
                var origin = definitions[entry.actionId];
                bool isAttack = attackClips.TryGetValue(origin, out var sourceSlots);
                var routes = isAttack ? entry.routes :
                    ReadRoutes(origin, profile.Movement, attacks, entry.windows, sources, profile.LightAttack);
                var targets = routes.Select(route => route.targetActionId);
                if (isAttack && entry.completeActionId != 0) targets = targets.Append(entry.completeActionId);
                if (!sampleMotion) continue;
                var pending = targets.Distinct().ToArray();
                if (pending.Length == 0)
                {
                    if (isAttack) entry.transitions = Array.Empty<WorldActionExportTransition>();
                    continue;
                }

                var sourceClip = isAttack ? sourceSlots[0] : RequireSingle<Clip>(origin, ReadEnabledClips(origin), "主动画");
                var transitions = pending.Select(id =>
                {
                    var target = definitions[id];
                    var targetClip = attackClips.TryGetValue(target, out var targetSlots) ? targetSlots[0] :
                        RequireSingle<Clip>(target, ReadEnabledClips(target), "主动画");
                    return ReadTransition(origin, target, entry, sourceClip, targetClip, sampler,
                        isAttack ? sourceSlots[1] : null);
                });
                entry.transitions = (isAttack ? transitions : entry.transitions.Concat(transitions))
                    .OrderBy(item => item.targetActionId).ToArray();
                if (!isAttack)
                    entry.routes = entry.routes.Concat(routes).OrderBy(item => item.order).ToArray();
            }

            if (!sampleMotion) return null;
            var data = new WorldCombatExportData
            {
                schemaVersion = SchemaVersion,
                unityVersion = movement.unityVersion,
                sampleRate = movement.sampleRate,
                characterDefinitionId = movement.characterDefinitionId,
                rootActionId = movement.rootActionId,
                shortMoveThresholdUs = movement.shortMoveThresholdUs,
                moveDecelerationSeconds = movement.moveDecelerationSeconds,
                residualDurationSeconds = movement.residualDurationSeconds,
                sources = movement.sources.Concat(sources.Select(DescribeSource)).GroupBy(item => item.path)
                    .Select(group => group.First()).OrderBy(item => item.path, StringComparer.Ordinal).ToArray(),
                actions = entries.OrderBy(item => item.actionId).ToArray(),
                attacks = attackData.OrderBy(item => item.actionId).ToArray(),
                target = profile.Target
            };
            var payload = Serialize(data, !compactPayload);
            var manifest = new WorldActionExportManifest
            {
                schemaVersion = SchemaVersion, exporterVersion = "2.5.0",
                sha256 = Hash(payload), actionCount = data.actions.Length, transitionSampleBasis = "fullyWeightedSource"
            };
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, PayloadName), payload);
            File.WriteAllBytes(Path.Combine(folder, ManifestName), Serialize(manifest));
            return manifest;
        }

        private static bool CanBuild(WorldCombatExportProfile profile) =>
            !EditorApplication.isPlayingOrWillChangePlaymode && profile != null && profile.Movement != null &&
            profile.Attacks is { Length: > 0 } && profile.Attacks.All(attack => attack != null) &&
            profile.LightAttack != null && profile.LightAttack.ValueKind == AS.InputValueKind.Button &&
            profile.HitEffects != null && profile.Target != null;

        private static void ValidateSlots(AS.ActionConfigAsset action, Clip[] slots, int duration)
        {
            if (slots.Length != 2 || action.Timeline.isLoop ||
                slots.Any(clip => clip.animationClip == null || clip.animationClip.isLooping ||
                    clip.playbackSpeed != 1f || clip.layer != 0 || clip.overrideMask != null ||
                    ToMicroseconds(clip.GetResolvedAnimStartOffsetSeconds()) != 0 ||
                    Math.Abs(clip.Duration - clip.animationClip.length) > 0.0001f))
                throw Error(action, "战斗时间轴必须使用两个原速非循环的第 0 层动画片段。");

            var first = slots[0];
            var second = slots[1];
            int recoveryFrame = Mathf.RoundToInt(second.StartTime * WorldActionMotionSampler.SampleRate);
            int recoveryUs = ToMicroseconds(second.StartTime);
            int frameUs = ToMicroseconds(recoveryFrame / (float)WorldActionMotionSampler.SampleRate);
            if (first.StartTime != 0f || first.BlendInDuration != 0f || recoveryUs <= 0 ||
                Math.Abs(recoveryUs - frameUs) > 1 ||
                second.BlendInDuration <= 0f || Math.Abs(ToMicroseconds(second.EndTime) - duration) > 1 ||
                Math.Abs(first.EndTime - second.StartTime - second.BlendInDuration) > 0.0001f)
                throw Error(action, "战斗动画需要在 60 Hz 边界交接，混合时长应与两段重叠长度相同。");
        }

        private static WorldCombatExportAttack ReadAttack(AS.ActionConfigAsset attack, ClipBase[] enabled,
            int duration, Dictionary<int, HitEffectAsset> effects, HashSet<Object> sources)
        {
            var rotation = RequireSingle<RotationClip>(attack, enabled, "转向");
            int turnEndUs = ToMicroseconds(rotation.EndTime);
            if (rotation.StartTime != 0f || turnEndUs <= 0 || turnEndUs > duration ||
                rotation.referenceDirection != RotationReference.TargetThenInputWithCamera ||
                rotation.updateFrequency != UpdateFrequency.Continuous || rotation.rotationMode != RotationMode.Immediate ||
                rotation.localRotationOffset != Vector3.zero)
                throw Error(attack, "转向窗口需从零开始，即时朝向目标或移动方向。");

            var hits = enabled.OfType<HitClip>().OrderBy(clip => clip.StartTime)
                .Select(clip => ReadHit(attack, clip, effects, sources)).ToArray();
            var ids = new HashSet<Guid>();
            int previous = 0;
            foreach (var hit in hits)
            {
                if (hit.sampleUs <= previous || hit.sampleUs >= duration || !ids.Add(Guid.Parse(hit.clipId)))
                    throw Error(attack, "命中采样需位于动作内部，且采样时刻和片段 ID 均不能重复。");
                previous = hit.sampleUs;
            }
            if (hits.Length == 0) throw Error(attack, "缺少命中片段。");

            return new WorldCombatExportAttack { actionId = attack.ID, turnEndUs = turnEndUs, hits = hits };
        }

        private static WorldCombatExportHit ReadHit(AS.ActionConfigAsset attack, HitClip clip,
            Dictionary<int, HitEffectAsset> effects, HashSet<Object> sources)
        {
            var plan = clip.ReadSequence();
            var row = plan.rounds[0];
            var scope = row.Scope(clip);
            var filter = row.Filter(clip);
            if (plan.rounds.Length != 1 || row.strikes.Length != 1 ||
                plan.RoundTime(0, clip.Duration) != 0 || row.StrikeTime(0) != 0 || scope.shape.shapeType != HitBoxType.Sector ||
                scope.bindPoint != BindPoint.LogicRoot || scope.hitBoxFollowMode != HitBoxFollowMode.PositionOnly ||
                scope.positionOffset.x != 0f || scope.positionOffset.z != 0f || scope.rotationOffset != Vector3.zero ||
                filter.isSelfImpacted || filter.maxHitTargets != 0 || scope.shape.radius <= 0 || scope.shape.height <= 0 ||
                scope.shape.angle <= 0 || scope.shape.angle > 360 || !Guid.TryParse(clip.clipId, out _))
                throw Error(attack, "只支持根节点单次扇形检测。");

            int effectId = plan.Resolve(0, 0).hitEffectId;
            if (!effects.TryGetValue(effectId, out var effect))
                throw Error(attack, $"命中效果 {effectId} 未登记。");
            var damage = effect.Effects.Where(item => item != null && item.EffectType == cfg.ZZZ.HitEffectType.Damage).ToArray();
            if (damage.Length != 1 || damage[0].Chance != 1f || damage[0].EffectTarget != cfg.ZZZ.EffectTarget.Victim ||
                !(damage[0].Value > 0f) || float.IsInfinity(damage[0].Value))
                throw Error(attack, "试点需要一项确定作用于受击者的伤害倍率。");

            sources.Add(effect);
            return new WorldCombatExportHit
            {
                clipId = clip.clipId, sampleUs = ToMicroseconds(clip.StartTime),
                radius = scope.shape.radius, height = scope.shape.height, angle = scope.shape.angle,
                offsetY = scope.positionOffset.y, hitEffectId = effectId, damageMultiplier = damage[0].Value
            };
        }

        private static WorldCombatExportAnimation DescribeSlot(Clip clip)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip.animationClip, out string guid, out long fileId);
            return new WorldCombatExportAnimation
            {
                guid = guid, fileId = fileId, startUs = ToMicroseconds(clip.StartTime),
                endUs = ToMicroseconds(clip.EndTime), blendUs = ToMicroseconds(clip.BlendInDuration)
            };
        }

        private static WorldActionExportSource DescribeSource(Object asset)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            return new WorldActionExportSource
            {
                path = path, guid = AssetDatabase.AssetPathToGUID(path),
                dependencyHash = AssetDatabase.GetAssetDependencyHash(path).ToString()
            };
        }
    }
}
