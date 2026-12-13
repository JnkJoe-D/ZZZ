using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ATEditor;
using Game.App;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration.Role;
using SimpleJSON;
using UnityEditor;
using UnityEngine;
using AS = global::ActionSystem;
using Clip = ATEditor.AnimationClip;
using static Game.Editor.Online.WorldGraphValue;

namespace Game.Editor.Online
{
    public static class WorldActionGraphExporter
    {
        private const string SettingsPath = "Assets/Content/Unity/Serializations/ScriptableObjects/Common/OnlinePartySettings.asset";
        private const string GraphPath = "Assets/Configs/Online/ActionWorld/world-action-graph.json";

        [MenuItem("Tools/Online/Publish Party Action Graph")]
        public static void Publish()
        {
            var settings = AssetDatabase.LoadAssetAtPath<OnlinePartySettings>(SettingsPath);
            if (settings == null || settings.Team == null || settings.ActionSystem?.DefaultInputBindings == null)
                throw new InvalidDataException("联机发布配置缺少正式队伍或输入绑定。");
            var values = new WorldGraphValue();
            var bindings = settings.ActionSystem.DefaultInputBindings;
            foreach (var item in bindings.Bindings) values.Reference(item.Definition);
            foreach (var item in bindings.Events) values.Reference(item.Definition);
            var team = settings.Team.BuildRuntimeMembers();
            var characters = settings.Characters.ToDictionary(e => e.Role);
            if (characters.Values.Select(e => e.CharacterDefinitionId).Distinct().Count() != characters.Count)
                throw new InvalidDataException("角色网络定义 ID 重复。");
            var roles = new JSONArray();
            var registrations = new Dictionary<OnlinePartySettings.CharacterEntry, OnlinePartySettings.ActionEntry[]>();
            foreach (RoleConfigAsset role in team)
            {
                var entry = characters[role];
                var root = role.Prefab.GetComponent<ActionRoleEntity>().RootAction;
                string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(root))?.Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(folder)) throw new InvalidDataException($"角色 {role.name} 缺少动作目录。");
                var actions = AssetDatabase.FindAssets("t:ActionConfigAsset", new[] { folder })
                    .OrderBy(g => g, StringComparer.Ordinal).Select(g => new OnlinePartySettings.ActionEntry
                    {
                        AssetGuid = g, Asset = AssetDatabase.LoadAssetAtPath<AS.ActionConfigAsset>(AssetDatabase.GUIDToAssetPath(g))
                    }).ToArray();
                registrations.Add(entry, actions);
                if (!actions.Any(a => a.Asset == root)) throw new InvalidDataException($"未收集到根动作 {root}。");
                if (entry.QuickAidAction != null && !actions.Any(a => a.Asset == entry.QuickAidAction))
                    throw new InvalidDataException($"角色 {role.name} 的快速支援动作不在该角色的动作目录。");
                var body = role.Prefab.GetComponent<CharacterController>();
                using var sampler = new WorldActionMotionSampler(role.Prefab);
                roles.Add(new JSONObject
                {
                    ["characterDefinitionId"] = entry.CharacterDefinitionId, ["roleId"] = role.ID,
                    ["characterRadius"] = body != null ? body.radius + body.skinWidth : .5f,
                    ["quickAidActionGuid"] = values.Reference(entry.QuickAidAction),
                    ["rootActionGuid"] = values.Reference(root), ["inputConfig"] = values.Write(role.InputConfig),
                    ["evadeConfig"] = values.Write(role.EvadeConfig), ["assistConfig"] = values.Write(role.AssistConfig),
                    ["hitReactions"] = values.Write(role.hitReactionConfig?.reactionEntries),
                    ["baseStats"] = Stats("base", role.ID), ["energyStats"] = Stats("energy", role.ID),
                    ["specialStats"] = Stats("special", role.ID), ["actions"] = Array(actions, a => Action(a.Asset, values, sampler))
                });
            }
            var enemy = ExportEnemy(settings.Enemy, values, out var enemyActions);
            var arena = settings.Arena;
            if (!float.IsFinite(arena.xMin) || !float.IsFinite(arena.yMin) || !float.IsFinite(arena.xMax) ||
                !float.IsFinite(arena.yMax) || arena.width <= 2f || arena.height <= 2f || !arena.Contains(Vector2.zero))
                throw new InvalidDataException("联机场地边界无效，必须包含原点并留出角色体积。");
            var effects = AssetDatabase.LoadAssetAtPath<HitEffectCatalog>(HitEffectCatalog.AssetPath).BuildIndex();
            foreach (var asset in effects.Values)
            foreach (var effect in asset.Effects)
                if ((effect.TriggerPolicy == cfg.ZZZ.EffectTriggerPolicy.OncePerAction ||
                     effect.TriggerPolicy == cfg.ZZZ.EffectTriggerPolicy.OncePerStrike) &&
                    (effect.EffectType != cfg.ZZZ.HitEffectType.ModifyAttribute || effect.EffectTarget != cfg.ZZZ.EffectTarget.Attacker))
                    throw new InvalidDataException($"命中效果 {asset.Id} 的施放或逐击收益只能用于攻击者属性。");
            var graph = new JSONObject
            {
                ["schemaVersion"] = 3, ["sampleRate"] = WorldActionMotionSampler.SampleRate,
                ["quickAidWindowUs"] = Mathf.RoundToInt(settings.QuickAidWindowSeconds * 1_000_000f),
                ["teamSlots"] = Array(team.Cast<RoleConfigAsset>(), role => characters[role].CharacterDefinitionId),
                ["initialSlotIndex"] = settings.Team.InitialSlotIndex, ["switchInOffsets"] = values.Write(settings.Team.SwitchInOffset),
                ["arena"] = new JSONObject
                { ["minX"] = arena.xMin, ["minZ"] = arena.yMin, ["maxX"] = arena.xMax, ["maxZ"] = arena.yMax },
                ["target"] = enemy == null ? values.Write(settings.Target) : JSONNull.CreateOrGet(), ["lockConfig"] = values.Write(settings.Team.TargetLockerConfig),
                ["roles"] = roles, ["skills"] = Table("skill"), ["buffs"] = Table("buff"),
                ["hitEffects"] = Array(effects.Values.OrderBy(e => e.Id), e => new JSONObject
                {
                    ["id"] = e.Id, ["effects"] = values.Write(e.Effects)
                }),
                ["symbols"] = Array(values.Symbols, s =>
                {
                    var obj = new JSONObject { ["guid"] = s.Key, ["name"] = s.Value.name, ["type"] = s.Value.GetType().Name };
                    if (s.Value is AS.InputDefinition input) obj["valueKind"] = (int)input.ValueKind;
                    return obj;
                })
            };
            if (enemy != null) graph["enemy"] = enemy;
            var bytes = new UTF8Encoding(false).GetBytes(graph.ToString() + "\n");
            File.WriteAllBytes(GraphPath, bytes);
            AssetDatabase.ImportAsset(GraphPath, ImportAssetOptions.ForceSynchronousImport);
            foreach (var pair in registrations) pair.Key.Actions = pair.Value;
            if (settings.Enemy?.Config != null) settings.Enemy.Actions = enemyActions;
            settings.Catalog = AssetDatabase.LoadAssetAtPath<TextAsset>(GraphPath);
            settings.Semantics = values.Symbols.Select(pair => new OnlinePartySettings.SemanticEntry
                { AssetGuid = pair.Key, Asset = pair.Value }).ToArray();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            Debug.Log($"[联机动作发布] {roles.Count} 个角色、{registrations.Values.Sum(a => a.Length)} 个角色动作、{enemyActions?.Length ?? 0} 个敌人动作，SHA256 {WorldActionExporter.Hash(bytes)}。");
        }

        private static JSONObject ExportEnemy(OnlinePartySettings.EnemyEntry entry, WorldGraphValue values,
            out OnlinePartySettings.ActionEntry[] actions)
        {
            actions = null;
            if (entry?.Config == null) return null;
            var config = entry.Config;
            var root = config.Prefab.GetComponent<Game.GamePlay.ActionSystemIntegration.Monster.ActionMonsterEntity>().RootAction;
            var nodes = config.BehaviorTree.nodes;
            var sequence = nodes.OfType<MonsterAttackSequenceData>().Single();
            var approach = nodes.OfType<MonsterApproachData>().Single();
            var strafe = nodes.OfType<MonsterCoolingStrafeData>().Single();
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(root)).Replace('\\', '/');
            actions = AssetDatabase.FindAssets("t:ActionConfigAsset", new[] { folder })
                .OrderBy(id => id, StringComparer.Ordinal).Select(id => new OnlinePartySettings.ActionEntry
                {
                    AssetGuid = id,
                    Asset = AssetDatabase.LoadAssetAtPath<AS.ActionConfigAsset>(AssetDatabase.GUIDToAssetPath(id))
                }).ToArray();
            var known = new HashSet<AS.ActionConfigAsset>(actions.Select(a => a.Asset));
            if (!known.Contains(root) || config.GetExternalActionConfigs().Any(a => !known.Contains(a)))
                throw new InvalidDataException($"敌人 {config.name} 引用了未登记的动作。");
            // 旧 Prefab 的根来自原模型。仅发布同源纯美术模型供远端使用。
            if (entry.Model == null)
            {
                var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(config.Prefab);
                if (source == null || source == config.Prefab)
                    throw new InvalidDataException($"敌人 {config.name} 缺少联机模型。");
                entry.Model = source;
            }
            var body = config.Prefab.GetComponent<CharacterController>();
            using var sampler = new WorldActionMotionSampler(config.Prefab);
            return new JSONObject
            {
                ["id"] = config.ID, ["spawn"] = values.Write(entry.Spawn), ["hp"] = entry.Health,
                ["attack"] = entry.Attack, ["defense"] = entry.Defense, ["maxDaze"] = entry.MaxDaze,
                ["respawnSeconds"] = entry.RespawnSeconds, ["radius"] = body != null ? body.radius : .5f,
                ["halfHeight"] = body != null ? body.height * .5f : .9f,
                ["baseStats"] = new JSONObject { ["def_base"] = entry.Defense },
                ["specialStats"] = new JSONObject { ["baseResilience"] = entry.Resilience },
                ["hitReactions"] = values.Write(config.hitReactionConfig?.reactionEntries),
                ["sensor"] = values.Write(config.SensorConfig),
                ["locomotion"] = new JSONObject
                {
                    ["runStart"] = values.Reference(config.locomotionConfig.RunStart),
                    ["runLoop"] = values.Reference(config.locomotionConfig.RunLoop),
                    ["runEnd"] = values.Reference(config.locomotionConfig.RunEnd),
                    ["walk"] = values.Reference(config.locomotionConfig.WalkF),
                    ["strafe"] = values.Reference(config.locomotionConfig.WalkR),
                    ["runThreshold"] = config.locomotionConfig.runThresholdRadius
                },
                ["stun"] = new JSONObject
                {
                    ["start"] = values.Reference(config.stunConfig.StunStart),
                    ["loop"] = values.Reference(config.stunConfig.StunLoop),
                    ["end"] = values.Reference(config.stunConfig.StunEnd),
                    ["seconds"] = config.stunConfig.DefaultStunDuration
                },
                ["root"] = values.Reference(root),
                ["attackInterval"] = sequence.attackInterval, ["approachTimeout"] = approach.timeout,
                ["strafeDuration"] = strafe.strafeDuration, ["strafeRange"] = strafe.targetDistance,
                ["attacks"] = Array(sequence.sequence, x => new JSONObject
                { ["action"] = values.Reference(x.action), ["range"] = x.effectiveRange }),
                ["actions"] = Array(actions, x => Action(x.Asset, values, sampler))
            };
        }

        private static JSONNode Table(string table) =>
            JSON.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/Configs/zzz_tb{table}.json").text);

        private static JSONNode Stats(string table, int roleId) =>
            Table("character" + table).Children.Single(row => row["characterId"].AsInt == roleId);

        private static JSONNode Action(AS.ActionConfigAsset action, WorldGraphValue values, WorldActionMotionSampler sampler)
        {
            var timeline = action.Timeline;
            if (timeline == null) throw new InvalidDataException($"{action.name} 缺少时间轴。");
            ATEditor.Editor.TimelineAuthoring.Validate(timeline);
            var clips = timeline.Groups.Where(g => g.isEnabled).SelectMany(g => g.tracks)
                .Where(t => t.isEnabled && !t.isMuted && t.CanPlay).SelectMany(t => t.clips)
                .Where(c => c != null && c.isEnabled).ToArray();
            var routes = new JSONArray();
            void AddRoutes(string owner, List<AS.ActionRoute> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var route = list[i];
                    if (route == null) continue;
                    routes.Add(new JSONObject
                    {
                        ["ownerGuid"] = owner, ["routeKey"] = owner + ":" + i, ["order"] = routes.Count,
                        ["priority"] = route.Priority, ["arbitration"] = (int)route.ArbitrationTiming,
                        ["trigger"] = values.Write(route.Trigger), ["combination"] = (int)route.ExtraConditionCombine,
                        ["conditions"] = values.Write(route.ExtraConditions), ["commits"] = values.Write(route.CommitOperations),
                        ["targets"] = values.Write(route.Targets)
                    });
                }
            }
            AddRoutes(values.Reference(action), action.Routes);
            foreach (var set in action.RouteSets.Where(s => s != null)) AddRoutes(values.Reference(set), set.Routes);
            var bones = clips.OfType<HitClip>().Where(h => h.bindPoint != BindPoint.LogicRoot)
                .Select(h => (Hit: h, Bone: sampler.ResolveBone(h), Samples: new JSONArray())).ToArray();
            var motion = sampler.SampleAuthoredTimeline(clips.OfType<Clip>().OrderBy(c => c.StartTime).ToArray(), timeline.Duration, timeline.isLoop, out var loopMotion, out var entryMotion, time =>
            {
                foreach (var item in bones)
                {
                    if (time < item.Hit.StartTime - 1f / WorldActionMotionSampler.SampleRate ||
                        time > item.Hit.EndTime + 1f / WorldActionMotionSampler.SampleRate) continue;
                    item.Samples.Add(new JSONObject { ["timeUs"] = Us(time), ["position"] = values.Write(sampler.BoneOffset(item.Bone)) });
                }
            });
            var markers = new JSONArray();
            foreach (var c in clips)
            {
                switch (c)
                {
                    case Clip:
                    case CrossFlashClip:
                    case VFXClip:
                    case ATEditor.AudioClip:
                    case CameraControlClip:
                    case CameraTargetClip:
                    case CameraImpluseClip:
                    case CameraAnimationClip:
                    case VisualFadingClip:
                    case VisualOffsetClip:
                    case VisualOffsetRecoverClip:
                    case VisualRotationOffsetClip:
                        continue;
                    case RouteWindowClip:
                    case MotionFilterClip:
                    case RotationClip:
                    case BuffClip:
                    case HitClip:
                    case MovementClip:
                    case PhysicsClip:
                    case AttackWarningClip:
                    case ParryWindowClip:
                    case TimelineSkipClip:
                        markers.Add(new JSONObject
                        {
                            ["type"] = c.GetType().Name, ["clipId"] = c.clipId, ["startUs"] = Us(c.StartTime),
                            ["endUs"] = Us(c.EndTime), ["data"] = values.Write(c)
                        });
                        break;
                    default: throw new InvalidDataException($"{action.name} 的 {c.GetType().Name} 尚未确定联机语义。");
                }
            }
            var definition = new JSONObject
            {
                ["guid"] = values.Reference(action), ["id"] = action.ID, ["name"] = action.name,
                ["timelineGuid"] = values.Reference(timeline), ["durationUs"] = Us(timeline.Duration), ["loop"] = timeline.isLoop,
                ["inheritMode"] = (int)action.InheritMode, ["completeMode"] = (int)action.CompleteMode,
                ["completeGuid"] = values.Reference(action.CompleteAction), ["routes"] = routes,
                ["beforePlayEvents"] = values.Write(timeline.beforePlayEvents), ["onCompleteEvents"] = values.Write(timeline.onCompleteEvents),
                ["transitions"] = Array(action.TransitionTable.Items.Where(t => t?.TargetAction != null), t => new JSONObject
                {
                    ["target"] = values.Reference(t.TargetAction), ["blendUs"] = t.BlendDuration < 0 ? -1 : Us(t.BlendDuration),
                    ["entryUs"] = t.HasStartTime ? Us(t.StartTime) : 0, ["exitUs"] = t.HasEndTime ? Us(t.EndTime) : -1
                }),
                ["clips"] = markers, ["hitAnchors"] = Array(bones, item => new JSONObject
                { ["clipId"] = item.Hit.clipId, ["samples"] = item.Samples }),
                // 只发布进入动作时可能继续贡献根位移的混合时段。
                ["motionBlends"] = Array(clips.OfType<Clip>().OrderBy(c => c.StartTime), c => new JSONObject
                { ["startUs"] = Us(c.StartTime), ["endUs"] = Us(c.EndTime), ["fadeUs"] = Us(c.BlendInDuration) }),
                ["rawMotion"] = WriteMotion(motion)
            };
            if (loopMotion != null) definition["loopMotion"] = WriteMotion(loopMotion);
            if (entryMotion != null && !motion.SequenceEqual(entryMotion)) definition["entryMotion"] = WriteMotion(entryMotion);
            return definition;
        }

        private static JSONArray WriteMotion(WorldActionMotionSample[] samples) => Array(samples, sample => new JSONObject
        {
            ["timeUs"] = sample.timeUs, ["xMicrounits"] = sample.xMicrounits,
            ["zMicrounits"] = sample.zMicrounits, ["yawMilliDegrees"] = sample.yawMilliDegrees
        });

        private static int Us(float seconds) => WorldActionExporter.ToMicroseconds(seconds);
    }
}
