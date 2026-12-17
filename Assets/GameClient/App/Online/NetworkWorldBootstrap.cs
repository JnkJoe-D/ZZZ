using System;
using System.Collections;
#if UNITY_EDITOR
using System.IO;
using System.Text;
#endif
using Cinemachine;
using Game.Framework;
using Game.GamePlay.Online;
using Game.Online.Motion;
using Game.Presentation;
using Game.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using YooAsset;
using LegacyInput = UnityEngine.Input;

namespace Game.App
{
    /// <summary>联机场景的组合入口。控制、世界连接和界面随场景释放。</summary>
    public sealed class NetworkWorldBootstrap : MonoBehaviour
    {
        [SerializeField] private ResourceConfig _resourceConfig;
        [SerializeField] private Material _worldMaterial;
        [SerializeField] private Camera _sceneCamera;
        [SerializeField] private CinemachineVirtualCamera _followCameraPrefab;
        [SerializeField] private bool _enableActionPilot;
        [SerializeField] private bool _enableCharacterPilot;
        [SerializeField] private OnlinePartySettings _partySettings;
        private OnlinePartyRuntime _party;
        [SerializeField] private int _controlPort = 33333;
        [SerializeField] private string _tlsHostName = "localhost";
        [SerializeField, Tooltip("仅供本机开发。留空时由系统信任链校验证书。")]
        private string _developmentCertificateSha256 = string.Empty;

        private OnlineSession _session;
        private OnlineWorldSession _world;
        private OnlineWorldView _worldView;
        private OnlineWorldHud _hud;
        private OnlineActionPilot _actionPilot;
        private OnlineAuthorityActions _authorityActions;
        private OnlineAuthorityInput _authorityInput;
        private OnlineCharacterPilot _characterPilot;
        private int _authorityInputDefinitionId;
        private AssetHandle _hudFont;
        private AssetHandle _characterPresentation;
        private AssetHandle _actionPilotSettings;
        private AssetHandle _actionPack;
        private AssetHandle _actionManifest;
        private OnlineWorldCompatibility _worldCompatibility;
        private bool _loggedIn;
        private bool _showingRoster;
        private bool _cursorCaptured;
        private bool _ownsResources;
        private bool _stopping;
        private string _startupError;

        private IEnumerator Start()
        {
            if (EventSystem.current == null)
            {
                gameObject.AddComponent<EventSystem>();
                gameObject.AddComponent<StandaloneInputModule>();
            }

            if (_enableActionPilot && (_sceneCamera == null || _followCameraPrefab == null))
            {
                _startupError = "联机动作场景缺少主相机或第三人称虚拟相机。";
                yield break;
            }

            var camera = _sceneCamera != null ? _sceneCamera : gameObject.AddComponent<Camera>();
            if (!_enableActionPilot)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.09f, 0.12f, 0.16f);
                camera.orthographic = true;
                camera.orthographicSize = 12;
            }
            if (_worldMaterial == null)
            {
                _startupError = "联机场景缺少世界材质。";
                yield break;
            }
            var resources = ResourceManager.Instance;
            if (_resourceConfig == null || resources.IsInitialized)
            {
                _startupError = "联机场景需要独立启动并绑定资源包配置。";
                yield break;
            }

            _ownsResources = true;
            yield return resources.InitializeAsync(_resourceConfig, this);
            if (!resources.IsInitialized)
            {
                _startupError = "联机资源初始化失败，请检查 YooAsset 内置包。";
                yield break;
            }

            _hudFont = resources.OpenAssetAsync<TMP_FontAsset>(OnlineWorldHud.FontAddress);
            yield return _hudFont;
            if (_hudFont.Status != EOperationStatus.Succeed || !(_hudFont.AssetObject is TMP_FontAsset font))
            {
                _startupError = "联机界面字体加载失败，请检查 YooAsset 内置包。";
                yield break;
            }

