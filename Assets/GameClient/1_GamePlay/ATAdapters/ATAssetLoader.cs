using System.Threading.Tasks;
using ATEditor.Runtime;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>动作资源在运行时通过 YooAsset 加载，编辑器离线制作直接读取项目资产。</summary>
    public class ATAssetLoader : IAssetLoader
    {
        public T LoadAsset<T>(string guid, string address) where T : Object
        {
            var resources = ResourceManager.Instance;
            if (resources.IsInitialized)
                return resources.LoadAsset<T>(address);

#if UNITY_EDITOR
            var path = string.IsNullOrEmpty(guid) ? address : UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(string.IsNullOrEmpty(path) ? address : path);
#else
            return null;
#endif
        }

        public Task<T> LoadAssetAsync<T>(string address) where T : Object
        {
            var resources = ResourceManager.Instance;
            return resources.IsInitialized
                ? resources.LoadAssetAsync<T>(address)
                : Task.FromResult(LoadAsset<T>(null, address));
        }

        public T LoadSubAsset<T>(string address, string subAssetName) where T : Object
        {
            var resources = ResourceManager.Instance;
            if (resources.IsInitialized)
                return resources.LoadSubAsset<T>(address, subAssetName);

#if UNITY_EDITOR
            foreach (var candidate in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(address))
                if (candidate is T asset && asset.name == subAssetName)
                    return asset;
#endif
            return null;
        }

        public Task<T> LoadSubAssetAsync<T>(string address, string subAssetName) where T : Object
        {
            var resources = ResourceManager.Instance;
            return resources.IsInitialized
                ? resources.LoadSubAssetAsync<T>(address, subAssetName)
                : Task.FromResult(LoadSubAsset<T>(address, subAssetName));
        }
    }
}
