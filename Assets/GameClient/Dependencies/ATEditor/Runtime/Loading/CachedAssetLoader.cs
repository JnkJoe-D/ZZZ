using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace ATEditor.Runtime
{
    /// <summary>一个实例绑定一个后端；完成缓存与进行中任务共用地址／类型／子资源键。仅在 Unity 主线程使用。</summary>
    public sealed class CachedAssetLoader : IAssetLoader, IAssetAddressNormalizer, IDisposable
    {
        private readonly IAssetLoader _backend;
        private readonly Dictionary<(string Address, Type Type, string SubAsset), UnityEngine.Object> _loaded = new();
        private readonly Dictionary<(string Address, Type Type, string SubAsset), Task> _pending = new();
        private bool _disposed;

        public CachedAssetLoader(IAssetLoader backend)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        public T LoadAsset<T>(string guid, string address) where T : UnityEngine.Object =>
            Load<T>(address, null, normalized => _backend.LoadAsset<T>(guid, normalized));

        public Task<T> LoadAssetAsync<T>(string address) where T : UnityEngine.Object =>
            LoadAsync<T>(address, null, normalized => _backend.LoadAssetAsync<T>(normalized));

        public T LoadSubAsset<T>(string address, string subAssetName) where T : UnityEngine.Object =>
            Load<T>(address, RequireSubAsset(subAssetName), normalized => _backend.LoadSubAsset<T>(normalized, subAssetName));

        public Task<T> LoadSubAssetAsync<T>(string address, string subAssetName) where T : UnityEngine.Object =>
            LoadAsync<T>(address, RequireSubAsset(subAssetName), normalized => _backend.LoadSubAssetAsync<T>(normalized, subAssetName));

        private static string RequireSubAsset(string name) => !string.IsNullOrEmpty(name)
            ? name : throw new ArgumentException("子资源名称不能为空。", nameof(name));

        public string NormalizeAddress(string address)
        {
            ThrowIfDisposed();
            if (string.IsNullOrEmpty(address)) throw new ArgumentException("资源地址不能为空。", nameof(address));
            string normalized = _backend is IAssetAddressNormalizer normalizer
                ? normalizer.NormalizeAddress(address) : address.Replace('\\', '/');
            if (string.IsNullOrEmpty(normalized)) throw new ArgumentException("后端返回了空资源地址。", nameof(address));
            return normalized;
        }

        private (string Address, Type Type, string SubAsset) Key<T>(string address, string subAsset) =>
            (NormalizeAddress(address), typeof(T), subAsset);

        private bool TryGet<T>((string Address, Type Type, string SubAsset) key, out T asset) where T : UnityEngine.Object
        {
            asset = _loaded.TryGetValue(key, out var value) ? value as T : null;
            if (asset != null) return true;
            _loaded.Remove(key);
            return false;
        }

        private T Load<T>(string address, string subAsset, Func<string, T> load) where T : UnityEngine.Object
        {
            var key = Key<T>(address, subAsset);
            if (TryGet<T>(key, out var cached)) return cached;
            if (_pending.ContainsKey(key))
                throw new InvalidOperationException("资源尚未就绪，请等待正在进行的加载；同步入口不会阻塞或重复加载：" + key.Address);
            var completion = new TaskCompletionSource<T>();
            _pending.Add(key, completion.Task);
            try
            {
                T asset = load(key.Address);
                ThrowIfDisposed();
                if (asset != null) _loaded[key] = asset;
                _pending.Remove(key);
                completion.TrySetResult(asset);
                return asset;
            }
            catch (Exception error)
            {
                _pending.Remove(key);
                completion.TrySetException(error);
                _ = completion.Task.Exception; // 同步调用方接收异常，重入的异步等待者仍得到同一异常。
                throw;
            }
        }

        private Task<T> LoadAsync<T>(string address, string subAsset, Func<string, Task<T>> load) where T : UnityEngine.Object
        {
            var key = Key<T>(address, subAsset);
            if (TryGet<T>(key, out var cached)) return Task.FromResult(cached);
            if (_pending.TryGetValue(key, out var pending)) return (Task<T>)pending;
            var completion = new TaskCompletionSource<T>();
            // 必须先发布，后端即使同步完成或重入也只会找到这一个任务。
            _pending.Add(key, completion.Task);
            _ = CompleteAsync(key, load, completion);
            return completion.Task;
        }

        private async Task CompleteAsync<T>((string Address, Type Type, string SubAsset) key,
            Func<string, Task<T>> load, TaskCompletionSource<T> completion) where T : UnityEngine.Object
        {
            try
            {
                T asset = await load(key.Address);
                ThrowIfDisposed();
                if (asset != null) _loaded[key] = asset;
                _pending.Remove(key);
                completion.TrySetResult(asset);
            }
            catch (Exception error)
            {
                _pending.Remove(key);
                if (error is OperationCanceledException) completion.TrySetCanceled();
                else completion.TrySetException(error);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CachedAssetLoader));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _loaded.Clear();
            _pending.Clear();
            // 不取消后端任务，不 Dispose 外部后端，不卸载借用资源；迟到结果不会再次写入缓存。
        }
    }
}