            var args = Environment.GetCommandLineArgs();
            bool characterPilot = _partySettings == null && _enableActionPilot &&
                (_enableCharacterPilot || Array.IndexOf(args, "-online-world-character-pilot") >= 0);
            var editorConnection = ReadEditorConnection(characterPilot);
            OnlineCharacterPresentation characters;
            if (_partySettings != null)
            {
                characters = null;
                _worldCompatibility = OnlineWorldCompatibility.ForParty(_partySettings.Catalog);
            }
            else if (characterPilot)
            {
                _characterPilot = new OnlineCharacterPilot();
                yield return _characterPilot.Prepare(resources);
                _startupError = _characterPilot.Failure;
                if (_startupError != null) yield break;
                characters = _characterPilot.Presentation;
                _worldCompatibility = _characterPilot.Compatibility;
            }
            else
            {
                _characterPresentation = resources.OpenAssetAsync<OnlineCharacterPresentation>(OnlineCharacterPresentation.Address);
                yield return _characterPresentation;
                characters = _characterPresentation.AssetObject as OnlineCharacterPresentation;
                if (characters == null)
                {
                    if (_enableActionPilot)
                    {
                        _startupError = "联机动作试点缺少角色模型配置。";
                        yield break;
                    }
                    GLog.Warning(LogTags.Network, "联机角色表现配置加载失败，将使用胶囊代理。");
                }
                if (_enableActionPilot)
                {
                    int schema = Array.IndexOf(args, "-online-world-combat-pilot") >= 0 ? OnlineWorldCompatibility.CombatSchema :
                        Array.IndexOf(args, "-online-world-action-pilot") >= 0 ? OnlineWorldCompatibility.MovementSchema : editorConnection.Schema;
                    yield return PrepareActionPilot(resources, characters, camera.transform, schema);
                    if (_startupError != null) yield break;
                }
            }

