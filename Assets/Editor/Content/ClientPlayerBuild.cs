using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using PlayerBuildResult = UnityEditor.Build.Reporting.BuildResult;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Game.Editor
{
    internal static class ClientPlayerBuild
    {
        internal const string NetworkWorldScene = "Assets/Scenes/NetworkWorld.unity";
        internal const string NetworkActionDemoScene = "Assets/Scenes/NetworkActionDemo.unity";
        internal const string NetworkCharacterPilotScene = "Assets/Scenes/NetworkActionDemoE02.unity";
        internal const string NetworkActionWorldScene = "Assets/Scenes/NetworkActionWorld.unity";
        internal const string ActionDemoScene = "Assets/Scenes/ActionDemo.unity";
        internal const string NetworkWorldPackage = "NetworkWorld";
        internal const string ActionDemoPackage = "Test1";

        private static readonly string[] OnlineAddresses =
        {
            "LoginPanel",
            "RegisterPanel",
            "MessageBoxPanel",
            "NotoSansSC-Regular SDF",
            "OnlineCharacterPresentation"
        };

        [MenuItem("Tools/Assets/Build ActionDemo (Windows)")]
        private static void BuildActionDemo() => BuildWindows(ActionDemoScene, "ActionDemo");

        internal static void BuildWindows(string scene, string executableName)
        {
            var executable = EditorUtility.SaveFilePanel($"Build {executableName}", "", executableName, "exe");
            if (string.IsNullOrEmpty(executable)) return;
            BuildWindowsAt(scene, executable);
        }

        internal static void BuildWindowsAt(string scene, string executable)
        {
            const BuildTarget target = BuildTarget.StandaloneWindows64;
            if (scene == NetworkActionWorldScene)
                Online.WorldActionGraphExporter.Publish();
            var package = scene == NetworkWorldScene ? NetworkWorldPackage : ActionDemoPackage;
            if (!BuildPackage(package, target))
                throw new BuildFailedException($"YooAsset {package} 构建失败。");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = executable,
                target = target,
                options = BuildOptions.Development | BuildOptions.CompressWithLz4
            });
            if (report.summary.result != PlayerBuildResult.Succeeded)
                throw new BuildFailedException($"{scene} 构建失败：{report.summary.result}。");
            Debug.Log($"{Path.GetFileNameWithoutExtension(executable)} 已构建（{report.summary.totalSize / (1024d * 1024d):F1} MiB）：{report.summary.outputPath}");
        }

        private static bool BuildPackage(string package, BuildTarget target)
        {
            var settings = AssetBundleCollectorSettingData.Setting;
            if (package == NetworkWorldPackage)
            {
                var assets = settings.BeginCollect(package, simulateBuild: true, useAssetDependencyDB: false);
                var collected = new HashSet<string>(assets.CollectAssets.Select(entry => entry.Address), StringComparer.Ordinal);
                if (!collected.SetEquals(OnlineAddresses))
                    throw new BuildFailedException(
                        $"NetworkWorld Collector 不匹配。缺少：{string.Join(", ", OnlineAddresses.Except(collected))}。多余：{string.Join(", ", collected.Except(OnlineAddresses))}。");
            }

            var parameters = new ScriptableBuildParameters
            {
                BuildOutputRoot = BundleRoot,
                BuildinFileRoot = BuiltinRoot(target),
                BuildPipeline = EBuildPipeline.ScriptableBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = package,
                PackageVersion = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"),
                EnableSharePackRule = true,
                VerifyBuildingResult = true,
                CompressOption = ECompressOption.LZ4,
                BuildinFileCopyOption = EBuildinFileCopyOption.ClearAndCopyAll,
                BuiltinShadersBundleName = DefaultPackRule.CreateShadersPackRuleResult()
                    .GetBundleName(package, settings.UniqueBundleName)
            };

            var result = new ScriptableBuildPipeline().Run(parameters, true);
            if (!result.Success)
                Debug.LogError($"YooAsset {package} 构建失败（{result.FailedTask}）：{result.ErrorInfo}");
            return result.Success;
        }

        private static string BundleRoot => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Bundles");

        internal static string BuiltinRoot(BuildTarget target) => Path.Combine(BundleRoot, "Builtin", target.ToString());
    }

    public sealed class ClientBuiltinPackageProcessor : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            var scenes = options.scenes;
            if (scenes == null || scenes.Length == 0)
                scenes = new[] { UnityEngine.SceneManagement.SceneManager.GetActiveScene().path };

            if (scenes.Contains(ClientPlayerBuild.NetworkWorldScene))
                AddPackage(context, options.target, ClientPlayerBuild.NetworkWorldPackage);
            if (scenes.Contains(ClientPlayerBuild.ActionDemoScene) || scenes.Contains(ClientPlayerBuild.NetworkActionDemoScene) ||
                scenes.Contains(ClientPlayerBuild.NetworkCharacterPilotScene) || scenes.Contains(ClientPlayerBuild.NetworkActionWorldScene))
                AddPackage(context, options.target, ClientPlayerBuild.ActionDemoPackage);
        }

        private static void AddPackage(BuildPlayerContext context, BuildTarget target, string name)
        {
            var folder = Path.Combine(ClientPlayerBuild.BuiltinRoot(target), name);
            if (!File.Exists(Path.Combine(folder, name + ".version")) ||
                !File.Exists(Path.Combine(folder, "BuildinCatalog.bytes")))
                throw new BuildFailedException($"缺少 {target} 的 YooAsset 内置包 {name}。请先用项目打包菜单构建对应包。");

            context.AddAdditionalPathToStreamingAssets(folder, $"yoo/{name}");
        }
    }
}
