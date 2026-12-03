using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using YooAsset;
using Game.Framework;

namespace Game.Framework
{
    /// <summary>
    /// 资源管理器
    /// 
    /// 职责：
    ///   1. 初始化 YooAsset Package（三种模式：编辑器模拟/单机离线/联机热更）
    ///   2. 驱动热更新流程（联机模式下）
    ///   3. 提供统一的资源加载/卸载 API
    ///   4. 资源引用计数托管（防止重复加载和忘记释放）
    ///
    /// 使用方式：
    ///   由 GameRoot.InitializeSequence 创建并初始化，业务层通过
    ///   ResourceManager.Instance 访问（或通过 GameRoot 暴露的只读属性）
    ///
    /// 加载示例：
    ///   // 同步（仅限编辑器/Offline，资源已在本地）
    ///   var prefab = ResourceManager.Instance.LoadAsset<GameObject>("Assets/Prefabs/Player.prefab");
    ///
    ///   // 异步协程
    ///   yield return ResourceManager.Instance.LoadAssetAsync<AudioClip>("Assets/Audio/BGM.mp3",
    ///       clip => audioSource.clip = clip);
    ///
    ///   // 释放
    ///   ResourceManager.Instance.ReleaseAsset(handle);
    /// </summary>
    public class ResourceManager : Game.Framework.Singleton<ResourceManager>
    {
        private ResourcePackage _package;
        private ResourceConfig  _config;

        // ── 句柄引用托管（防内存泄漏）────────────────────
        private readonly System.Collections.Generic.Dictionary<int, HandleBase> _instanceToHandle = new();
        private readonly System.Collections.Generic.Dictionary<string, HandleBase> _pathToHandle = new();
        private readonly object _handleLock = new();

        private void TrackHandle(string assetPath, HandleBase handle, UnityEngine.Object customObj = null)
        {
            if (handle == null || !handle.IsValid) return;
            lock (_handleLock)
            {
                if (!string.IsNullOrEmpty(assetPath))
                {
                    _pathToHandle[assetPath] = handle;
                }
                if (customObj != null)
                {
                    _instanceToHandle[customObj.GetInstanceID()] = handle;
                }
                if (handle is AssetHandle assetHandle && assetHandle.AssetObject != null)
                {
                    _instanceToHandle[assetHandle.AssetObject.GetInstanceID()] = handle;
                }
                else if (handle is SubAssetsHandle subHandle && subHandle.SubAssetObjects != null)
                {
                    foreach (var sub in subHandle.SubAssetObjects)
                    {
                        if (sub != null)
                        {
                            _instanceToHandle[sub.GetInstanceID()] = handle;
                        }
                    }
                }
            }
        }

        // ── 初始化状态 ──────────────────────────
        public bool IsInitialized { get; private set; }

        /// <summary>创建由调用方持有和释放的资源句柄。</summary>
        public AssetHandle OpenAssetAsync<T>(string location) where T : UnityEngine.Object =>
            _package.LoadAssetAsync<T>(location);

        // ────────────────────────────────────────
        // 初始化
        // ────────────────────────────────────────

        /// <summary>
        /// 初始化资源管理器（协程，由 GameRoot 调用）
        /// 根据 ResourceConfig.playMode 自动选择初始化策略
        /// </summary>
        public IEnumerator InitializeAsync(ResourceConfig config, MonoBehaviour runner)
        {
            _config  = config;

            GLog.Info(LogTags.Resource, $"初始化，模式: {config.playMode}，包名: {config.defaultPackageName}");

            // ── 1. 初始化 YooAssets 引擎 ────────────────────
            YooAssets.Initialize();

            // ── 2. 获取或创建 Package ────────────────────────
            _package = YooAssets.TryGetPackage(config.defaultPackageName)
                    ?? YooAssets.CreatePackage(config.defaultPackageName);

            // 设为默认包（后续无需指定包名的 API 将使用此包）
            YooAssets.SetDefaultPackage(_package);

            // ── 3. 根据模式初始化 ────────────────────────────
            InitializationOperation initOp;

            switch (config.playMode)
            {
                case EPlayMode.EditorSimulateMode:
                    initOp = InitEditorSimulate();
                    break;

                case EPlayMode.OfflinePlayMode:
                    initOp = InitOffline();
                    break;

                case EPlayMode.HostPlayMode:
                    initOp = InitHostPlay(config); //在这里获取远端包最新版本
                    break;

                default:
                    GLog.Error(LogTags.Resource, $"不支持的运行模式: {config.playMode}");
                    yield break;
            }

            yield return initOp;

            if (initOp.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"Package 初始化失败: {initOp.Error}");
                EventCenter.Publish(new HotUpdateFailedEvent
                {
                    Reason  = HotUpdateFailReason.InitializeFailed,
                    Message = initOp.Error
                });
                yield break;
            }

