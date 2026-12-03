using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration.Timeline;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Monster
{
    /// <summary>怪物的新动作装配；AI、FSM、索敌及战斗规则继续由原 MonsterEntity 提供。</summary>
    public sealed class ActionMonsterEntity : MonsterEntity, IMonsterActionLifecycle
    {
        [SerializeField] private AS.ActionConfigAsset _rootAction;
        public AS.ActionConfigAsset RootAction => _rootAction;
        public AS.ActionSystemPlayer Player { get; private set; }
        public ActorActionBridge ActionBridge { get; private set; }
        public override IMonsterActionAccess ActionAccess => _actions;
        public Task Initialization { get; private set; }
        public int ActionGeneration { get; private set; }
        private MonsterActionAccess _actions;
        private TimelineServices _timeline;

        public Task PreloadActionsAsync(MonsterConfigAsset config = null)
        {
            var host = AS.ActionSystemHost.Current;
            if (host == null || !host.IsInitialized) throw new InvalidOperationException("怪物需要已就绪的ActionSystemHost。");
            if (config == null) throw new ArgumentNullException(nameof(config));
            return host.PreloadAsync(ActionCatalog.Collect(config, _rootAction));
        }

        protected override void SetupGameplayModules()
        {
            StopActionRuntime();
            StateMachine?.Destroy();
            TargetFinder?.Dispose();
            base.SetupGameplayModules();
        }

        protected override void SetupActionPlayback()
        {
            Player = GetComponent<AS.ActionSystemPlayer>() ?? gameObject.AddComponent<AS.ActionSystemPlayer>();
            // 等待资源期间不允许组件自动重播上一次出池的默认动作。
            Player.enabled = false;
            var services = new ActionServices(this, RouteEventBindings.ForPlayer(this, Player));
            _timeline = new TimelineServices(services, Player);
            ActionBridge = new ActorActionBridge(this, Player);
            _actions = new MonsterActionAccess(ActionBridge);
            Initialization = InitializeActionsAsync(ActionGeneration, services);
            _ = ObserveInitializationAsync(Initialization);
        }

        protected override void StartConfiguredBehaviorTree() { }

        private async Task InitializeActionsAsync(int generation, ActionServices services)
        {
            await ActionBridge.PrepareAsync(AS.ActionSystemHost.Current, ActionCatalog.Collect(Config, _rootAction));
            if (this == null || !isActiveAndEnabled || generation != ActionGeneration) throw new OperationCanceledException("怪物已回池／退出。");
            Player.enabled = true;
            await Player.InitializeAsync(_rootAction, new AS.ActionPlayerInitializationOptions
            {
                Services = services, TimelineServiceProvider = _timeline.Provide,
                UpdateMode = AS.ActionSystemUpdateMode.External, InputEnabled = false
            });
            if (this == null || !isActiveAndEnabled || generation != ActionGeneration) throw new OperationCanceledException("怪物初始化代次已失效。");
            ActionBridge.Connect();
            OnActionReady();
            base.StartConfiguredBehaviorTree();
        }

        protected override void InitRequiredComponents()
        {
            if (GetComponent<ActionMonsterHitReactionComponent>() == null)
                gameObject.AddComponent<ActionMonsterHitReactionComponent>();
            base.InitRequiredComponents();
        }

        private void OnActionReady() => ((ActionMonsterHitReactionComponent)HitReactionComponent).Bind(ActionBridge);

        private static async Task ObserveInitializationAsync(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception error) { GLog.Exception(LogTags.Monster, error); }
        }

        protected override void OnSubLogicTick(float scaledDeltaTime)
        {
            if (_actions?.IsReady != true) return;
            Player.Tick(scaledDeltaTime, Clock != null ? Clock.EffectiveScale : 1f);
            base.OnSubLogicTick(scaledDeltaTime);
        }

        public void StopActionRuntime()
        {
            ActionGeneration++;
            BTRunner?.StopTree();
            _actions?.Dispose();
            (HitReactionComponent as ActionMonsterHitReactionComponent)?.Unbind();
            Player?.Shutdown();
            ActionBridge?.Dispose();
            _timeline?.Dispose();
            ActionBridge = null;
            _timeline = null;
        }

        public override void ResetRuntimeState()
        {
            StopActionRuntime();
            base.ResetRuntimeState();
        }
        private void OnDisable() => StopActionRuntime();
        protected override void OnDestroy() { StopActionRuntime(); base.OnDestroy(); }
    }
}
