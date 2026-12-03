using System;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>
    /// 单个实体借用的业务服务集合。这里只连接现有服务，不初始化、复制或释放业务模块。
    /// 通用动作库仅通过 IServiceProvider 查询，不引用本项目实体或配表类型。
    /// </summary>
    public sealed class ActionServices : IServiceProvider
    {
        private readonly Func<int, cfg.ZZZ.Skill> _findSkill;
        public CharacterEntity Actor { get; }
        public IAttributeResolver Attributes { get; }
        public EntityDataModule RuntimeData { get; }
        public RouteEventReceiver Events { get; }
        public MovementInput Movement { get; }

        /// <summary>
        /// 正式入口：在实体属性服务与 ConfigManager 配表就绪后创建。
        /// 使用实体原有解析器，保留角色／小队属性归属；不创建另一份状态或读取 JSON 文件。
        /// </summary>
        public ActionServices(CharacterEntity actor, RouteEventReceiver events = null, MovementInput movement = null)
            : this(RequireAttributes(actor), actor.DataModule, CreateSkillQuery(), events, actor, movement)
        {
        }

        /// <summary>
        /// 显式注入入口：隔离示例或已有组合根提供原服务；不访问全局配置／队伍。
        /// Actor、Events 可缺省；依赖它们的条件或事件目标自行拒绝，不影响纯属性／表操作。
        /// </summary>
        public ActionServices(IAttributeResolver attributes, EntityDataModule runtimeData,
            Func<int, cfg.ZZZ.Skill> findSkill, RouteEventReceiver events = null,
            CharacterEntity actor = null, MovementInput movement = null)
        {
            Attributes = attributes ?? throw new ArgumentNullException(nameof(attributes));
            RuntimeData = runtimeData ?? throw new ArgumentNullException(nameof(runtimeData));
            _findSkill = findSkill ?? throw new ArgumentNullException(nameof(findSkill));
            Events = events;
            Actor = actor;
            Movement = movement;
        }

        private static IAttributeResolver RequireAttributes(CharacterEntity actor)
        {
            if (actor == null) throw new ArgumentNullException(nameof(actor));
            return actor.AttributeResolver ?? throw new InvalidOperationException(
                "[ActionSystemIntegration] 请先完成实体属性服务装配，再创建 ActionServices。");
        }

        private static Func<int, cfg.ZZZ.Skill> CreateSkillQuery()
        {
            var config = ConfigManager.Instance;
            if (config.Tables == null)
                throw new InvalidOperationException("[ActionSystemIntegration] 请先完成 ConfigManager 配表初始化。");
            // 借用配置服务查询，不缓存或复制表条目；配置服务仍负责其生命周期。
            return id => config.Tables?.TbSkill.GetOrDefault(id);
        }

        public cfg.ZZZ.Skill FindSkill(int id) => _findSkill(id);

        public object GetService(Type type) => type == typeof(ActionServices) ? this :
            type == typeof(CharacterEntity) ? Actor :
            type == typeof(IAttributeResolver) ? Attributes :
            type == typeof(EntityDataModule) ? RuntimeData :
            type == typeof(RouteEventReceiver) ? Events :
            type == typeof(MovementInput) ? Movement : null;
    }
}