            GLog.Info(LogTags.Resource, "Package 初始化成功");

            // ── 4. 加载资源清单 (YooAsset 2.x 规定所有模式都必须更新清单) ──
            if (config.playMode == EPlayMode.HostPlayMode && config.autoUpdate)
            {
                // 联机模式交由 Updater 处理完整热更（对比版本、下载、加载清单）
                while (true)
                {
                    var updater = new ResourceUpdater(_package, config);
                    yield return runner.StartCoroutine(updater.Run());
                    
                    if (updater.IsSuccessful) break;

                    // 挂起等待热更重试事件
                    bool requireRetry = false;
                    Action<HotUpdateRetryEvent> onRetry = e => requireRetry = true;
                    EventCenter.Subscribe(onRetry);
                    yield return new WaitUntil(() => requireRetry);
                    EventCenter.Unsubscribe(onRetry);
                }
            }
            else
            {
                // 单机模拟或离线模式：直接获取本地版本并激活清单
                GLog.Info(LogTags.Resource, $"当前模式 {config.playMode}，正在加载本地清单...");
                
                var versionOp = _package.RequestPackageVersionAsync(appendTimeTicks: false);
                yield return versionOp;
                if (versionOp.Status != EOperationStatus.Succeed)
                {
                    GLog.Error(LogTags.Resource, $"获取本地版本失败: {versionOp.Error}");
                    yield break;
                }

                var manifestOp = _package.UpdatePackageManifestAsync(versionOp.PackageVersion);
                yield return manifestOp;
                if (manifestOp.Status != EOperationStatus.Succeed)
                {
                    GLog.Error(LogTags.Resource, $"激活本地清单失败: {manifestOp.Error}");
                    yield break;
                }
                
                GLog.Info(LogTags.Resource, $"本地清单加载成功，版本号: {versionOp.PackageVersion}");
            }

            // ── 5. 完成 ──────────────────────────────────────
            IsInitialized = true;
            EventCenter.Publish(new ResourceInitializedEvent());
            GLog.Info(LogTags.Resource, "初始化完成，资源系统就绪");
        }

        // ── 各模式初始化 ─────────────────────────────────────

        private InitializationOperation InitEditorSimulate()
        {
#if UNITY_EDITOR
            var buildResult = EditorSimulateModeHelper.SimulateBuild(_config.defaultPackageName);
            var param = new EditorSimulateModeParameters();
            param.EditorFileSystemParameters =
                FileSystemParameters.CreateDefaultEditorFileSystemParameters(buildResult.PackageRootDirectory);
            return _package.InitializeAsync(param);
#else
            // 非编辑器环境降级为离线模式
            GLog.Warning(LogTags.Resource, "EditorSimulate 模式仅支持编辑器，已自动降级为 Offline 模式");
            return InitOffline();
#endif
        }

        private InitializationOperation InitOffline()
        {
            var param = new OfflinePlayModeParameters();
            param.BuildinFileSystemParameters =
                FileSystemParameters.CreateDefaultBuildinFileSystemParameters(null, GetBuildinRootPath(_config.defaultPackageName));
            return _package.InitializeAsync(param);
        }

        private DefaultRemoteServices _remoteServices;