            if (_partySettings == null)
                _worldView = new OnlineWorldView(camera, _worldMaterial, characters, _actionPilot,
                    _enableActionPilot ? _followCameraPrefab : null, _authorityActions, _characterPilot?.Actions, _characterPilot?.AimRange);
            _hud = new OnlineWorldHud(transform, font, () => ShowRoster(!_showingRoster), _partySettings != null);
            UIManager.Instance.Initialize(this);
            _session = new OnlineSession(_tlsHostName, _controlPort, ReadDevelopmentPin(args, editorConnection.CertificatePin));
            bool enablePrediction = Array.IndexOf(args, "-online-no-move-prediction") < 0;
            Func<int, OnlineMotionCatalog> selectMotion = _characterPilot != null ? _characterPilot.FindMotion : null;
            _world = new OnlineWorldSession(_session, _worldCompatibility, _authorityActions?.Motion, enablePrediction, selectMotion);
            if (_partySettings != null)
            {
                var damage = _hud.AttachDamageNumbers(_partySettings.DamageAtlas, _partySettings.DamageMetrics);
                _party = new OnlinePartyRuntime(gameObject, _partySettings, _world, _sceneCamera, damage);
                Canvas.preWillRenderCanvases += RefreshEnemyHud;
                var preparation = _party.PrepareAsync();
                while (!preparation.IsCompleted) yield return null;
                if (!preparation.IsCompletedSuccessfully)
                {
                    _startupError = preparation.Exception?.GetBaseException().Message ?? "联机队伍初始化已取消。";
                    GLog.Error(LogTags.Network, _startupError);
                    yield break;
                }
            }
            if (_actionPilot != null) _actionPilot.ReplicatedActionStarted += _world.SendAction;
            if (_authorityInput != null) SubscribeAuthorityInput();
            _session.Changed += OnSessionChanged;
            UIManager.Instance.Open<OnlineLoginModule>(_session);
        }

        private IEnumerator PrepareAuthority(ResourceManager resources, OnlineActionPilotSettings settings, Transform camera, int schema)
        {
            bool combat = schema == OnlineWorldCompatibility.CombatSchema;
            _actionPack = resources.OpenAssetAsync<TextAsset>(combat ? OnlineWorldCompatibility.CombatPayloadAddress : OnlineWorldCompatibility.PayloadAddress);
            _actionManifest = resources.OpenAssetAsync<TextAsset>(combat ? OnlineWorldCompatibility.CombatManifestAddress : OnlineWorldCompatibility.ManifestAddress);
            yield return _actionPack;
            yield return _actionManifest;
            var payload = _actionPack.AssetObject as TextAsset;
            try
            {
                if (!OnlineWorldCompatibility.TryReadPack(payload, _actionManifest.AssetObject as TextAsset,
                        out _worldCompatibility, out _startupError, schema))
                    yield break;

                _authorityActions = new OnlineAuthorityActions(payload.text, settings, combat);
                _authorityInput = new OnlineAuthorityInput(settings.ActionSystem, camera, combat, _authorityActions.Motion.SupportsEvade);
            }
            catch (Exception error)
            {
                GLog.Exception(LogTags.Network, error);
                _startupError = "联机权威播放装配失败，请查看控制台。";
            }
            finally { ReleaseActionPack(); }
        }

        private void ReleaseActionPack()
        {
            if (_actionPack?.IsValid == true) _actionPack.Release();
            if (_actionManifest?.IsValid == true) _actionManifest.Release();
            _actionPack = null;
            _actionManifest = null;
        }

        private IEnumerator PrepareActionPilot(ResourceManager resources, OnlineCharacterPresentation characters,
            Transform cameraTransform, int schema)
        {
            _actionPilotSettings = resources.OpenAssetAsync<OnlineActionPilotSettings>(OnlineActionPilotSettings.Address);
            yield return _actionPilotSettings;
            if (_actionPilotSettings.AssetObject is not OnlineActionPilotSettings settings ||
                characters.Find(settings.CharacterDefinitionId)?.Model == null)
            {
                _startupError = "联机动作试点的角色配置不完整。";
                yield break;
            }

            if (schema != 0)
            {
                yield return PrepareAuthority(resources, settings, cameraTransform, schema);
                yield break;
            }

            _actionPilot = new OnlineActionPilot(gameObject, settings, cameraTransform);
            var preparation = _actionPilot.PrepareAsync();
            while (!preparation.IsCompleted) yield return null;
            if (preparation.IsCompletedSuccessfully) yield break;
            if (preparation.Exception != null) GLog.Exception(LogTags.Network, preparation.Exception);
            _startupError = "联机动作预加载失败，请查看控制台。";
        }

        private void Update()
        {
            if (_session == null) return;
            _session.PollConnection();
            RefreshCharacterPilotInput();

            bool canReadInput = _loggedIn && Application.isFocused;
            if (canReadInput)
            {
                if (LegacyInput.GetKeyDown(KeyCode.Tab))
                    ShowRoster(!_showingRoster);
                if (LegacyInput.GetKeyDown(KeyCode.F5) && _world.Failure != null)
                {
                    ShowRoster(false);
                    _ = _world.EnterAsync();
                }
            }

            float deltaTime = Time.unscaledDeltaTime;
            bool canMove = _world.IsInWorld && !_showingRoster && canReadInput &&
                           !UIManager.Instance.IsOpen<MessageBoxModule>();
            SetGameplayCursor(canMove);
            var movement = Vector2.zero;
            if (_authorityInput != null)
            {
                if (!canMove) _world.SendMoveEdge(false, 0, 0);
                _authorityInput.SetEnabled(canMove);
                movement = _authorityInput.Direction;
            }
            else if (_actionPilot != null)
                movement = _actionPilot.Tick(deltaTime, canMove);
            else if (canMove && _characterPilot == null && _party == null)
            {
                movement.x = (LegacyInput.GetKey(KeyCode.D) ? 1 : 0) - (LegacyInput.GetKey(KeyCode.A) ? 1 : 0);
                movement.y = (LegacyInput.GetKey(KeyCode.W) ? 1 : 0) - (LegacyInput.GetKey(KeyCode.S) ? 1 : 0);
                movement = Vector2.ClampMagnitude(movement, 1);
            }
            var raw = _authorityInput?.RawDirection ?? Vector2.zero;
            _world.Tick(movement.x, movement.y, raw.x, raw.y);
            _party?.Tick(canMove);
            _worldView?.Render(_world, deltaTime, _session.Roster?.ActiveCharacter, canMove);
            if (_loggedIn)
                _hud.Refresh(_world);
        }

        private void SetGameplayCursor(bool capture)
        {
            if (_cursorCaptured == capture) return;
            _cursorCaptured = capture;
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) SetGameplayCursor(false);
        }

        private void OnDisable() => SetGameplayCursor(false);

        private void RefreshCharacterPilotInput()
        {
            if (_characterPilot == null || _authorityInputDefinitionId == _world.LocalCharacterDefinitionId)
                return;

            ReleaseAuthorityInput();
            int definitionId = _world.LocalCharacterDefinitionId;
            if (definitionId == 0) return;

            try
            {
                _authorityInput = _characterPilot.CreateInput(definitionId, _sceneCamera.transform);
                _authorityInputDefinitionId = definitionId;
                SubscribeAuthorityInput();
            }
            catch (Exception error)
            {
                GLog.Exception(LogTags.Network, error);
                _startupError = "联机角色输入装配失败，请查看控制台。";
                _world.Leave();
            }
        }

        private void SubscribeAuthorityInput()
        {
            _authorityInput.Edge += SendMovementEdge;
            _authorityInput.MoveSemantic += SendMovementSemantic;
            _authorityInput.Strike += SendStrike;
            _authorityInput.Evade += SendEvade;
        }

        private void ReleaseAuthorityInput()
        {
            if (_authorityInput == null) return;
            _authorityInput.Edge -= SendMovementEdge;
            _authorityInput.MoveSemantic -= SendMovementSemantic;
            _authorityInput.Strike -= SendStrike;
            _authorityInput.Evade -= SendEvade;
            _authorityInput.Dispose();
            _authorityInput = null;
            _authorityInputDefinitionId = 0;
        }

        private void SendMovementEdge(bool pressed, Vector2 direction)
        {
            if (!pressed || (!_showingRoster && Application.isFocused))
            {
                var raw = _authorityInput.RawDirection;
                _world.SendMoveEdge(pressed, direction.x, direction.y, raw.x, raw.y);
            }
        }

        private void SendMovementSemantic(WorldMoveIntentKind kind, Vector2 direction)
        {
            if (_showingRoster || !Application.isFocused) return;
            var raw = _authorityInput.RawDirection;
            _world.SendMoveSemantic(kind, direction.x, direction.y, raw.x, raw.y);
        }

        private void SendStrike()
        {
            if (!_showingRoster && Application.isFocused)
                _world.SendStrike(_worldView.GetPresentedAction(_world.LocalEntityId));
        }

        private void SendEvade(bool pressed, bool startsAction)
        {
            if (!startsAction || (!_showingRoster && Application.isFocused))
                _world.SendEvade(pressed, startsAction);
        }

        private void OnGUI()
        {
            if (_startupError != null)
                GUI.Box(new Rect(12, 12, 520, 36), _startupError);
        }

        private void OnSessionChanged()
        {
            var loggedIn = _session.Roster != null;
            if (loggedIn == _loggedIn) return;
            _loggedIn = loggedIn;
            _hud.SetVisible(loggedIn);

            if (loggedIn)
            {
                UIManager.Instance.Close<OnlineLoginModule>();
                _ = _world.EnterAsync();
            }
            else
            {
                _world.Leave();
                ShowRoster(false);
                UIManager.Instance.Open<OnlineLoginModule>(_session);
                if (!string.IsNullOrEmpty(_session.ConnectionFailure))
                    OnlinePanelFeedback.Show(_session.ConnectionFailure);
            }
        }

        private void ShowRoster(bool visible)
        {
            if (visible == _showingRoster) return;
            _showingRoster = visible;
            _hud.SetRosterVisible(visible);
            if (visible)
                UIManager.Instance.Open<OnlineRosterModule>(_session);
            else
                UIManager.Instance.Close<OnlineRosterModule>();
        }

        private string ReadDevelopmentPin(string[] arguments, string editorPin)
        {
            var index = Array.IndexOf(arguments, "-online-dev-cert-sha256");
            return index >= 0 && index + 1 < arguments.Length
                ? arguments[index + 1]
                : editorPin ?? _developmentCertificateSha256;
        }

        private (int Schema, string CertificatePin) ReadEditorConnection(bool characterPilot)
        {
#if UNITY_EDITOR
            if (!_enableActionPilot || !string.Equals(_tlsHostName, "localhost", StringComparison.OrdinalIgnoreCase))
                return default;

            var file = _partySettings != null ? "NetworkActionWorld.local.json" :
                characterPilot ? "NetworkActionDemoE02.local.json" : "NetworkActionDemo.local.json";
            var path = Path.Combine(Application.dataPath, "..", "UserSettings", file);
            if (!File.Exists(path)) return default;

            try
            {
                var settings = JsonUtility.FromJson<EditorConnectionSettings>(File.ReadAllText(path, Encoding.UTF8));
                if (settings == null || settings.controlPort != _controlPort) return default;
                bool validSchema = _partySettings != null ? settings.actionSchema == 3 : characterPilot
                    ? settings.actionSchema == OnlineWorldCompatibility.CharacterPilotMode
                    : settings.actionSchema == OnlineWorldCompatibility.MovementSchema ||
                      settings.actionSchema == OnlineWorldCompatibility.CombatSchema;
                if (validSchema && !string.IsNullOrWhiteSpace(settings.certificateSha256))
                    return (settings.actionSchema, settings.certificateSha256.Trim());

                GLog.Warning(LogTags.Network, "本机联机配置缺少有效的动作模式或证书指纹。");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                GLog.Warning(LogTags.Network, $"读取本机联机配置失败，{error.Message}");
            }
#endif
            return default;
        }

