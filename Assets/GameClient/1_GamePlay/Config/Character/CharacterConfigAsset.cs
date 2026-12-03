using System.Collections.Generic;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    [CreateAssetMenu(fileName = "CharacterConfigAsset", menuName = "Config/Role/Character Config")]
    public class CharacterConfigAsset : GameConfigAsset
    {

        [Header("Base Info")]
        public int ID;
        public string Name;
        public GameObject Prefab;

        [Header("Ground Check")]
        public float GroundRadius = 0.3f;
        public float GroundHeight = 1.8f;
        public float GroundOffset = 0.1f;
        public LayerMask GroundLayer;

        [Header("Hit Reaction")]
        public HitReactionConfig hitReactionConfig;

        /// <summary>声明路由图之外的业务动作入口；递归收集与资源准备由ActionSystem总控处理。</summary>
        public virtual IEnumerable<global::ActionSystem.ActionConfigAsset> GetExternalActionConfigs()
        {
            if (hitReactionConfig != null)
                foreach (var action in hitReactionConfig.GetActionDependencies()) yield return action;
        }
    }
}