        private InitializationOperation InitHostPlay(ResourceConfig config)
        {
            _remoteServices = new DefaultRemoteServices(
                config.GetHostServerURL(),
                config.GetFallbackServerURL()
            );
            var param = new HostPlayModeParameters();
            param.BuildinFileSystemParameters =
                FileSystemParameters.CreateDefaultBuildinFileSystemParameters(null, GetBuildinRootPath(config.defaultPackageName));
            param.CacheFileSystemParameters =
                FileSystemParameters.CreateDefaultCacheFileSystemParameters(_remoteServices, null);
            return _package.InitializeAsync(param);
        }

        private string GetBuildinRootPath(string packageName)
        {
            // YooAsset 2.x 的 Buildin Root 需要指向包含 BuildinCatalog.bytes 的目录
            // 在我们的结构中是 StreamingAssets/yoo/<PackageName>
            return System.IO.Path.Combine(Application.streamingAssetsPath, "yoo", packageName);
        }

        /// <summary>
        /// 设置远程服务的版本号（用于动态构建 URL 子路径）
        /// </summary>
        public void SetRemoteVersion(string version)
        {
            if (_remoteServices != null)
            {
                _remoteServices.Version = version;
                GLog.Info(LogTags.Resource, $"远程服务版本已更新: {version}");
            }
        }

        // ────────────────────────────────────────
        // 资源加载 API
        // ────────────────────────────────────────

