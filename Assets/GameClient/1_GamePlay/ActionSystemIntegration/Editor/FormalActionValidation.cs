using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ActionSystem.Editor;
using ActionSystem.Editor.Workbench;
using ActionSystem.InputSystem;
using Game.App;
using Game.GamePlay.ActionSystemIntegration.Monster;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using AS = global::ActionSystem;
using Object = UnityEngine.Object;

namespace Game.GamePlay.ActionSystemIntegration.Editor
{
    /// <summary>检查当前正式内容，不依赖历史试点、复制清单或迁移映射。</summary>
    public static class FormalActionValidation
    {
        private const string BaselinePath = "Assets/GameClient/1_GamePlay/ActionSystemIntegration/Editor/Configuration/FormalValidationBaseline.json";
        private const string Evidence = "docs/实施证据/ActionFormalValidation";

        [Serializable] private sealed class KnownMissingReference
        {
            public string assetGuid;
            public long localId;
            public string propertyPath;
        }

        [Serializable] private sealed class Baseline
        {
            public int actions, routeSets, timelines;
            public List<KnownMissingReference> knownMissingReferences = new();
        }

        [Serializable] private sealed class Result
        {
            public string scope = "当前正式配置与资产的静态校验；未运行测试、Play Mode 或 Player 构建。";
            public string status;
            public int actions, routeSets, timelines, configs, reachableActions;
            public List<string> checks = new();
            public List<string> errors = new();
            public List<string> limitations = new();
            public List<string> knownMissingReferences = new();
        }

        public static List<string> CheckScene()
        {
            var errors = new List<string>();
            var scene = EditorSceneManager.OpenScene(FormalActionPaths.ScenePath, OpenSceneMode.Single);
            var components = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
            if (components.Any(component => component == null)) errors.Add("正式场景有丢失脚本。");
            var bootstraps = components.OfType<ActionDemoBootstrap>().ToArray();
            if (bootstraps.Length != 1) errors.Add("正式启动入口必须唯一。");
            if (components.Any(component => component is CharacterEntity || component is AS.ActionSystemHost || component is AS.ActionSystemPlayer ||
                component != null && (component.GetType().Namespace ?? string.Empty).Contains(".Samples.")))
                errors.Add("场景残留其他启动入口、预放角色或重复总控／Player。");
            if (bootstraps.Length == 1)
            {
                using var serialized = new SerializedObject(bootstraps[0]);
                if (serialized.FindProperty("_resourceConfig").objectReferenceValue == null ||
                    serialized.FindProperty("_systemConfig").objectReferenceValue != AssetDatabase.LoadMainAssetAtPath(FormalActionPaths.SystemPath) ||
                    serialized.FindProperty("_partyConfig").objectReferenceValue != AssetDatabase.LoadMainAssetAtPath(FormalActionPaths.TeamPath) ||
                    serialized.FindProperty("_monsterConfig").objectReferenceValue != AssetDatabase.LoadMainAssetAtPath(FormalActionPaths.MonsterConfigPath))
                    errors.Add("正式资源／系统／队伍／怪物配置接线不符。");
            }
            var enabled = EditorBuildSettings.scenes.Where(item => item.enabled).ToArray();
            if (enabled.Length != 1 || enabled[0].path != FormalActionPaths.ScenePath)
                errors.Add("正式 Demo 必须是唯一启用的构建场景。");
            CheckDependencies(new[] { FormalActionPaths.ScenePath }, errors);
            return errors;
        }

