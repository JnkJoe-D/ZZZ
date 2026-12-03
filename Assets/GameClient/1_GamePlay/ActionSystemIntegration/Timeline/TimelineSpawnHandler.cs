// 复制来源：ATAdapters/Service/ATSpawnHandler.cs；仅在本副本补齐生命周期接点。
using ATEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// ATEditor Spawn 业务适配器 (Adapter)
    /// 实现 ISpawnHandler 接口，作为 ATEditor 时间轴播放层与集中管理器 SpawnObjectManager 之间的交互桥梁。
    /// 不直接管理对象池与生成物实例，统一转交 SpawnObjectManager 进行大盘调度与框架对象池存取。
    /// </summary>
    public class TimelineSpawnHandler : ISpawnHandler
    {
        private readonly CharacterEntity _owner;

        public TimelineSpawnHandler(CharacterEntity owner = null)
        {
            _owner = owner;
        }

        public ISpawnObject Spawn(SpawnData data)
        {
            var instance = SpawnObjectManager.Instance.Spawn(data, _owner);
            return instance != null ? new InitializedSpawnObject(instance) : null;
        }

        public GameObject SpawnObject(GameObject prefab, Vector3 position, Quaternion rotation, bool detach, Transform parent)
        {
            return SpawnObjectManager.Instance.SpawnObject(prefab, position, rotation, detach, parent);
        }

        public void DestroySpawnedObject(ISpawnObject projectile)
        {
            if (projectile is InitializedSpawnObject initialized) projectile = initialized.Instance;
            SpawnObjectManager.Instance.Recycle(projectile);
        }

        /// <summary>
        /// 原管理器已经初始化真实生成物并注入实体时钟；本次生成返回的句柄不再重复初始化。
        /// 管理器仍索引真实实例，回收／终止也都交还真实实例，不建立第二套大盘。
        /// </summary>
        private sealed class InitializedSpawnObject : ISpawnObject
        {
            public ISpawnObject Instance { get; }
            public GameObject GameObject => Instance.GameObject;
            public bool IsActive => Instance.IsActive;

            public InitializedSpawnObject(ISpawnObject instance) => Instance = instance;
            public void Initialize(SpawnData data, ISpawnHandler handler) { }
            public void Terminate() => Instance.Terminate();
            public void Recycle() => Instance.Recycle();
        }
    }
}
