using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace ATEditor.Runtime
{
    /// <summary>默认 Resources 后端；入口须在 Unity 主线程调用，不卸载借用资源。</summary>
    public sealed class ResourcesAssetLoader : IAssetLoader, IAssetAddressNormalizer
    {
        public string NormalizeAddress(string address)
        {
            if (string.IsNullOrEmpty(address)) throw new ArgumentException("资源地址不能为空。", nameof(address));
            string path = address.Replace('\\', '/');
            if (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal))
            {
                int marker = path.LastIndexOf("/Resources/", StringComparison.Ordinal);
                if (marker < 0)
                    throw new ArgumentException("默认加载器只支持 Resources 内的资源；其他地址请注入加载器：" + path, nameof(address));
                path = Path.ChangeExtension(path.Substring(marker + "/Resources/".Length), null);
            }
            return path;
        }

        public T LoadAsset<T>(string guid, string address) where T : UnityEngine.Object =>
            Resources.Load<T>(NormalizeAddress(address));

        public Task<T> LoadAssetAsync<T>(string address) where T : UnityEngine.Object
        {
            var request = Resources.LoadAsync<T>(NormalizeAddress(address));
            if (request.isDone) return Task.FromResult(request.asset as T);
            var completion = new TaskCompletionSource<T>();
            request.completed += _ => completion.TrySetResult(request.asset as T);
            return completion.Task;
        }

        public T LoadSubAsset<T>(string address, string subAssetName) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(subAssetName)) throw new ArgumentException("子资源名称不能为空。", nameof(subAssetName));
            T found = null;
            foreach (var candidate in Resources.LoadAll<T>(NormalizeAddress(address)))
            {
                if (!string.Equals(candidate.name, subAssetName, StringComparison.Ordinal)) continue;
                if (found != null) throw new InvalidOperationException("存在同名同类型子资源，无法唯一选择：" + address + "/" + subAssetName);
                found = candidate;
            }
            return found;
        }

        // Resources 没有异步 LoadAll；子资源在显式准备阶段同步取得，不在战斗 Tick 中调用。
        public Task<T> LoadSubAssetAsync<T>(string address, string subAssetName) where T : UnityEngine.Object =>
            Task.FromResult(LoadSubAsset<T>(address, subAssetName));
    }
}
