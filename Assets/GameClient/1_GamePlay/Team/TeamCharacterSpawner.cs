using System.Collections.Generic;
using System.Threading.Tasks;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 编队角色生成与资产装配工厂。
    /// 负责队伍角色的动作预加载、模型预制体解析与物理生成装配。
    /// </summary>
    public class TeamCharacterSpawner
    {

        public async Task<GameObject> ResolveCharacterPrefabAsync(CharacterConfigAsset config, string prefabPathOverride = null)
        {
            if (config != null && config.Prefab != null)
            {
                return config.Prefab;
            }

            if (!string.IsNullOrEmpty(prefabPathOverride))
            {
                return await ResourceManager.Instance.LoadAssetAsync<GameObject>(prefabPathOverride);
            }

            return null;
        }

        public RoleEntity SpawnRoleEntity(
            CharacterConfigAsset config,
            GameObject prefab,
            Vector3 spawnPos,
            Quaternion spawnRot,
            RoleTeamContext teamContext,
            System.Action<RoleEntity> onBeforeInit = null,
            int level = 1)
        {
            if (prefab == null)
            {
                GLog.Error(LogTags.Team, $"SpawnRoleEntity failed: Prefab is null for config {(config != null ? config.Name : "null")}");
                return null;
            }

            GameObject characterGo = Object.Instantiate(prefab, spawnPos, spawnRot);
            
            RoleEntity entity = characterGo.GetComponent<RoleEntity>();
            if (entity == null)
            {
                Object.Destroy(characterGo);
                throw new System.InvalidOperationException("角色Prefab缺少正式动作实体：" + prefab.name);
            }


            onBeforeInit?.Invoke(entity);

            if (teamContext != null)
            {
                entity.AssignTeamContext(teamContext);
            }

            entity.Init(config, level);
            entity.EnsureRuntimeInitialized();
            entity.SetControlActive(false);

            // 显式时钟生命周期装配：挂载至角色时钟通道
            TimeManager.Instance?.RegisterRoleClock(entity.Clock);

            return entity;
        }
    }
}
