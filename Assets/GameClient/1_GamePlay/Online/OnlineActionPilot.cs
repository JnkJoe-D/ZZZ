using System;
using System.Threading.Tasks;
using ATEditor;
using Game.Framework;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.Online
{
    /// <summary>为本地网络角色装配正式动作、输入及实例技能校验。</summary>
    internal sealed class OnlineActionPilot : IDisposable
    {
        private readonly OnlineActionPilotSettings _settings;
        private readonly GameObject _owner;
        private readonly Transform _camera;
        private AS.ActionSystemHost _host;
        private AS.ActionConfigAsset _rootAction;
        private AS.ActionSystemPlayer _player;
        private MovementInput _movement;
        private NetworkActionTimelineServices _timelineServices;
        private PreviewAttributes _attributes;
        private bool _disposed;

        public event Action<int> ReplicatedActionStarted;

        public OnlineActionPilot(GameObject owner, OnlineActionPilotSettings settings, Transform camera)
        {
            _owner = owner;
            _settings = settings;
            _camera = camera;
        }

        public async Task PrepareAsync()
        {
            _rootAction = _settings.Role?.Prefab?.GetComponent<ActionRoleEntity>()?.RootAction;
            if (_rootAction == null || _settings.ActionSystem == null)
                throw new InvalidOperationException("联机试点缺少正式根动作或输入系统配置。");
            await ConfigManager.Instance.InitializeAsync();
            if (_disposed || _owner == null) throw new OperationCanceledException("联机场景已退出。");
            _host = _owner.AddComponent<AS.ActionSystemHost>();
            await _host.InitializeAsync(_settings.ActionSystem, new ATAssetLoader());
            await _host.PreloadAsync(_rootAction);
        }

        public bool Supports(int definitionId) => _settings.CharacterDefinitionId == definitionId;

        public UnityEngine.AnimationClip FindReplicatedClip(int definitionId, int actionId) =>
            Supports(definitionId) ? _settings.FindReplicatedClip(actionId) : null;

        public void Attach(GameObject model, int level)
        {
            Detach();
            var player = model.AddComponent<AS.ActionSystemPlayer>();
            _player = player;
            _movement = new MovementInput(player, () => _settings.Role.InputConfig);
            var tables = ConfigManager.Instance.Tables;
            _attributes = new PreviewAttributes(new RoleStatusDataProvider((cfg.ZZZ.CharacterId)_settings.Role.ID, tables), level);
            var services = new ActionServices(_attributes, new EntityDataModule(),
                id => tables.TbSkill.GetOrDefault(id), RouteEventBindings.ForPlayer(null, player), movement: _movement);
            _timelineServices = new NetworkActionTimelineServices(model.transform, _movement, _camera);
            _ = InitializePlayerAsync(player, services, _timelineServices);
        }

        private async Task InitializePlayerAsync(AS.ActionSystemPlayer player, ActionServices services,
            NetworkActionTimelineServices timelineServices)
        {
            try
            {
                await player.InitializeAsync(_rootAction, new AS.ActionPlayerInitializationOptions
                {
                    Services = services,
                    TimelineServiceProvider = timelineServices.Provide,
                    UpdateMode = AS.ActionSystemUpdateMode.External,
                    InputEnabled = false
                });
                if (ReferenceEquals(player, _player))
                {
                    player.Controller.Started += OnActionStarted;
                    GLog.Info(LogTags.Network, $"联机角色动作已就绪。根动作：{_rootAction.name}");
                }
            }
            catch (OperationCanceledException) when (!ReferenceEquals(player, _player))
            {
                // 网络角色离场时取消初始化。
            }
            catch (Exception error)
            {
                if (ReferenceEquals(player, _player))
                    GLog.Exception(LogTags.Network, error);
            }
        }

        private void OnActionStarted(AS.ActionSession session)
        {
            int actionId = session.Action.ID;
            if (_settings.FindReplicatedClip(actionId) != null)
                ReplicatedActionStarted?.Invoke(actionId);
        }

        public Vector2 Tick(float deltaTime, bool acceptsInput)
        {
            if (_player == null || !_player.IsInitialized) return Vector2.zero;
            if (_player.InputEnabled != acceptsInput)
            {
                _player.InputEnabled = acceptsInput;
                if (!acceptsInput) _player.Controller.PlayDefaultAction();
            }
            _movement.Tick(deltaTime);
            _attributes.Tick(deltaTime);
            _player.Tick(deltaTime);
            var direction = _timelineServices.GetInputDirection(withCamera: true);
            return new Vector2(direction.x, direction.z);
        }

        public void Detach()
        {
            var player = _player;
            _player = null;
            if (player != null)
            {
                if (player.Controller != null) player.Controller.Started -= OnActionStarted;
                player.Shutdown();
            }
            _movement?.Dispose();
            _movement = null;
            _timelineServices = null;
            _attributes = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Detach();
            if (_host != null) _host.Shutdown();
        }

        private sealed class PreviewAttributes : IAttributeResolver
        {
            private readonly AttributeSet _attributes = new();

            public PreviewAttributes(RoleStatusDataProvider provider, int level)
            {
                foreach (var attribute in provider.GetInitialAttributes(level))
                    _attributes.Register(attribute);
            }

            public float GetAttribute(AttributeId id) => _attributes.GetCurrent(id);
            public void ModifyAttribute(AttributeId id, float delta) => _attributes.Modify(id, delta);
            public bool HasAttribute(AttributeId id) => _attributes.Has(id);
            public void Tick(float deltaTime) => _attributes.Tick(deltaTime);
        }
    }
}
