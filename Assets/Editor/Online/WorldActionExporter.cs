using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ATEditor;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Conditions;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEditor;
using UnityEngine;
using AS = global::ActionSystem;
using Clip = ATEditor.AnimationClip;
using Object = UnityEngine.Object;

namespace Game.Editor.Online
{
    internal static class WorldActionExporter
    {
        private const int SchemaVersion = 1;
        private const string ExporterVersion = "1.3.0";
        private const string PayloadName = "world-actions-v1.json";
        private const string ManifestName = "world-actions-manifest.json";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        [MenuItem("Tools/Online/Export World Actions", true)]
        private static bool CanExport() =>
            !EditorApplication.isPlayingOrWillChangePlaymode && Selection.activeObject is WorldActionExportProfile;

        [MenuItem("Tools/Online/Export World Actions")]
        private static void ExportSelected()
        {
            string folder = EditorUtility.OpenFolderPanel("导出联机动作数据", "", "");
            if (string.IsNullOrEmpty(folder)) return;
            var manifest = Export((WorldActionExportProfile)Selection.activeObject, folder);
            Debug.Log($"[WorldActionExport] {manifest.actionCount} 个动作，SHA-256 {manifest.sha256}。");
        }

        internal static WorldActionExportManifest Export(WorldActionExportProfile profile, string folder)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请在编辑模式导出联机动作。");
            var data = Build(profile);
            ValidateDataVersion(data.schemaVersion);
            byte[] payload = Serialize(data);
            var manifest = new WorldActionExportManifest
            {
                schemaVersion = SchemaVersion,
                exporterVersion = ExporterVersion,
                sha256 = Hash(payload),
                actionCount = data.actions.Length,
                transitionSampleBasis = "fullyWeightedSource"
            };

            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, PayloadName), payload);
            File.WriteAllBytes(Path.Combine(folder, ManifestName), Serialize(manifest));
            return manifest;
        }

        internal static WorldActionExportData Build(WorldActionExportProfile profile, bool sampleMotion = true)
        {
            ValidateProfile(profile);
            var definitions = profile.Actions.OrderBy(action => action.ID).ToArray();
            var allowed = new HashSet<AS.ActionConfigAsset>(definitions);
            var skills = new cfg.ZZZ.TbSkill(SimpleJSON.JSON.Parse(profile.SkillTable.text));
            var buffs = profile.BuffTable != null ? new cfg.ZZZ.TbBuff(SimpleJSON.JSON.Parse(profile.BuffTable.text)) : null;
            var sources = new HashSet<Object> { profile, profile.Role, profile.Role.Prefab, profile.Move,
                profile.LostRawMove, profile.SkillTable };
            if (profile.LostMove != null) sources.Add(profile.LostMove);
            if (profile.Evade != null) sources.Add(profile.Evade);
            if (profile.BuffTable != null) sources.Add(profile.BuffTable);
            var items = new List<WorldActionExportEntry>(definitions.Length);
            var clips = new Dictionary<int, Clip>();

            foreach (var action in definitions)
            {
                ValidateSkill(action, skills);
                var enabled = ReadEnabledClips(action);
                var animation = RequireSingle<Clip>(action, enabled, "主动画");
                ValidateAnimation(action, animation);
                sources.Add(action);
                sources.Add(action.Timeline);
                sources.Add(animation.animationClip);
                clips.Add(action.ID, animation);

                var filter = RequireSingle<MotionFilterClip>(action, enabled, "运动过滤");
                if (ToMicroseconds(filter.StartTime) != 0 || filter.EndTime <= 0f ||
                    ToMicroseconds(filter.EndTime) > ToMicroseconds(action.Timeline.Duration) ||
                    filter.collisionMode is not (RootMotionCollisionMode.DefaultSlide or RootMotionCollisionMode.StopAtObstacle) ||
                    !Enum.IsDefined(typeof(MotionWindowLocalDeltaFilterMode), filter.localDeltaFilterMode))
                    throw Error(action, "当前版本只支持从 0 秒开始的局部位移过滤和已登记的碰撞模式。");

                var rotations = enabled.OfType<RotationClip>().ToArray();
                var continuous = rotations.FirstOrDefault(clip => SupportsRotation(clip, action.Timeline.Duration));
                var entryRotation = rotations.FirstOrDefault(clip => SupportsEntryRotation(clip, action.Timeline.Duration));
                if (rotations.Length != (continuous != null ? 1 : 0) + (entryRotation != null ? 1 : 0) ||
                    (continuous != null && entryRotation != null && ToMicroseconds(entryRotation.EndTime) > ToMicroseconds(continuous.StartTime)))
                    throw Error(action, "支持一段相机相对插值转向和一段起手立即转向，两个区间须分开。");

                var windows = ReadWindows(action, enabled.OfType<RouteWindowClip>());
                var routes = ReadRoutes(action, profile, allowed, windows, sources);
                var completion = ReadCompletion(action, profile.RootAction, allowed);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(animation.animationClip, out string animationGuid, out long fileId);
                items.Add(new WorldActionExportEntry
                {
                    actionId = action.ID,
                    actionGuid = GuidOf(action),
                    timelineGuid = GuidOf(action.Timeline),
                    animationGuid = animationGuid,
                    animationFileId = fileId,
                    durationUs = ToMicroseconds(action.Timeline.Duration),
                    loop = action.Timeline.isLoop,
                    // 轴回卷会重新进入动画片段，循环位移周期取时间轴而非 FBX 总时长。
                    animationDurationUs = ToMicroseconds(action.Timeline.isLoop ? action.Timeline.Duration : animation.animationClip.length),
                    animationLoop = action.Timeline.isLoop || animation.animationClip.isLooping,
                    animationOffsetUs = ToMicroseconds(animation.GetResolvedAnimStartOffsetSeconds()),
                    completeActionId = completion != null ? completion.ID : 0,
                    localDeltaFilter = filter.localDeltaFilterMode.ToString(),
                    filterEndUs = ToMicroseconds(filter.EndTime),
                    stopAtObstacle = filter.collisionMode == RootMotionCollisionMode.StopAtObstacle,
                    turnWithMoveDirection = continuous != null,
                    turnSpeed = continuous != null ? ResolveTurnSpeed(profile.Role.Prefab) : 0f,
                    turnStartUs = continuous != null ? ToMicroseconds(continuous.StartTime) : 0,
                    turnEndUs = continuous != null ? ToMicroseconds(continuous.EndTime) : 0,
                    faceMoveOnEnterUntilUs = entryRotation != null ? ToMicroseconds(entryRotation.EndTime) : 0,
                    perfectEvadeWindows = ReadPerfectEvadeWindows(action, enabled.OfType<BuffClip>(), buffs),
                    windows = SelectPublishedWindows(windows, routes),
                    routes = routes
                });
            }

            if (sampleMotion)
            {
                using var sampler = new WorldActionMotionSampler(profile.Role.Prefab);
                for (int i = 0; i < items.Count; i++)
                {
                    var action = definitions[i];
                    var item = items[i];
                    var clip = clips[action.ID];
                    item.rawMotion = sampler.SampleClip(clip, action.Timeline.isLoop ? action.Timeline.Duration : null);
                    item.transitions = item.routes.Select(route => route.targetActionId)
                        .Concat(item.completeActionId == 0 ? Array.Empty<int>() : new[] { item.completeActionId })
                        .Distinct().OrderBy(id => id)
                        .Select(id => ReadTransition(action, definitions.First(candidate => candidate.ID == id),
                            item, clip, clips[id], sampler))
                        .ToArray();
                }
            }

            return new WorldActionExportData
            {
                schemaVersion = SchemaVersion,
                unityVersion = Application.unityVersion,
                sampleRate = WorldActionMotionSampler.SampleRate,
                characterDefinitionId = profile.CharacterDefinitionId,
                rootActionId = profile.RootAction.ID,
                shortMoveThresholdUs = ToMicroseconds(profile.Role.InputConfig.MoveShortInputThreshold),
                moveDecelerationSeconds = profile.Role.InputConfig.MoveInputDecelerationDuration,
                residualDurationSeconds = profile.Role.InputConfig.MoveInputResidualDuration,
                sources = sources.Select(AssetDatabase.GetAssetPath).Distinct().OrderBy(path => path, StringComparer.Ordinal)
                    .Select(path => new WorldActionExportSource
                    {
                        path = path,
                        guid = AssetDatabase.AssetPathToGUID(path),
                        dependencyHash = AssetDatabase.GetAssetDependencyHash(path).ToString()
                    }).ToArray(),
                actions = items.ToArray()
            };
        }

        private static void ValidateProfile(WorldActionExportProfile profile)
        {
            if (profile == null || profile.CharacterDefinitionId <= 0 || profile.Role?.Prefab == null ||
                profile.Role.InputConfig == null || profile.RootAction == null || profile.Move == null ||
                profile.Move.ValueKind != AS.InputValueKind.Vector2 || profile.LostRawMove == null || profile.SkillTable == null)
                throw new InvalidOperationException("联机导出配置缺少角色、根动作、输入定义或技能表。");
            if (profile.Role.Prefab.GetComponent<ActionRoleEntity>()?.RootAction != profile.RootAction)
                throw new InvalidOperationException("导出根动作与角色预制体上的根动作不一致。");
            if (ToMicroseconds(profile.Role.InputConfig.MoveShortInputThreshold) <= 0)
                throw new InvalidOperationException("原始移动的短按阈值必须为正数。");
            float deceleration = profile.Role.InputConfig.MoveInputDecelerationDuration;
            if (float.IsNaN(deceleration) || float.IsInfinity(deceleration) || deceleration < 0f)
                throw new InvalidOperationException("移动输入的阻尼时长无效。");
            if (profile.LostMove != null && profile.LostMove == profile.LostRawMove)
                throw new InvalidOperationException("LostMove 与 LostRawMove 必须引用各自的事件定义。");
            if (profile.Evade != null && profile.Evade.ValueKind != AS.InputValueKind.Button)
                throw new InvalidOperationException("闪避输入必须是 Button。");
            if (profile.ExcludedEvents == null || profile.ExcludedEvents.Any(item =>
                item == null || item == profile.LostRawMove || item == profile.LostMove))
                throw new InvalidOperationException("排除的系统事件含空引用或已接入的移动事件。");
            if (profile.Actions == null || !profile.Actions.Contains(profile.RootAction) ||
                profile.Actions.Any(action => action == null || action.ID <= 0) ||
                profile.Actions.Select(action => action.ID).Distinct().Count() != profile.Actions.Length)
                throw new InvalidOperationException("联机导出配置存在无效或重复的动作 ID。");
        }

        internal static ClipBase[] ReadEnabledClips(AS.ActionConfigAsset action, bool includeCombat = false)
        {
            var timeline = action.Timeline;
            if (timeline == null || ToMicroseconds(timeline.Duration) <= 0)
                throw Error(action, "时间轴缺失或时长无效。");
            if (timeline.beforePlayEvents.Count != 0 || timeline.onCompleteEvents.Count != 0)
                throw Error(action, "当前版本无法导出时间轴开始／结束事件。");
            var clips = timeline.Groups.Where(group => group.isEnabled)
                .SelectMany(group => group.tracks)
                .Where(track => track.isEnabled && !track.isMuted && track.CanPlay)
                .SelectMany(track => track.clips)
                .Where(clip => clip != null && clip.isEnabled).ToArray();
            foreach (var clip in clips)
                if (clip is not Clip && clip is not MotionFilterClip && clip is not RotationClip && clip is not RouteWindowClip &&
                    clip is not VFXClip && clip is not OutlineClip && clip is not ATEditor.AudioClip &&
                    !(includeCombat ? clip is HitClip : clip is BuffClip))
                    throw Error(action, $"尚未支持片段 {clip.GetType().Name}（{clip.clipId}）。");
            return clips;
        }

        internal static T RequireSingle<T>(AS.ActionConfigAsset action, IEnumerable<ClipBase> clips, string label) where T : ClipBase
        {
            var matching = clips.OfType<T>().ToArray();
            if (matching.Length != 1) throw Error(action, $"需要一个启用的{label}片段，找到 {matching.Length} 个。");
            return matching[0];
        }

        private static void ValidateAnimation(AS.ActionConfigAsset action, Clip clip)
        {
            if (clip.animationClip == null || GuidOf(clip.animationClip) == "" || clip.animationClip.length <= 0f)
                throw Error(action, $"主动画引用缺失（{clip.clipId}）。");
            if (clip.overrideMask != null || (int)clip.layer != 0 || ToMicroseconds(clip.StartTime) != 0 ||
                clip.playbackSpeed != 1f || ToMicroseconds(clip.GetResolvedAnimStartOffsetSeconds()) != 0 ||
                Math.Abs(ToMicroseconds(clip.EndTime) - ToMicroseconds(action.Timeline.Duration)) > 1)
                throw Error(action, $"当前版本只支持单层、零起点、原速且覆盖整段的主动画（{clip.clipId}）。");
        }

        private static bool SupportsRotation(RotationClip clip, float duration) =>
            clip.referenceDirection == RotationReference.InputWithCamera &&
            clip.rotationMode == RotationMode.Interpolated && clip.updateFrequency == UpdateFrequency.Continuous &&
            clip.localRotationOffset == Vector3.zero && ToMicroseconds(clip.StartTime) >= 0 &&
            ToMicroseconds(clip.EndTime) > ToMicroseconds(clip.StartTime) &&
            ToMicroseconds(clip.EndTime) <= ToMicroseconds(duration);

        private static bool SupportsEntryRotation(RotationClip clip, float duration) =>
            clip.referenceDirection == RotationReference.InputWithCamera &&
            clip.rotationMode == RotationMode.Immediate && clip.updateFrequency == UpdateFrequency.OnceAtEnter &&
            clip.localRotationOffset == Vector3.zero && ToMicroseconds(clip.StartTime) == 0 &&
            clip.EndTime > 0f && ToMicroseconds(clip.EndTime) <= ToMicroseconds(duration);

        private static WorldActionExportInterval[] ReadPerfectEvadeWindows(AS.ActionConfigAsset action,
            IEnumerable<BuffClip> clips, cfg.ZZZ.TbBuff buffs)
        {
            var windows = new List<WorldActionExportInterval>();
            var immunity = new List<WorldActionExportInterval>();
            foreach (var clip in clips)
            {
                int start = ToMicroseconds(clip.StartTime), end = ToMicroseconds(clip.EndTime);
                var config = BuffConfigAsset.Find(clip.buffId);
                var buff = config ? buffs?.GetOrDefault(config.logicBuffId) : null;
                if (clip.lifetimeMode != BuffClipLifetimeMode.ManageByClip || buff?.Effects == null ||
                    buff.LifetimeType != cfg.ZZZ.BuffLifetimeType.ManualDriven || buff.Effects.Count != 1 ||
                    (buff.Effects[0].EffectType != cfg.ZZZ.BuffEffectType.PerfectEvade &&
                     buff.Effects[0].EffectType != cfg.ZZZ.BuffEffectType.Invincible) ||
                    start < 0 || end <= start || end > ToMicroseconds(action.Timeline.Duration))
                    throw Error(action, $"尚未支持 Buff {clip.buffId} 的效果、生命周期或区间（{clip.clipId}）。");

                var list = buff.Effects[0].EffectType == cfg.ZZZ.BuffEffectType.Invincible ? immunity : windows;
                list.Add(new WorldActionExportInterval { startUs = start, endUs = end });
            }

            return windows.SelectMany(window => immunity.Select(range => new WorldActionExportInterval
            {
                startUs = System.Math.Max(range.startUs, window.startUs),
                endUs = System.Math.Min(range.endUs, window.endUs)
            })).Where(window => window.startUs < window.endUs).OrderBy(window => window.startUs).ToArray();
        }

        private static float ResolveTurnSpeed(GameObject prefab)
        {
            // 正式 RoleEntity 在未配置组件时创建 MovementComponent。该默认值与 A01 记录一致。
            var movement = prefab.GetComponent<MovementComponent>();
            return movement != null ? movement.TurnSpeed : 15f;
        }

        internal static WorldActionExportWindow[] ReadWindows(AS.ActionConfigAsset action, IEnumerable<RouteWindowClip> clips,
            bool includeBuffer = false)
        {
            var windows = new List<WorldActionExportWindow>();
            foreach (var clip in clips)
            {
                var window = clip.routewindow;
                if (window is not (ExecuteRouteWindow or AutoRouteWindow) &&
                    !(includeBuffer && window is BufferRouteWindow)) continue;
                int start = ToMicroseconds(clip.StartTime), end = ToMicroseconds(clip.EndTime);
                if (!window.IsValid || start < 0 || end <= start || end > ToMicroseconds(action.Timeline.Duration))
                    throw Error(action, $"路由窗口 {window.Tag} 无效（{clip.clipId}）。");
                windows.Add(new WorldActionExportWindow
                {
                    tag = window.Tag, startUs = start, endUs = end,
                    automatic = window is AutoRouteWindow, buffered = window is BufferRouteWindow
                });
            }
            return windows.OrderBy(window => window.startUs).ThenBy(window => window.tag, StringComparer.Ordinal).ToArray();
        }

        internal static WorldActionExportWindow[] SelectPublishedWindows(WorldActionExportWindow[] windows,
            WorldActionExportRoute[] routes) => windows.Where(window => (!window.automatic && !window.buffered) ||
                routes.Any(route => route.window == window.tag &&
                    route.trigger == (window.buffered ? "lightAttackBuffered" : "automatic"))).ToArray();

        internal static WorldActionExportRoute[] ReadRoutes(AS.ActionConfigAsset action, WorldActionExportProfile profile,
            HashSet<AS.ActionConfigAsset> allowed, WorldActionExportWindow[] windows, HashSet<Object> sources,
            AS.InputDefinition lightAttack = null)
        {
            if (action.InheritMode != AS.RouteInheritMode.None)
                throw Error(action, "发布数据需要按前置动作展开继承路由，当前格式仅支持自身和共享路由。");

            var effectiveRoutes = new List<AS.ActionRoute>();
            action.CollectEffectiveRoutes(effectiveRoutes);
            var exported = new List<WorldActionExportRoute>();
            for (int order = 0; order < effectiveRoutes.Count; order++)
            {
                var route = effectiveRoutes[order];
                var target = route?.GetActionTarget()?.Action;
                if (target == null || !allowed.Contains(target)) continue;
                if (route.Trigger is AS.SystemEventTrigger signal && profile.ExcludedEvents.Contains(signal.EventType))
                {
                    sources.Add(signal.EventType);
                    continue;
                }

                bool isLocal = action.Routes?.Contains(route) == true;
                var owner = isLocal ? (Object)action : action.RouteSets.First(set => set != null && set.Routes?.Contains(route) == true);
                var ownerRoutes = isLocal ? action.Routes : ((AS.ActionRouteSetAsset)owner).Routes;
                string location = $"{AssetDatabase.GetAssetPath(owner)} 路由[{ownerRoutes.IndexOf(route)}]";
                // 共用路由可以服务于多条时间轴；当前时间轴没有对应窗口时该路由不可达。
                if (!isLocal && route.Trigger?.RequiredWindow is { IsValid: true } requirement &&
                    !MatchesPublishedWindow(requirement, windows))
                    continue;
                var item = CompileRoute(action, route, target, order, profile, lightAttack, windows, location);
                item.sourceGuid = GuidOf(owner);
                sources.Add(owner);
                exported.Add(item);
            }

            return exported.ToArray();
        }

        private static WorldActionExportRoute CompileRoute(AS.ActionConfigAsset action, AS.ActionRoute route,
            AS.ActionConfigAsset target, int order, WorldActionExportProfile profile, AS.InputDefinition lightAttack,
            WorldActionExportWindow[] windows, string location)
        {
            if (route.Targets.Count != 1 || route.ArbitrationTiming != AS.RouteArbitrationTiming.Deferred ||
                route.CommitOperations.Count > 1 ||
                (route.CommitOperations.Count == 1 && route.CommitOperations[0] is not SkillCostOperation))
                throw Error(action, $"{location} 的目标、裁决时机或提交操作尚未支持。");

            var window = route.Trigger?.RequiredWindow;
            bool automatic = route.Trigger is AS.AutoTransitionTrigger;
            bool buffered = window is BufferRouteWindow;
            if ((automatic ? window is not AutoRouteWindow : window is not (ExecuteRouteWindow or BufferRouteWindow)) ||
                !MatchesPublishedWindow(window, windows))
                throw Error(action, $"{location} 未找到匹配类型与标签的时间轴窗口。");

            bool shortMove = route.ExtraConditions.Count == 1 &&
                IsShortMoveCondition(route.ExtraConditions[0]);
            var turnAround = route.ExtraConditions.Count == 1 ? route.ExtraConditions[0] as MoveTurnAroundCondition : null;
            if (!shortMove && turnAround == null && route.ExtraConditions.Count != 0)
                throw Error(action, $"{location} 的附加条件尚未支持。");

            var result = new WorldActionExportRoute
            {
                order = order,
                priority = route.Priority,
                window = window.Tag,
                targetActionId = target.ID
            };
            if (buffered)
            {
                if (lightAttack == null || route.Trigger is not AS.IntentCommandTrigger bufferedInput ||
                    bufferedInput.RequiredInput != lightAttack || bufferedInput.RequiredPhase != AS.InputPhase.Started ||
                    bufferedInput.InputConditions.Count != 0 || route.ExtraConditions.Count != 0)
                    throw Error(action, $"{location} 的缓冲窗口只支持无附加条件的普攻开始指令。");
                result.trigger = "lightAttackBuffered";
                return result;
            }

            if (turnAround != null)
            {
                if (route.Trigger is not AS.IntentCommandTrigger turn || turn.RequiredInput != profile.Move ||
                    turn.RequiredPhase != AS.InputPhase.Started || turn.InputConditions.Count != 0 ||
                    !(turnAround.MinAngle >= 60f && turnAround.MinAngle <= 180f))
                    throw Error(action, $"{location} 的反向条件需要直接绑定移动开始指令和有效夹角。");
                result.trigger = "moveTurnAround";
                result.requiresPressed = true;
                result.turnAroundAngle = turnAround.MinAngle;
                result.requiresRawInput = turnAround.RequireRawInput;
                result.requiresResidualInput = turnAround.RequireResidualInput;
                return result;
            }

            if (route.Trigger is AS.SystemEventTrigger signal && signal.EventType != null && signal.InputConditions.Count == 0)
            {
                if (signal.EventType == profile.LostRawMove) result.trigger = "lostRawMove";
                else if (signal.EventType == profile.LostMove) result.trigger = "lostMove";
                if (result.trigger != null)
                {
                    result.requiresShortActionTime = shortMove;
                    return result;
                }
            }

            if (!shortMove && route.Trigger is AS.AutoTransitionTrigger auto && target != action &&
                auto.Timing == AS.RouteSingleModifierCheckTiming.EveryFrameInWindow)
            {
                bool requiresMove = RequiresMoveHeld(auto.InputConditions, profile.Move);
                if (requiresMove || auto.InputConditions.Count == 0)
                {
                    result.trigger = "automatic";
                    result.requiresPressed = requiresMove;
                    return result;
                }
            }

            if (!shortMove && route.Trigger is AS.IntentCommandTrigger input)
            {
                if (input.RequiredInput == profile.Move)
                {
                    bool requiresMove = RequiresMoveHeld(input.InputConditions, profile.Move);
                    if (input.RequiredPhase == AS.InputPhase.Started && (requiresMove || input.InputConditions.Count == 0))
                        result.trigger = "moveStarted";
                    else if (input.RequiredPhase == AS.InputPhase.Performed && (requiresMove || input.InputConditions.Count == 0))
                        result.trigger = "movePerformed";
                    else if (input.RequiredPhase == AS.InputPhase.Held && target != action)
                    {
                        bool requiresEvadeReleased = profile.Evade != null &&
                            ChecksPhysicalHeld(input.InputConditions, profile.Evade, expected: false);
                        if (requiresMove || requiresEvadeReleased)
                        {
                            result.trigger = "moveHeld";
                            result.requiresEvadeReleased = requiresEvadeReleased;
                        }
                        else if (input.InputConditions.Count == 0)
                            result.trigger = "moveHoldPerformed";
                    }

                    if (result.trigger != null)
                    {
                        result.requiresPressed = true;
                        return result;
                    }
                }
                if (profile.Evade != null && input.RequiredInput == profile.Evade && input.RequiredPhase == AS.InputPhase.Started)
                {
                    bool requiresMove = RequiresMoveHeld(input.InputConditions, profile.Move);
                    if (requiresMove || input.InputConditions.Count == 0)
                    {
                        result.trigger = "evadeStarted";
                        result.requiresPressed = requiresMove;
                        return result;
                    }
                }
                if (lightAttack != null && input.RequiredInput == lightAttack &&
                    input.RequiredPhase == AS.InputPhase.Started && input.InputConditions.Count == 0)
                {
                    result.trigger = "lightAttackStarted";
                    return result;
                }
            }

            throw Error(action, $"{location} 的输入、事件或条件尚未支持。");
        }

        private static bool MatchesPublishedWindow(RouteWindow window, WorldActionExportWindow[] windows) =>
            windows.Any(candidate => candidate.tag == window.Tag &&
                candidate.automatic == (window is AutoRouteWindow) &&
                candidate.buffered == (window is BufferRouteWindow));

        private static bool IsShortMoveCondition(AS.IRouteCondition condition)
        {
            while (condition is RouteConditionGroup group && !group.Inverse && group.Conditions.Count == 1)
                condition = group.Conditions[0];
            return condition is ShortMoveInputCondition;
        }

        private static bool RequiresMoveHeld(IReadOnlyList<AS.RouteModifierCheck> conditions, AS.InputDefinition move) =>
            ChecksPhysicalHeld(conditions, move, expected: true);

        private static bool ChecksPhysicalHeld(IReadOnlyList<AS.RouteModifierCheck> conditions, AS.InputDefinition input,
            bool expected) => conditions.Count == 1 && conditions[0].InputCondition is InputHeldCondition held &&
            held.Input == input && (held.ExpectedHeld != conditions[0].Inverse) == expected;

        internal static AS.ActionConfigAsset ReadCompletion(AS.ActionConfigAsset action, AS.ActionConfigAsset root,
            HashSet<AS.ActionConfigAsset> allowed)
        {
            if (action.Timeline.isLoop)
            {
                var earlyExit = action.CompleteMode == AS.ActionCompleteMode.TransitToAction && action.CompleteAction != null
                    ? action.GetTransition(action.CompleteAction) : null;
                if (earlyExit?.HasEndTime == true)
                    throw Error(action, "当前版本不支持带提前完成过渡的循环动作。");
                return null;
            }
            if (action.CompleteMode == AS.ActionCompleteMode.Stay) return null;
            var target = action.CompleteMode == AS.ActionCompleteMode.TransitToAction && action.CompleteAction != null
                ? action.CompleteAction : root;
            if (target == null || (target == action && target != root) || !allowed.Contains(target))
                throw Error(action, "完成流转目标缺失、越界或为非根动作的自切。");
            return target;
        }

        internal static WorldActionExportTransition ReadTransition(AS.ActionConfigAsset source, AS.ActionConfigAsset target,
            WorldActionExportEntry entry, Clip sourceClip, Clip targetClip, WorldActionMotionSampler sampler, Clip recovery = null)
        {
            var overrideValue = source.GetTransition(target);
            float blend = overrideValue != null && overrideValue.BlendDuration >= 0f
                ? overrideValue.BlendDuration : targetClip.BlendInDuration;
            float start = overrideValue != null && overrideValue.HasStartTime ? overrideValue.StartTime : 0f;
            int exit = entry.completeActionId == target.ID && overrideValue != null && overrideValue.HasEndTime
                ? ToMicroseconds(overrideValue.EndTime) : -1;
            int blendUs = ToMicroseconds(blend), entryUs = ToMicroseconds(start);
            if (blendUs < 0 || entryUs < 0 || entryUs >= ToMicroseconds(target.Timeline.Duration) ||
                (exit != -1 && (exit <= 0 || exit > entry.durationUs)))
                throw Error(source, $"过渡到 {target.name} 的时间参数无效。");

            var samples = new List<WorldActionTransitionSample>();
            if (blendUs > 0)
            {
                int limit = exit > 0 ? exit : entry.durationUs;
                int sourceStartUs = ToMicroseconds(sourceClip.StartTime);
                int recoveryStartUs = recovery != null ? ToMicroseconds(recovery.StartTime) : 0;
                for (int i = 0; ; i++)
                {
                    int phase = Math.Min(limit, ToMicroseconds(i / (float)WorldActionMotionSampler.SampleRate));
                    bool inRecovery = recovery != null && phase >= recoveryStartUs;
                    var activeClip = inRecovery ? recovery : sourceClip;
                    float sourceTime = (phase - (inRecovery ? recoveryStartUs : sourceStartUs)) / 1_000_000f;
                    samples.Add(new WorldActionTransitionSample
                    {
                        sourcePhaseUs = phase,
                        motion = sampler.SampleTransition(activeClip, sourceTime, targetClip, start, blend)
                    });
                    if (phase == limit) break;
                }
            }

            return new WorldActionExportTransition
            {
                targetActionId = target.ID, blendUs = blendUs, entryUs = entryUs,
                completionExitUs = exit, samples = samples.ToArray()
            };
        }

        internal static void ValidateSkill(AS.ActionConfigAsset action, cfg.ZZZ.TbSkill skills)
        {
            var skill = skills.GetOrDefault(action.ID);
            if (skill?.Condition == null || skill.Cost == null || skill.Condition.Count != 0 || skill.Cost.Count != 0)
                throw Error(action, "技能表缺失，或包含需由服务端执行的条件与消耗。");
        }

        internal static int ToMicroseconds(float seconds)
        {
            if (float.IsInfinity(seconds) || float.IsNaN(seconds))
                throw new InvalidOperationException("时间轴或过渡包含无效时间。");
            return checked((int)Math.Round((double)seconds * 1_000_000));
        }

        internal static string GuidOf(Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
        internal static InvalidOperationException Error(AS.ActionConfigAsset action, string reason) =>
            new InvalidOperationException($"{action.name}（{action.ID}）· {action.Timeline?.name}：{reason}");

        internal static byte[] Serialize(object value, bool prettyPrint = true) => Utf8.GetBytes(JsonUtility.ToJson(value, prettyPrint) + "\n");

        internal static void ValidateDataVersion(int version)
        {
            if (version != SchemaVersion)
                throw new InvalidOperationException($"不支持联机动作数据版本 {version}，当前为 {SchemaVersion}。");
        }

        internal static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