        [MenuItem("Tools/ActionSystem/正式接入/F07 静态校验正式 Demo")]
        public static void Validate()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("此入口不运行场景。");
            var result = new Result();
            var baselineAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(BaselinePath);
            if (baselineAsset == null) throw new InvalidOperationException("正式校验基线缺失：" + BaselinePath);
            var baseline = JsonUtility.FromJson<Baseline>(baselineAsset.text);
            var assets = AssetDatabase.FindAssets("t:ScriptableObject", new[] { FormalActionPaths.Root })
                .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(path => path)
                .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<ScriptableObject>().Distinct().ToArray();
            var system = AssetDatabase.LoadAssetAtPath<AS.ActionSystemConfig>(FormalActionPaths.SystemPath);
            var bindings = system != null ? system.DefaultInputBindings : null;
            CheckInputs(bindings, result);
            CheckHitEffects(assets, result);
            foreach (var asset in assets)
            {
                CheckReferences(asset, baseline, result);
                if (IsBusinessConfiguration(asset))
                {
                    result.configs++;
                }
                if (asset is AS.ActionConfigAsset action)
                {
                    result.actions++;
                    if (action.Timeline == null) result.errors.Add("时间轴缺失：" + action.name);
                    CheckRoutes(action.Routes, bindings, action.name, result.errors);
                }
                if (asset is AS.ActionRouteSetAsset routeSet)
                {
                    result.routeSets++;
                    CheckRoutes(routeSet.Routes, bindings, routeSet.name, result.errors);
                }
                if (asset is MonsterAttackSequenceData attackSequence)
                {
                    if (attackSequence.sequence == null || attackSequence.sequence.Count == 0)
                        result.errors.Add("怪物攻击序列为空：" + AssetDatabase.GetAssetPath(asset));
                    else
                        for (int index = 0; index < attackSequence.sequence.Count; index++)
                            if (attackSequence.sequence[index]?.action == null)
                                result.errors.Add($"怪物攻击序列动作缺失：{AssetDatabase.GetAssetPath(asset)}/sequence[{index}]。");
                }
                if (asset is ATEditor.ActionTimeline) result.timelines++;
            }
            if (result.actions != baseline.actions || result.routeSets != baseline.routeSets || result.timelines != baseline.timelines)
                result.errors.Add($"正式内容数量与独立基线不符：{result.actions}/{result.routeSets}/{result.timelines}，预期 {baseline.actions}/{baseline.routeSets}/{baseline.timelines}。有意增删内容时同步更新基线。");

            var roots = new List<AS.ActionConfigAsset>();
            CheckActors(roots, result);
            if (roots.Count != 0)
            {
                var actions = AS.ActionDependencyCollector.Collect(roots.ToArray());
                result.reachableActions = actions.Count;
                foreach (var action in actions)
                    if (!IsFormalAsset(action)) result.errors.Add("动作图引用未归档：" + AssetDatabase.GetAssetPath(action));
            }
            CheckDependencies(assets.Select(AssetDatabase.GetAssetPath).Distinct().ToArray(), result.errors);
            CheckWorkspaces(result.errors);
            result.errors.AddRange(CheckScene());
            result.checks.Add("直接盘点当前正式资产与子资产；检查数量、多态类型、失效引用、动作闭包和输入身份／阶段。");
            result.checks.Add("正式角色／怪物唯一Player与新受击组件；根动作、External驱动、默认输入关闭；唯一场景启动及制作工作区接线。");
            result.limitations.Add("静态结果不代表启动、AI、战斗、视觉、Player构建或性能验收；历史9/9结果仍按当时版本记录。");
            result.limitations.Add("青衣空受击条目、Ellen临时受击ID缺技能表、青衣跨Ellen动作引用继续保留，未补造内容。");
            if (result.knownMissingReferences.Count != 0)
                result.limitations.Add($"仍有{result.knownMissingReferences.Count}处已登记的旧资源缺失；新位置的缺失一律报错，不读取旧源资产判断。");
            result.status = result.errors.Count != 0 ? "Failed" : result.knownMissingReferences.Count != 0 ? "PassedWithKnownContentIssues" : "Passed";
            Directory.CreateDirectory(Evidence);
            File.WriteAllText(Evidence + "/static-validation.json", JsonUtility.ToJson(result, true) + "\r\n", new UTF8Encoding(false, true));
            if (result.errors.Count != 0) throw new InvalidOperationException(string.Join("\n", result.errors));
            Debug.Log($"[FormalValidation] {result.actions}动作／{result.routeSets}路由集／{result.timelines}时间轴，{result.reachableActions}可达动作；已知缺失{result.knownMissingReferences.Count}处。未运行测试。");
        }

