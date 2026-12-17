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
        private const string GraphPath = PartySyncSettings.ClientGraph;

        [MenuItem("Tools/Online/Publish Party Action Graph")]
        public static void Publish() => PublishGraph(null);

        internal static string PublishGraph(Action<byte[], HashSet<string>> onReady, bool preview = false)
        {
            var settings = AssetDatabase.LoadAssetAtPath<OnlinePartySettings>(SettingsPath);
            if (settings == null || settings.Team == null || settings.ActionSystem?.DefaultInputBindings == null)
                throw new InvalidDataException("联机发布配置缺少正式队伍或输入绑定。");
            var values = new WorldGraphValue();
            var bindings = settings.ActionSystem.DefaultInputBindings;
            foreach (var item in bindings.Bindings) values.Reference(item.Definition);
            foreach (var item in bindings.Events) values.Reference(item.Definition);
            var side = settings.Team;
            if (!(side.AssistEntryRadius > 0f) || float.IsInfinity(side.AssistEntryRadius) ||
                !(side.AssistEntryClearance >= 0f) || float.IsInfinity(side.AssistEntryClearance) ||
                side.AssistEntryAngles == null || side.AssistEntryAngles.Count == 0 ||
                side.AssistEntryAngles.Any(a => !(Mathf.Abs(a) > 0f && Mathf.Abs(a) < 180f)))
                throw new InvalidDataException("连携与快速支援须配置正半径、非负间距及介于左右 0 到 180 度之间的侧角。");
            var team = settings.Team.BuildRuntimeMembers();
            var characters = settings.Characters.ToDictionary(e => e.Role);
            if (characters.Values.Select(e => e.CharacterDefinitionId).Distinct().Count() != characters.Count)
                throw new InvalidDataException("角色网络定义 ID 重复。");
            var roles = new JSONArray();
            var registrations = new Dictionary<OnlinePartySettings.CharacterEntry, OnlinePartySettings.ActionEntry[]>();
            var turns = new Dictionary<OnlinePartySettings.CharacterEntry, Vector2[]>();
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
                if (!float.IsFinite(entry.AnomalyMastery) || !float.IsFinite(entry.AnomalyProficiency) ||
                    entry.AnomalyMastery < 0 || entry.AnomalyProficiency < 0)
                    throw new InvalidDataException($"角色 {role.name} 的异常掌控或精通无效。");
                foreach (var parry in new[] { role.AssistConfig?.ParryLight, role.AssistConfig?.ParryHeavy })
                    if (parry != null && (!float.IsFinite(parry.HitStopDuration) || parry.HitStopDuration < 0 ||
                        parry.HitStopDuration * 1e6 > int.MaxValue || !float.IsFinite(parry.HitStopScale) ||
                        parry.HitStopScale < 0 || parry.HitStopScale > 1))
                        throw new InvalidDataException($"角色 {role.name} 的招架顿帧时长或倍率无效。");
                var roleData = new JSONObject
                {
                    ["characterDefinitionId"] = entry.CharacterDefinitionId, ["roleId"] = role.ID,
                    ["anomalyMastery"] = entry.AnomalyMastery, ["anomalyProficiency"] = entry.AnomalyProficiency,
                    ["characterRadius"] = body != null ? body.radius + body.skinWidth : .5f,
                    ["quickAidActionGuid"] = values.Reference(entry.QuickAidAction),
                    ["rootActionGuid"] = values.Reference(root), ["inputConfig"] = values.Write(role.InputConfig),
                    ["evadeConfig"] = values.Write(role.EvadeConfig), ["assistConfig"] = values.Write(role.AssistConfig),
                    ["hitReactions"] = values.Write(role.hitReactionConfig?.reactionEntries),
                    ["baseStats"] = Stats("base", role.ID), ["energyStats"] = Stats("energy", role.ID),
                    ["specialStats"] = Stats("special", role.ID), ["actions"] = Array(actions, a => Action(a.Asset, values, sampler))
                };
                if (entry.ChainAttackAction != null)
                {
                    var chain = entry.ChainAttackAction;
                    if (chain == root || chain == entry.QuickAidAction || !actions.Any(a => a.Asset == chain) ||
                        chain.Timeline == null || chain.Timeline.isLoop)
                        throw new InvalidDataException($"角色 {role.name} 的连携技须使用本角色独立的非循环动作。");
                    roleData["chainAttackActionGuid"] = values.Reference(chain);
                    var samples = roleData["actions"].Children.Single(a => a["guid"].Value == values.Reference(chain))["rawMotion"];
                    var curve = samples.Children.Select(s => new Vector2(s["timeUs"].AsInt / 1000000f,
                        s["yawMilliDegrees"].AsInt / 1000f)).ToArray();
                    if (curve.Any(p => Mathf.Abs(p.y) > .001f)) turns.Add(entry, curve);
                }
                roles.Add(roleData);
            }
            var enemy = ExportEnemy(settings.Enemy, values, out var enemyActions);
            var arena = settings.Arena;
            if (!float.IsFinite(arena.xMin) || !float.IsFinite(arena.yMin) || !float.IsFinite(arena.xMax) ||
                !float.IsFinite(arena.yMax) || arena.width <= 2f || arena.height <= 2f || !arena.Contains(Vector2.zero))
                throw new InvalidDataException("联机场地边界无效，必须包含原点并留出角色体积。");
            var effects = AssetDatabase.LoadAssetAtPath<HitEffectCatalog>(HitEffectCatalog.AssetPath).BuildIndex();
            foreach (var asset in effects.Values)
            {
                int damageCount = 0;
                foreach (var effect in asset.Effects)
                {
                    if (effect.EffectType == cfg.ZZZ.HitEffectType.Damage && effect.EffectTarget == cfg.ZZZ.EffectTarget.Victim &&
                        (++damageCount > 1 || !float.IsFinite(effect.AnomalyBuildup) || effect.AnomalyBuildup < 0 ||
                         (effect.AnomalyBuildup > 0 && effect.DamageElement is not (cfg.ZZZ.ElementType.Ice or cfg.ZZZ.ElementType.Electric)) ||
                         !Enum.IsDefined(typeof(cfg.ZZZ.ElementType), effect.DamageElement) ||
                         !float.IsFinite(effect.Value) || effect.Value < 0 || !float.IsFinite(effect.DamageBonus) || effect.DamageBonus < -1))
                        throw new InvalidDataException($"命中效果 {asset.Id} 的直伤数量、倍率或属性无效。");
                    if ((effect.TriggerPolicy == cfg.ZZZ.EffectTriggerPolicy.OncePerAction ||
                         effect.TriggerPolicy == cfg.ZZZ.EffectTriggerPolicy.OncePerStrike) &&
                        (effect.EffectType != cfg.ZZZ.HitEffectType.ModifyAttribute || effect.EffectTarget != cfg.ZZZ.EffectTarget.Attacker))
                        throw new InvalidDataException($"命中效果 {asset.Id} 的施放或逐击收益只能用于攻击者属性。");
                }
                if (asset.Effects.Any(e => e.EffectTarget == cfg.ZZZ.EffectTarget.Victim &&
                    e.HitReaction == cfg.ZZZ.HitReactionType.Heavy) &&
                    asset.Effects.Any(e => e.EffectTarget == cfg.ZZZ.EffectTarget.Victim &&
                    (e.EffectType == cfg.ZZZ.HitEffectType.Damage
                        ? e.HitReaction != cfg.ZZZ.HitReactionType.Heavy
                        : e.HitReaction != cfg.ZZZ.HitReactionType.None || e.InterruptLevel > 0)))
                    throw new InvalidDataException($"命中效果 {asset.Id} 请仅在受击方直伤条目设置 Heavy 和打断力，避免其他条目覆盖反馈。");
            }
            var logicBuffs = Table("buff");
            var logicIds = new HashSet<int>(logicBuffs.Children.Select(item => item["id"].AsInt));
            var configs = Resources.LoadAll<BuffConfigAsset>(BuffConfigAsset.Folder).OrderBy(b => b.configId).ToArray();
            var configIds = new HashSet<int>();
            foreach (var config in configs)
                if (config.configId <= 0 || !configIds.Add(config.configId) || !logicIds.Contains(config.logicBuffId))
                    throw new InvalidDataException($"完整 Buff {config.name} 的 ID 无效、重复或缺少底层定义 {config.logicBuffId}。");
            var graph = new JSONObject
            {
                ["schemaVersion"] = 4, ["sampleRate"] = WorldActionMotionSampler.SampleRate,
                ["quickAidWindowUs"] = Mathf.RoundToInt(settings.QuickAidWindowSeconds * 1_000_000f),
                ["teamSlots"] = Array(team.Cast<RoleConfigAsset>(), role => characters[role].CharacterDefinitionId),
                ["initialSlotIndex"] = settings.Team.InitialSlotIndex, ["switchInOffsets"] = values.Write(settings.Team.SwitchInOffset),
                ["assistEntry"] = new JSONObject
                {
                    ["radius"] = settings.Team.AssistEntryRadius,
                    ["clearance"] = settings.Team.AssistEntryClearance,
                    ["angles"] = values.Write(settings.Team.AssistEntryAngles)
                },
                ["arena"] = new JSONObject
                { ["minX"] = arena.xMin, ["minZ"] = arena.yMin, ["maxX"] = arena.xMax, ["maxZ"] = arena.yMax },
                ["target"] = enemy == null ? values.Write(settings.Target) : JSONNull.CreateOrGet(), ["lockConfig"] = values.Write(settings.Team.TargetLockerConfig),
                ["roles"] = roles, ["skills"] = Table("skill"), ["buffs"] = logicBuffs,
                ["separateEvadeWindow"] = 1,
                ["buffConfigs"] = Array(configs, c => new JSONObject
                {
                    ["id"] = c.configId, ["logicBuffId"] = c.logicBuffId, ["exclusiveGroup"] = c.exclusiveGroup
                }),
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
            if (registrations.Keys.Any(entry => entry.ChainAttackAction != null))
            {
                int windowUs = Mathf.RoundToInt(settings.ChainWindowSeconds * 1_000_000f);
                if (windowUs <= 0 || settings.ChainEnemyScalePermille is < 1 or > 1000)
                    throw new InvalidDataException("连携窗口时长或怪物千分倍率无效。");
                foreach (var entry in registrations.Keys.Where(e => e.ChainAttackAction != null))
                {
                    int skillId = entry.ChainAttackAction.ID;
                    var skill = graph["skills"].Children.FirstOrDefault(row => row["id"].AsInt == skillId);
                    if (skill == null || skill["cost"].Children.Any(c => c["attr_id"].AsInt == 150 && c["amount"].AsDouble != 0))
                        throw new InvalidDataException($"连携动作 {skillId} 缺少技能行或错误地消耗喧响。");
                }
                graph["chainWindowUs"] = windowUs;
                graph["chainEnemyScalePermille"] = settings.ChainEnemyScalePermille;
            }
            // 发布前检查实际写出的引用，防止手工编辑或改号后服务端静默漏结算。
            int routeCount = 0;
            var timelines = new HashSet<string>(StringComparer.Ordinal);
            foreach (var role in roles.Children) ValidateHits(role);
            if (enemy != null) ValidateHits(enemy);

            void ValidateHits(JSONNode actor)
            {
                foreach (var action in actor["actions"].Children)
                {
                    routeCount += action["routes"].Count;
                    timelines.Add(action["timelineGuid"].Value);
                    foreach (var clip in action["clips"].Children)
                        ValidateClip(action, clip, ReferenceEquals(actor, enemy));
                }
            }

            void ValidateClip(JSONNode action, JSONNode clip, bool enemyAction)
            {
                if (clip["type"].Value == nameof(BuffClip) && !configIds.Contains(clip["data"]["buffId"].AsInt))
                    throw new InvalidDataException($"动作 {action["id"].AsInt} 缺少完整 Buff 配置 {clip["data"]["buffId"].AsInt}。");
                if (clip["type"].Value != nameof(HitClip)) return;
                foreach (var row in clip["data"]["rounds"].Children)
                {
                    if (enemyAction && row["hitBoxScope"]["shape"]["shapeType"].AsInt == (int)HitBoxType.TravelPath)
                        throw new InvalidDataException($"动作 {action["id"].AsInt} 的穿越路径只支持联机角色对怪物的检测。");
                    int index = 0;
                    foreach (var strike in row["strikes"].Children)
                    {
                        int id = strike["hitEffectId"].AsInt;
                        if (id != 0)
                        {
                            if (!effects.TryGetValue(id, out var group))
                                throw new InvalidDataException($"动作 {action["id"].AsInt} 片段 {clip["clipId"].Value} 的命中 ID {id} 未登记");
                            // 取配置的直伤反馈。目标的霸体、韧性或动画回退不改变招式的重击属性。
                            if (group.Effects.Any(e => e.EffectType == cfg.ZZZ.HitEffectType.Damage &&
                                e.EffectTarget == cfg.ZZZ.EffectTarget.Victim && e.Chance > 0 &&
                                e.HitReaction == cfg.ZZZ.HitReactionType.Heavy &&
                                (index == 0 || e.TriggerPolicy != cfg.ZZZ.EffectTriggerPolicy.FirstHitOnly)))
                                strike["isHeavyHit"] = true;
                        }
                        index++;
                    }
                }
            }
            var bytes = new UTF8Encoding(false).GetBytes(graph.ToString() + "\n");
            string summary = $"{roles.Count} 个角色 · {registrations.Values.Sum(a => a.Length)} 个角色动作 · {enemyActions?.Length ?? 0} 个敌人动作 · {routeCount} 条展开路由\n" +
                $"{graph["skills"].Count} 个技能 · {graph["buffs"].Count} 个 Buff · {effects.Count} 组命中效果";
            onReady?.Invoke(bytes, timelines);
            if (preview) return summary;
            File.WriteAllBytes(GraphPath, bytes);
            AssetDatabase.ImportAsset(GraphPath, ImportAssetOptions.ForceSynchronousImport);
            foreach (var pair in registrations)
            {
                pair.Key.Actions = pair.Value;
                pair.Key.ChainEntryTurns = turns.TryGetValue(pair.Key, out var curve) ? curve : System.Array.Empty<Vector2>();
            }
            if (settings.Enemy?.Config != null) settings.Enemy.Actions = enemyActions;
            settings.Catalog = AssetDatabase.LoadAssetAtPath<TextAsset>(GraphPath);
            settings.Semantics = values.Symbols.Select(pair => new OnlinePartySettings.SemanticEntry
                { AssetGuid = pair.Key, Asset = pair.Value }).ToArray();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            Debug.Log($"[联机动作发布] {summary}\nSHA256 {WorldActionExporter.Hash(bytes)}");
            return summary;
        }

        private static JSONObject ExportEnemy(OnlinePartySettings.EnemyEntry entry, WorldGraphValue values,
            out OnlinePartySettings.ActionEntry[] actions)
        {
            actions = null;
            if (entry?.Config == null) return null;
            var elements = new HashSet<cfg.ZZZ.ElementType>();
            foreach (var row in entry.Resistances)
                if (row == null || row.Element == cfg.ZZZ.ElementType.None || !elements.Add(row.Element) ||
                    !Enum.IsDefined(typeof(cfg.ZZZ.ElementType), row.Element) || !float.IsFinite(row.Damage) ||
                    !float.IsFinite(row.Buildup) || Mathf.Abs(row.Buildup) > 1 ||
                    !float.IsFinite(row.Daze) || Mathf.Abs(row.Damage) > 1 || Mathf.Abs(row.Daze) > 1)
                    throw new InvalidDataException("怪物属性抗性重复或越界。");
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
                ["resistances"] = values.Write(entry.Resistances),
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
                    ["seconds"] = config.stunConfig.DefaultStunDuration,
                    ["allowHitReactions"] = config.stunConfig.AllowHitReactions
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
            var plans = clips.OfType<HitClip>().ToDictionary(h => h, h => h.ReadSequence());
            var bones = plans.SelectMany(pair => pair.Value.rounds.Select((row, i) =>
                    (Hit: pair.Key, Round: i, Scope: row.Scope(pair.Key))))
                .Where(item => item.Scope.bindPoint != BindPoint.LogicRoot)
                .Select(item => (item.Hit, item.Round, Bone: sampler.ResolveBone(item.Scope, item.Hit.clipId), Samples: new JSONArray()))
                .ToArray();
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
                    case OutlineClip:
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
                            ["endUs"] = Us(c.EndTime), ["data"] = c is HitClip hit ? values.WriteHit(hit, plans[hit], values.Reference(timeline)) : values.Write(c)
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
                { ["clipId"] = item.Hit.clipId, ["round"] = item.Round, ["samples"] = item.Samples }),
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
