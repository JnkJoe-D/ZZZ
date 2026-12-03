using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Samples.BusinessScene
{
    /// <summary>RE07 的瞬态实体，只用于隔离测试，不安装到场景或正式 Prefab。</summary>
    public sealed class ReactionTestActor : CharacterEntity
    {
        public void InitializeForTest(RoleConfigAsset config)
        {
            // EditMode 不依赖 Awake 是否触发。
            if (LifecycleComponent == null) InitRequiredComponents();
            Init(config);
        }

        protected override void InitRequiredComponents()
        {
            HitReactionComponent = gameObject.AddComponent<ActionRoleHitReactionComponent>();
            LifecycleComponent = gameObject.AddComponent<LifecycleComponent>();
        }

        protected override void SetupGameplayModules() { }
    }
}
