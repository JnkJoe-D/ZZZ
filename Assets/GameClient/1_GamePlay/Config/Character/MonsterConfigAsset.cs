using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 怪物专属资产配置。
    /// 仅承载怪物实体的资源装配与行为资产绑定（Prefab、ActionRoot、HitReactionConfig、BehaviorTree、SensorConfig）。
    /// 所有数值与战斗机制参数（HP、ATK、MaxDaze、弱点、抗性等）严格由 Luban 怪物配表驱动。
    /// </summary>
    [CreateAssetMenu(fileName = "MonsterConfigAsset", menuName = "Config/Role/Monster Config")]
    public class MonsterConfigAsset : CharacterConfigAsset
    {
        [Header("感知与行为参数 (供 AI 读取)")]
        public MonsterSensorConfig SensorConfig = new MonsterSensorConfig();

        [Header("移动与失衡表现配置")]
        [Tooltip("怪物移动表现配置（奔跑与全向步态）")]
        public MonsterLocomotionConfig locomotionConfig;

        [Tooltip("怪物失衡瘫痪表现配置（三段式）")]
        public MonsterStunConfig stunConfig;

        [Header("AI 行为")]
        [Tooltip("怪物的行为树资产")]
        public BehaviorTreeAsset BehaviorTree;

        public override System.Collections.Generic.IEnumerable<global::ActionSystem.ActionConfigAsset> GetExternalActionConfigs()
        {
            foreach (var action in base.GetExternalActionConfigs()) yield return action;
            if (locomotionConfig != null)
            {
                foreach (var action in locomotionConfig.GetActionDependencies()) yield return action;
            }
            if (stunConfig != null)
            {
                foreach (var action in stunConfig.GetActionDependencies()) yield return action;
            }
            if (BehaviorTree != null)
            {
                foreach (var action in BehaviorTree.GetActionDependencies()) yield return action;
            }
        }

    }
}
