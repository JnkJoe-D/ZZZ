using ATEditor;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 玩家角色实体聚合根。
    /// 纯领域组合根：仅负责子系统组件（表现、输入、状态机、数据）的装配与生命周期分发，
    /// 绝无任何中间人透传、输入适配细节或跨层全局相机调度。
    /// </summary>
    public class RoleEntity : CharacterEntity
    {
        public new RoleConfigAsset Config => (RoleConfigAsset)base.Config;

        // ── 内部装配的核心模块与组件 ──
        public IRolePresentation Presentation { get; private set; }
        public RoleTeamContext TeamContext { get; private set; }
        public virtual IInputProvider InputProvider => null;
        public ICameraController CameraController => Presentation?.CameraController;
        public bool IsControlActive { get; private set; }

        public void BindPresentation(IRolePresentation presentation)
        {
            Presentation = presentation;
            Presentation?.OnComponentInit(this);
        }

        protected override void InitRequiredComponents()
        {
            MovementComponent = GetComponent<MovementComponent>()

                ?? gameObject.AddComponent<MovementComponent>();

            HitReactionComponent = GetComponent<RoleHitReactionComponent>()

                ?? gameObject.AddComponent<Game.GamePlay.ActionSystemIntegration.ActionRoleHitReactionComponent>();

            LifecycleComponent = GetComponent<LifecycleComponent>()

                ?? gameObject.AddComponent<LifecycleComponent>();

            Presentation = GetComponent<IRolePresentation>();
            if (Presentation == null)
            {
                Presentation = RolePresentationRegistry.Bind(gameObject, this);
            }
            Presentation?.OnComponentInit(this);
        }

        protected override void SetupConfig(CharacterConfigAsset config)
        {
            base.SetupConfig(config);
        }

        protected override void SetupRuntimeData()
        {
            base.SetupRuntimeData();

            // 阶段 2: 集中注册玩家特有运行时状态数据容器
            DataModule[typeof(EvadeRuntimeData)] ??= new EvadeRuntimeData();
            DataModule[typeof(SwitchRuntimeData)] ??= new SwitchRuntimeData();
        }

        protected override void SetupComponents()
        {
            base.SetupComponents();

            // 阶段 3: 确保表现层防腐绑定已就绪 (底层先行)
            Presentation ??= GetComponent<IRolePresentation>();
            if (Presentation == null)
            {
                Presentation = RolePresentationRegistry.Bind(gameObject, this);
            }
            Presentation?.OnComponentInit(this);
        }

        protected override void SetupGameplayModules()
        {
            AttributeResolver = new RoleAttributeResolver(this);
            StatusModule ??= EntityModuleFactory.Create<StatusModule>(this);
            StatusModule.Init(this, new RoleStatusDataProvider((cfg.ZZZ.CharacterId)Config.ID), Level);
            TargetFinder = TeamContext?.TargetFinder;
            TargetFinder?.Initialize(this);
        }

        public void EnsureRuntimeInitialized()
        {
            if (!IsRuntimeInitialized && Config != null) Init(Config);
        }


        protected override void Start()
        {
            base.Start();
            EnsureRuntimeInitialized();
        }

        protected override void OnSubLogicTick(float logicDeltaTime)
        {
            base.OnSubLogicTick(logicDeltaTime);
            DataModule.Get<EvadeRuntimeData>()?.Tick(logicDeltaTime);
        }

        public void AssignTeamContext(RoleTeamContext teamContext)
        {
            TeamContext = teamContext;
            TargetFinder = teamContext?.TargetFinder;
            TargetFinder?.Initialize(this);
        }

        public void SetTargetFinder(ITargetFinder targetFinder)
        {
            TargetFinder = targetFinder;
            TargetFinder?.Initialize(this);
        }

        public void SetControlActive(bool active)
        {
            EnsureRuntimeInitialized();
            IsControlActive = active;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            CombatWarningManager.UnregisterContractsByRole(this);

        }
    }
}