        private static void CheckHitEffects(IEnumerable<ScriptableObject> assets, Result result)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HitEffectCatalog>(HitEffectCatalog.AssetPath);
            if (catalog == null) { result.errors.Add("正式HitEffect目录缺失。"); return; }
            Dictionary<int, HitEffectAsset> index;
            try { index = catalog.BuildIndex(); }
            catch (InvalidOperationException error) { result.errors.Add(error.Message); return; }
            foreach (var asset in assets)
            {
                using var data = new SerializedObject(asset);
                var property = data.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.Integer ||
                        (property.name != "hitEffectId" && property.name != "HitEffectId")) continue;
                    if (property.intValue != 0 && !index.ContainsKey(property.intValue))
                        result.errors.Add($"命中效果ID未登记：{AssetDatabase.GetAssetPath(asset)}/{property.propertyPath} = {property.intValue}");
                }
            }
            result.checks.Add($"正式HitEffect SO目录包含{index.Count}条；核对正式动作内容及业务配置中的命中ID。");
        }

        private static bool IsBusinessConfiguration(Object asset) => asset is CharacterConfigAsset || asset is HitReactionConfig ||
            asset is MonsterLocomotionConfig || asset is MonsterStunConfig || asset is BehaviorTreeAsset || asset is NodeData;

        private static bool IsFormalAsset(Object asset) => asset != null &&
            AssetDatabase.GetAssetPath(asset).StartsWith(FormalActionPaths.Root + "/", StringComparison.Ordinal);

        private static void CheckReferences(ScriptableObject asset, Baseline baseline, Result result)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(asset)) result.errors.Add("缺失多态类型：" + path + "/" + asset.name);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId);
            using var serialized = new SerializedObject(asset);
            var property = serialized.GetIterator();
            while (property.Next(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                var reference = property.objectReferenceValue;
                if (reference is AS.ActionConfigAsset && !IsFormalAsset(reference))
                    result.errors.Add("正式动作引用未归档：" + path + "/" + property.propertyPath);
                if (reference != null || property.objectReferenceInstanceIDValue == 0) continue;
                string entry = path + "/" + asset.name + "/" + property.propertyPath;
                if (baseline.knownMissingReferences.Any(issue => issue.assetGuid == guid && issue.localId == localId && issue.propertyPath == property.propertyPath))
                    result.knownMissingReferences.Add(entry);
                else result.errors.Add("未登记的缺失引用：" + entry);
            }
        }

        private static void CheckDependencies(string[] paths, List<string> errors)
        {
            foreach (string path in AssetDatabase.GetDependencies(paths, true))
            {
                if (path.StartsWith("Assets/Test/", StringComparison.Ordinal)) errors.Add("正式内容依赖测试目录：" + path);
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
            }
        }

        private static void CheckInputs(InputBindingAsset bindings, Result result)
        {
            if (bindings == null) { result.errors.Add("正式系统默认输入集缺失。"); return; }
            var validation = InputBindingValidation.Analyze(bindings);
            result.errors.AddRange(validation.Errors.Select(error => "输入集：" + error));
            foreach (var entry in validation.Entries) result.errors.AddRange(entry.Errors.Select(error => "输入条目：" + error));
            if (ActionInputEditorSettings.instance.DefaultBindings != bindings)
                result.errors.Add("输入编辑器默认集与正式系统配置不一致。");
        }

        private static void CheckRoutes(IEnumerable<AS.ActionRoute> routes, InputBindingAsset bindings, string owner, List<string> errors)
        {
            if (routes == null || bindings == null) return;
            foreach (var route in routes)
            {
                if (route?.TriggerStrategy is not AS.IntentCommandTrigger trigger) continue;
                var matches = bindings.Bindings.Where(binding => binding != null && binding.Definition == trigger.RequiredInput).ToArray();
                if (trigger.RequiredInput == null || matches.Length != 1 ||
                    !InputBindingCapabilities.Analyze(bindings, matches[0]).Supports(trigger.RequiredPhase))
                    errors.Add("路由输入身份／阶段与正式默认输入集不匹配：" + owner);
            }
        }

        private static void CheckActors(List<AS.ActionConfigAsset> roots, Result result)
        {
            var team = AssetDatabase.LoadAssetAtPath<TeamConfigAsset>(FormalActionPaths.TeamPath);
            if (team == null) { result.errors.Add("正式队伍配置缺失。"); return; }
            var members = team.BuildRuntimeMembers();
            if (members.Count != 2 || team.InitialSlotIndex != 0) result.errors.Add("正式队伍成员／初始槽位不符。");
            foreach (var config in members)
            {
                var prefab = config != null ? config.Prefab : null;
                var actor = prefab != null ? prefab.GetComponent<ActionRoleEntity>() : null;
                if (actor == null || prefab.GetComponents<RoleEntity>().Length != 1 || actor.RootAction == null)
                { result.errors.Add("正式角色根动作／Native实体装配错误：" + (config != null ? config.name : "null")); continue; }
                if (prefab.GetComponents<RoleHitReactionComponent>().Length != 1 || prefab.GetComponent<ActionRoleHitReactionComponent>() == null) result.errors.Add("受击重复或残留原输入组件：" + config.name);
                CheckPlayer(prefab, result.errors);
                AddRoots(config, actor.RootAction, roots, result.errors);
            }
            var monsterConfig = AssetDatabase.LoadAssetAtPath<MonsterConfigAsset>(FormalActionPaths.MonsterConfigPath);
            var monsterPrefab = monsterConfig != null ? monsterConfig.Prefab : null;
            var monster = monsterPrefab != null ? monsterPrefab.GetComponent<ActionMonsterEntity>() : null;
            if (monster == null || monsterPrefab.GetComponents<MonsterEntity>().Length != 1 || monster.RootAction == null ||
                monsterPrefab.GetComponents<MonsterHitReactionComponent>().Length != 1 || monsterPrefab.GetComponent<ActionMonsterHitReactionComponent>() == null)
            { result.errors.Add("正式怪物根动作／Native实体装配错误。"); return; }
            CheckPlayer(monsterPrefab, result.errors);
            AddRoots(monsterConfig, monster.RootAction, roots, result.errors);
        }

        private static void AddRoots(CharacterConfigAsset config, AS.ActionConfigAsset root, List<AS.ActionConfigAsset> roots, List<string> errors)
        {
            try { roots.AddRange(ActionCatalog.Collect(config, root)); }
            catch (InvalidOperationException error) { errors.Add(config.name + "：" + error.Message); }
        }

        private static void CheckWorkspaces(List<string> errors)
        {
            WorkspaceStore.FilePath = FormalWorkspaces.CatalogPath;
            var catalog = WorkspaceStore.Load();
            foreach (string id in new[] { "Role_Ellen", "Role_QingYi", "Monster_TyrfingInfested" })
            {
                var workspaces = catalog.Workspaces.Where(item => item.Id == id).ToArray();
                if (workspaces.Length != 1) { errors.Add("正式工作区缺失或重复：" + id); continue; }
                var workspace = workspaces[0];
                var effective = ActionWorkbenchSettings.instance.ResolveEffective(workspace);
                if (string.IsNullOrEmpty(effective.ActionDirectory) || !effective.ActionDirectory.StartsWith(FormalActionPaths.Root + "/", StringComparison.Ordinal) ||
                    effective.PrimarySource == null || AssetDatabase.GetAssetPath(effective.PrimarySource) != FormalWorkspaces.SourcePath || effective.PrimarySource.GetItems(workspace).Count == 0)
                    errors.Add("正式工作区目录／数据源错误：" + id);
            }
        }

        private static void CheckPlayer(GameObject prefab, List<string> errors)
        {
            var players = prefab.GetComponents<AS.ActionSystemPlayer>();
            if (players.Length != 1) { errors.Add("Player缺失或重复：" + prefab.name); return; }
            using var serialized = new SerializedObject(players[0]);
            if (serialized.FindProperty("_initializeOnStart").boolValue || serialized.FindProperty("_inputEnabled").boolValue ||
                serialized.FindProperty("_updateMode").enumValueIndex != (int)AS.ActionSystemUpdateMode.External)
                errors.Add("Player自动装配／驱动配置错误：" + prefab.name);
        }
    }
}