        /// <summary>
        /// 同步加载资源（仅适用于 EditorSimulate / Offline 模式，或已缓存的资源）
        /// 注意：大资源请勿同步加载，会卡主线程
        /// </summary>
        public T LoadAsset<T>(string assetPath) where T : UnityEngine.Object
        {
            var handle = _package.LoadAssetSync<T>(assetPath);
            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"同步加载失败: {assetPath}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = assetPath, Error = handle.LastError });
                return null;
            }
            TrackHandle(assetPath, handle);
            return handle.AssetObject as T;
        }

        /// <summary>
        /// 异步加载子资源（Task 版本）
        /// </summary>
        public async Task<T> LoadSubAssetAsync<T>(string assetPath, string subAssetName) where T : UnityEngine.Object
        {
            var handle = _package.LoadSubAssetsAsync<T>(assetPath);
            await handle.Task;

            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"异步加载子资源失败: {assetPath}[{subAssetName}] | {handle.LastError}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = assetPath, Error = handle.LastError });
                return null;
            }

            TrackHandle(assetPath, handle);
            var subAsset = handle.GetSubAssetObject<T>(subAssetName);
            if (subAsset == null)
            {
                GLog.Error(LogTags.Resource, $"在 {assetPath} 中找不到子资源: {subAssetName}");
            }
            return subAsset;
        }

        /// <summary>
        /// 同步加载子资源
        /// </summary>
        public T LoadSubAsset<T>(string assetPath, string subAssetName) where T : UnityEngine.Object
        {
            var handle = _package.LoadSubAssetsSync<T>(assetPath);
            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"同步加载子资源失败: {assetPath}[{subAssetName}] | {handle.LastError}");
                return null;
            }

            TrackHandle(assetPath, handle);
            return handle.GetSubAssetObject<T>(subAssetName);
        }

        /// <summary>
        /// 异步加载资源（协程版本）
        /// </summary>
        /// <param name="assetPath">资源路径（与打包时一致）</param>
        /// <param name="onComplete">加载完成回调，参数为加载结果（失败时为 null）</param>
        /// <param name="onProgress">加载进度回调（0~1），可选</param>
        public IEnumerator LoadAssetAsync<T>(
            string       assetPath,
            Action<T>    onComplete,
            Action<float> onProgress = null
        ) where T : UnityEngine.Object
        {
            var handle = _package.LoadAssetAsync<T>(assetPath);

            while (!handle.IsDone)
            {
                onProgress?.Invoke(handle.Progress);
                yield return null;
            }

            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"异步加载失败: {assetPath} | {handle.LastError}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = assetPath, Error = handle.LastError });
                onComplete?.Invoke(null);
                yield break;
            }

            TrackHandle(assetPath, handle);
            onComplete?.Invoke(handle.AssetObject as T);
        }

        /// <summary>
        /// 异步加载资源（Task 版本，支持 await）
        /// 注意：在 WebGL 中使用 Task 可能会有线程环境限制，但标准跨平台通常支持基于协程/状态机的 Task。
        /// </summary>
        /// <param name="assetPath">资源路径</param>
        /// <param name="onProgress">可选的进度回调</param>
        /// <returns>加载完成返回资产引用，失败返回 null</returns>
        public async Task<T> LoadAssetAsync<T>(string assetPath, Action<float> onProgress = null) where T : UnityEngine.Object
        {
            var handle = _package.LoadAssetAsync<T>(assetPath);

            // 当不提供进度回调时，可以直接用 Task
            if (onProgress == null)
            {
                await handle.Task;
            }
            else
            {
                while (!handle.IsDone)
                {
                    onProgress.Invoke(handle.Progress);
                    await Task.Yield();
                }
            }

            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"异步加载(Task)失败: {assetPath} | {handle.LastError}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = assetPath, Error = handle.LastError });
                return null;
            }

            TrackHandle(assetPath, handle);
            return handle.AssetObject as T;
        }

        /// <summary>
        /// 异步实例化 GameObject（自动处理 Instantiate）
        /// </summary>
        public IEnumerator InstantiateAsync(
            string        assetPath,
            Action<GameObject> onComplete,
            Transform     parent    = null,
            Vector3?      position  = null,
            Quaternion?   rotation  = null
        )
        {
            var handle = _package.LoadAssetAsync<GameObject>(assetPath);
            yield return handle;

            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"实例化失败: {assetPath} | {handle.LastError}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = assetPath, Error = handle.LastError });
                onComplete?.Invoke(null);
                yield break;
            }

            TrackHandle(assetPath, handle);
            var go = UnityEngine.Object.Instantiate(
                handle.AssetObject as GameObject,
                position ?? Vector3.zero,
                rotation ?? Quaternion.identity,
                parent
            );
            if (go != null)
            {
                TrackHandle(null, handle, go);
            }
            onComplete?.Invoke(go);
        }

        /// <summary>
        /// 异步加载场景
        /// </summary>
        public IEnumerator LoadSceneAsync(
            string        scenePath,
            Action        onComplete = null,
            Action<float> onProgress = null,
            bool          isAdditive = false
        )
        {
            var loadMode = isAdditive
                ? UnityEngine.SceneManagement.LoadSceneMode.Additive
                : UnityEngine.SceneManagement.LoadSceneMode.Single;

            var handle = _package.LoadSceneAsync(scenePath, loadMode);
            
            while (!handle.IsDone)
            {
                onProgress?.Invoke(handle.Progress);
                yield return null;
            }

            if (handle.Status != EOperationStatus.Succeed)
            {
                GLog.Error(LogTags.Resource, $"场景加载失败: {scenePath} | {handle.LastError}");
                EventCenter.Publish(new AssetLoadFailedEvent { AssetPath = scenePath, Error = handle.LastError });
                yield break;
            }

            onComplete?.Invoke();
        }

        // ────────────────────────────────────────
        // 资源释放
        // ────────────────────────────────────────

        /// <summary>
        /// 显式释放指定资源对象的句柄引用
        /// </summary>
        public void ReleaseAsset(UnityEngine.Object asset)
        {
            if (asset == null) return;
            lock (_handleLock)
            {
                int id = asset.GetInstanceID();
                if (_instanceToHandle.TryGetValue(id, out var handle))
                {
                    _instanceToHandle.Remove(id);
                    if (handle != null && handle.IsValid)
                    {
                        var path = handle.GetAssetInfo()?.AssetPath;
                        if (!string.IsNullOrEmpty(path) && _pathToHandle.TryGetValue(path, out var h) && h == handle)
                        {
                            _pathToHandle.Remove(path);
                        }
                        handle.Release();
                    }
                }
            }
        }

        /// <summary>
        /// 显式释放指定资源路径的句柄引用
        /// </summary>
        public void ReleaseAsset(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return;
            lock (_handleLock)
            {
                if (_pathToHandle.TryGetValue(assetPath, out var handle))
                {
                    _pathToHandle.Remove(assetPath);
                    if (handle != null && handle.IsValid)
                    {
                        if (handle is AssetHandle assetHandle && assetHandle.AssetObject != null)
                        {
                            _instanceToHandle.Remove(assetHandle.AssetObject.GetInstanceID());
                        }
                        else if (handle is SubAssetsHandle subHandle && subHandle.SubAssetObjects != null)
                        {
                            foreach (var sub in subHandle.SubAssetObjects)
                            {
                                if (sub != null) _instanceToHandle.Remove(sub.GetInstanceID());
                            }
                        }
                        handle.Release();
                    }
                }
            }
        }

        /// <summary>
        /// 释放由 InstantiateAsync 实例化的 GameObject，并释放其持有的资源句柄
        /// </summary>
        public void ReleaseInstance(GameObject instance)
        {
            if (instance == null) return;
            ReleaseAsset(instance);
            UnityEngine.Object.Destroy(instance);
        }

        /// <summary>
        /// 释放所有已托管的资源句柄
        /// </summary>
        public void ReleaseAllAssets()
        {
            lock (_handleLock)
            {
                var releasedSet = new System.Collections.Generic.HashSet<HandleBase>();
                foreach (var handle in _pathToHandle.Values)
                {
                    if (handle != null && handle.IsValid && releasedSet.Add(handle))
                    {
                        handle.Release();
                    }
                }
                foreach (var handle in _instanceToHandle.Values)
                {
                    if (handle != null && handle.IsValid && releasedSet.Add(handle))
                    {
                        handle.Release();
                    }
                }
                _pathToHandle.Clear();
                _instanceToHandle.Clear();
            }
        }

        /// <summary>
        /// 卸载一个资源包中的所有未使用资源（GC 风格）
        /// 建议在场景切换后调用
        /// </summary>
        public void UnloadUnused()
        {
            lock (_handleLock)
            {
                var invalidInstances = new System.Collections.Generic.List<int>();
                foreach (var kvp in _instanceToHandle)
                {
                    if (kvp.Value == null || !kvp.Value.IsValid)
                    {
                        invalidInstances.Add(kvp.Key);
                    }
                }
                foreach (var id in invalidInstances)
                {
                    _instanceToHandle.Remove(id);
                }

                var invalidPaths = new System.Collections.Generic.List<string>();
                foreach (var kvp in _pathToHandle)
                {
                    if (kvp.Value == null || !kvp.Value.IsValid)
                    {
                        invalidPaths.Add(kvp.Key);
                    }
                }
                foreach (var path in invalidPaths)
                {
                    _pathToHandle.Remove(path);
                }
            }

            _package?.UnloadUnusedAssetsAsync();
        }

        /// <summary>
        /// 清空所有缓存（应用退出前调用）
        /// </summary>
        public void Shutdown()
        {
            IsInitialized = false;
            ReleaseAllAssets();
            YooAssets.Destroy();
            _package = null;
            _config = null;
            GLog.Info(LogTags.Resource, "已关闭");
        }

        // ────────────────────────────────────────
        // 内部辅助类
        // ────────────────────────────────────────

        private class DefaultRemoteServices : IRemoteServices
        {
            private readonly string _main;
            private readonly string _fallback;
            public string Version { get; set; }

            public DefaultRemoteServices(string main, string fallback)
            {
                _main     = main;
                _fallback = fallback;
            }

            string IRemoteServices.GetRemoteMainURL(string fileName)
            {
                if (string.IsNullOrEmpty(Version))
                    return $"{_main}/{fileName}";
                return $"{_main}/{Version}/{fileName}";
            }

            string IRemoteServices.GetRemoteFallbackURL(string fileName)
            {
                if (string.IsNullOrEmpty(Version))
                    return $"{_fallback}/{fileName}";
                return $"{_fallback}/{Version}/{fileName}";
            }
        }
    }
}