#if UNITY_EDITOR
        [Serializable]
        private sealed class EditorConnectionSettings
        {
            public int controlPort;
            public int actionSchema;
            public string certificateSha256;
        }
#endif

        // 退出时先关闭使用包资源的对象，避免等到 Unity 销毁对象后才清理。
        private void OnApplicationQuit() => Shutdown();
#if UNITY_EDITOR
        [SerializeField, Tooltip("Play Mode 选中本对象，显示前台角色朝向和连携镜头数据。")]
        private bool _showChainDiagnostics;

        private void OnDrawGizmosSelected()
        {
            if (_showChainDiagnostics && Application.isPlaying) _party?.DrawChainDiagnostics();
        }

        private void LateUpdate() => _party?.SampleMotionTrace();
#endif

        // 等 Cinemachine 完成本帧相机更新，再确定世界浮标的朝向和位置。
        private void RefreshEnemyHud()
        {
            bool cinematic = BattleCinematic.OwnsViewport;
            _hud.SetCinematic(cinematic);
            if (!cinematic && _loggedIn && !_showingRoster && _sceneCamera != null)
                _party.RefreshEnemyHud(_hud, _sceneCamera);
            else
                _hud.HideEnemy();
        }

        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            if (_stopping) return;
            _stopping = true;
            Canvas.preWillRenderCanvases -= RefreshEnemyHud;
            SetGameplayCursor(false);
            StopAllCoroutines();
            if (_session != null)
            {
                _session.Changed -= OnSessionChanged;
                if (_actionPilot != null) _actionPilot.ReplicatedActionStarted -= _world.SendAction;
                ReleaseAuthorityInput();
                _party?.Dispose();
                _world.Dispose();
                _session.Dispose();
                _session = null;
                UIManager.Instance.Shutdown();
            }

            _worldView?.Dispose();
            ReleaseAuthorityInput();
            _characterPilot?.Dispose();
            _authorityActions?.Dispose();
            _actionPilot?.Dispose();
            _hud?.Dispose();
            ReleaseActionPack();
            if (_actionPilotSettings?.IsValid == true)
                _actionPilotSettings.Release();
            if (_characterPresentation?.IsValid == true)
                _characterPresentation.Release();
            if (_hudFont?.IsValid == true)
                _hudFont.Release();
            if (_ownsResources)
                ResourceManager.Instance.Shutdown();
        }
    }
}
