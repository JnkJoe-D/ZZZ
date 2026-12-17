// 复制整理 BusinessSceneRole：复用原实体、属性、输入向量和队伍规则，只装配新动作链。
using System;
using System.Threading.Tasks;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration.Timeline;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Role
{
    public sealed class ActionRoleEntity : RoleEntity, IActionPartyMember
    {
        [SerializeField] private AS.ActionConfigAsset _rootAction;
        public AS.ActionConfigAsset RootAction => _rootAction;
        public AS.ActionSystemPlayer Player { get; private set; }
        public ActorActionBridge ActionBridge { get; private set; }
        public Task Initialization { get; private set; }
        internal bool RequiresCinematicConfirmation { get; set; }
        public override IInputProvider InputProvider => _inputView;
        private MovementInput _movement;
        private ActionInputView _inputView;
        private TimelineServices _timeline;
        private int _generation;

        protected override void InitRequiredComponents()
        {
            if (GetComponent<RoleHitReactionComponent>() == null)
                gameObject.AddComponent<ActionRoleHitReactionComponent>();
            base.InitRequiredComponents();
            if (HitReactionComponent is not ActionRoleHitReactionComponent)
                throw new InvalidOperationException("新角色必须仅安装 ActionRoleHitReactionComponent。");
        }

        protected override void SetupGameplayModules()
        {
            StopActionRuntime();
            AttributeResolver = new RoleAttributeResolver(this);
            StatusModule ??= EntityModuleFactory.Create<StatusModule>(this);
            StatusModule.Init(this, new RoleStatusDataProvider((cfg.ZZZ.CharacterId)Config.ID), Level);
            TargetFinder = TeamContext?.TargetFinder;
            TargetFinder?.Initialize(this);
            Player = GetComponent<AS.ActionSystemPlayer>() ?? gameObject.AddComponent<AS.ActionSystemPlayer>();
            Player.enabled = false;
            _movement = new MovementInput(Player, () => Config.InputConfig);
            _inputView = new ActionInputView(_movement);
            var services = new ActionServices(this, RouteEventBindings.ForPlayer(this, Player), _movement);
            _timeline = new TimelineServices(services, Player);
            var bridge = ActionBridge = new ActorActionBridge(this, Player);
            Initialization = InitializeActionsAsync(_generation, bridge, services, _timeline);
            _ = ObserveInitializationAsync(Initialization);
        }

        private async Task InitializeActionsAsync(int generation, ActorActionBridge bridge,
            ActionServices services, TimelineServices timeline)
        {
            try
            {
                await bridge.PrepareAsync(AS.ActionSystemHost.Current, ActionCatalog.Collect(Config, _rootAction));
                EnsureCurrent(generation);
                Player.enabled = true;
                await Player.InitializeAsync(_rootAction, new AS.ActionPlayerInitializationOptions
                {
                    Services = services, TimelineServiceProvider = timeline.Provide,
                    UpdateMode = AS.ActionSystemUpdateMode.External, InputEnabled = false
                });
                EnsureCurrent(generation);
                bridge.Connect();
                ((ActionRoleHitReactionComponent)HitReactionComponent).Bind(bridge);
            }
            catch
            {
                if (this != null && generation == _generation) StopActionRuntime();
                throw;
            }
        }

        private void EnsureCurrent(int generation)
        {
            if (this == null || !isActiveAndEnabled || generation != _generation)
                throw new OperationCanceledException("角色已退出或本次动作装配已失效。");
        }

        private static async Task ObserveInitializationAsync(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception error) { GLog.Exception(LogTags.Player, error); }
        }

        protected override void Update()
        {
            base.Update();
            _movement?.Tick(Time.unscaledDeltaTime);
        }

        protected override void OnSubLogicTick(float scaledDeltaTime)
        {
            base.OnSubLogicTick(scaledDeltaTime);
            if (Player == null || !Player.IsInitialized) return;
            // 响应开关由 Player／队伍明确设置；Tick 不覆盖调用方的临时禁用。
            Player.Tick(scaledDeltaTime, Clock != null ? Clock.EffectiveScale : 1f);
        }

        private void StopActionRuntime()
        {
            _generation++;
            (HitReactionComponent as ActionRoleHitReactionComponent)?.Unbind();
            Player?.Shutdown();
            ActionBridge?.Dispose();
            _timeline?.Dispose();
            _movement?.Dispose();
            ActionBridge = null;
            _timeline = null;
            _movement = null;
            _inputView = null;
        }
        private void OnDisable() => StopActionRuntime();
        protected override void OnDestroy() { StopActionRuntime(); base.OnDestroy(); }
    }
}
