using System.Collections.Generic;
using MAnimSystem;
using ATEditor;
using Game.Framework;
using UnityEngine;

namespace Game.GamePlay
{
    public abstract class CharacterEntity : MonoBehaviour, ILogicTickable
    {
        public CharacterConfigAsset Config { get; private set; }
        public int Level { get; private set; } = 1;

        public IMovementComponent MovementComponent { get; protected set; }
        public HitReactionComponent HitReactionComponent { get; protected set; }
        public ILifecycleComponent LifecycleComponent { get; protected set; }

        /// <summary>
        /// 角色与怪物共享的目标查询能力。
        /// </summary>
        public virtual ITargetFinder TargetFinder { get; protected set; }
        public EntityDataModule DataModule { get; } = new EntityDataModule();
        public StatusModule StatusModule { get; protected set; }
        public virtual IAttributeResolver AttributeResolver { get; protected set; }
        public bool IsRuntimeInitialized { get; protected set; }

        /// <summary>实体专属层次化时钟叶子节点（单一真理源）</summary>
        public TimeClock Clock { get; private set; }

        protected virtual void Awake()
        {
            // 阶段 0: 引擎就绪（底层先行）
            if (gameObject.GetComponent<AnimComponent>() == null)
            {
                gameObject.AddComponent<AnimComponent>();
            }

            // 初始化实体专属时钟节点，并监听有效流速变更
            Clock = new TimeClock(gameObject.name);

            InitRequiredComponents();

            if (LifecycleComponent == null)
            {
                var lifecycle = GetComponent<LifecycleComponent>();
                if (lifecycle == null) lifecycle = gameObject.AddComponent<LifecycleComponent>();
                LifecycleComponent = lifecycle;
            }

            // 预置基础运行时状态数据容器（确保任何极早期只读访问安全）
            DataModule[typeof(ActionRuntimeData)] ??= new ActionRuntimeData();
            DataModule[typeof(HitReactionRuntimeData)] ??= new HitReactionRuntimeData();
            DataModule[typeof(ParryRuntimeData)] ??= new ParryRuntimeData();
            DataModule[typeof(LifecycleRuntimeData)] ??= new LifecycleRuntimeData();

        }


        /// <summary>
        /// 供生成器或管理器（TeamCharacterSpawner / MonsterManager）进行时钟树装配
        /// </summary>
        public void AttachToClock(TimeClock parentClock)
        {
            if (parentClock != null && Clock != null)
            {
                parentClock.AddChild(Clock);
            }
        }

        /// <summary>
        /// 解除时钟树挂载，恢复为独立根节点
        /// </summary>
        public void DetachFromClock()
        {
            Clock?.Detach();
        }

        protected abstract void InitRequiredComponents();

        /// <summary>
        /// 实体标准化四阶段初始化管线（唯一真理入口）
        /// 严格遵循优先级：静态配置注入(Phase 1) -> 运行时状态容器(Phase 2) -> 底层引擎适配与表现装配(Phase 3) -> 领域控制器与状态机(Phase 4)
        /// </summary>
        public void Init(CharacterConfigAsset config, int level = 1)
        {
            if (config == null)
            {
                GLog.Error(LogTags.Combat, $"[Entity] {name} Init 失败: config 为 null！");
                return;
            }

            // 阶段 1: 静态配置数据注入 (最高优先级)
            if (level < 1)
                throw new System.ArgumentOutOfRangeException(nameof(level));
            Level = level;
            SetupConfig(config);

            // 阶段 2: 运行时状态容器装配 (次高优先级)
            SetupRuntimeData();

            // 阶段 3: 底层引擎适配与表现组件装配 (第三优先级，底层先行)
            SetupComponents();

            // 阶段 4: 领域模块、控制器中枢与状态机 (第四优先级)
            SetupGameplayModules();

            IsRuntimeInitialized = true;

            // 动作根节点由具体装配的ActionSystemPlayer异步启动。
        }

        protected virtual void SetupConfig(CharacterConfigAsset config)
        {
            Config = config;
        }

        protected virtual void SetupRuntimeData()
        {
            DataModule[typeof(ActionRuntimeData)] ??= new ActionRuntimeData();
            DataModule[typeof(HitReactionRuntimeData)] ??= new HitReactionRuntimeData();
            DataModule[typeof(ParryRuntimeData)] ??= new ParryRuntimeData();
            DataModule[typeof(LifecycleRuntimeData)] ??= new LifecycleRuntimeData();
        }

        protected virtual void SetupComponents()
        {
            LifecycleComponent?.Init(this);
            MovementComponent?.Init(this);
            HitReactionComponent?.Init(this);

        }

        protected abstract void SetupGameplayModules();

        protected virtual void Start()
        {
        }

        public virtual void OnLogicTick(float logicDeltaTime)
        {
            // 1. 推进实体自身专属时钟节点（维护本地时间戳与 DeltaTime）
            float scaledDt = AdvanceEntityTime(logicDeltaTime);
            ATEditor.CharacterOutlineController.Advance(gameObject, scaledDt);

            // 业务状态与具体实体的动作装配消费同一实体步长。
            StatusModule?.LogicTick(scaledDt);
            OnSubLogicTick(scaledDt);
        }

        protected virtual float AdvanceEntityTime(float logicDeltaTime)
        {
            if (Clock == null) return logicDeltaTime;

            // 正式宿主传入 Gameplay 域步长。独立宿主未接入时钟树，按根步长推进。
            var gameplay = FrameworkTimeManager.Instance.GameplayClock;
            return Clock.AdvanceFrom(logicDeltaTime, Clock.HasAncestor(gameplay) ? gameplay : null);
        }

        protected virtual void OnSubLogicTick(float scaledDeltaTime)
        {
        }

        protected virtual void Update()
        {
        }

        protected virtual void OnDestroy()
        {
            ATEditor.CharacterOutlineController.Clear(gameObject);
            SpawnObjectManager.ReleaseOwner(this);
            Clock?.Detach();
            StatusModule?.Clear();
        }
    }
}
