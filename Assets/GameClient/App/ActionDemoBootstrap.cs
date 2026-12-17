// 复制整理第四批启动组合，使用正式新动作配置；原战斗、队伍、AI 与表现服务继续复用。
using System.Collections;
 
using Game.Framework;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;

using Game.UI;
using UnityEngine;

namespace Game.App
{
    /// <summary>
    /// 正式动作 Demo 的初始化／关闭组合，不承担玩法和时间轴逻辑。
    /// </summary>
    public class ActionDemoBootstrap : MonoBehaviour
    {
        [Header("Resource Config")]
        [SerializeField] private ResourceConfig _resourceConfig;
        [SerializeField] private global::ActionSystem.ActionSystemConfig _systemConfig;
        private global::ActionSystem.ActionSystemHost _host;
        private bool _ownsTeam;
        private static ActionDemoBootstrap _current;
        private bool _ownsServices;
        private bool _stopping;
        private WaveManager _waveManager;
        private readonly BattleHudMask _cinematicMask = new();
        public bool IsReady { get; private set; }

        [Header("Demo 内容")]
        [SerializeField] private TeamConfigAsset _partyConfig;
        [SerializeField] private MonsterConfigAsset _monsterConfig;
        [SerializeField] private Transform _spawnPoint;

        public bool IsSpawnCompleted { get; private set; }
        public bool IsSpawnSucceeded { get; private set; }

        private void Start()
        {
            if (_current != null || global::ActionSystem.ActionSystemHost.Current != null)
            {
                GLog.Error(nameof(ActionDemoBootstrap), "ActionDemo 不能与其他启动入口同时运行。");
                enabled = false;
                return;
            }
            _current = this;
            _ownsServices = true;
            var tm = TimeManager.Instance; // 初始化单例
            StartCoroutine(Guard(InitializeSequence()));
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
            Application.targetFrameRate = 60;
        }

        private void Update()
        {
            if (!_ownsServices || _stopping) return;
            TimeManager.Instance?.Update();
            EventCenter.FlushPending();

            if (GameCameraManager.Instance != null)
            {
                float uiDelta = Time.unscaledDeltaTime * (TimeManager.Instance != null ? TimeManager.Instance.FinalUIScale : 1f);
                GameCameraManager.Instance.Update(uiDelta);
            }
        }

        private IEnumerator SpawnRoutine()
        {
            yield return new WaitForLogicSeconds(0.5f);

            IsSpawnCompleted = false;
            IsSpawnSucceeded = false;

            if (_partyConfig == null || _monsterConfig == null)
            {
                IsSpawnCompleted = true;
                GLog.Error(LogTags.Player, "正式队伍或怪物配置缺失。");
                Shutdown();
                yield break;
            }

            Vector3 pos = _spawnPoint != null ? _spawnPoint.position : Vector3.zero;
            Quaternion rot = _spawnPoint != null ? _spawnPoint.rotation : Quaternion.identity;

            GLog.Info(LogTags.Player, "Requesting CharacterManager to spawn controllable role or party...");
            var spawnTask = TeamManager.Instance.InitializePartyAsync(_partyConfig, pos, rot);

            while (!spawnTask.IsCompleted)
            {
                yield return null;
            }

            IsSpawnCompleted = true;
            IsSpawnSucceeded = !spawnTask.IsFaulted && !spawnTask.IsCanceled && spawnTask.Result != null;

            if (spawnTask.IsFaulted)
            {
                GLog.Exception(nameof(ActionDemoBootstrap), spawnTask.Exception);
                Shutdown();
            }
            else if (!IsSpawnSucceeded)
            {
                GLog.Warning(LogTags.Player, "Character spawn completed without returning a valid RoleEntity.");
                Shutdown();
            }
            else
            {
                UIManager.Instance.Open<StatusPanelModule>();
                UIManager.Instance.Open<SkillBtnModule>();
                Canvas.preWillRenderCanvases += RefreshBattleHud;
                // 成员真正就绪后才开放 F1；沿用原波次管理器。
                _waveManager = GetComponent<WaveManager>() ?? gameObject.AddComponent<WaveManager>();
                _waveManager.TestMonsterConfig = _monsterConfig;
                _waveManager.TestSpawnPoint = _spawnPoint;
                IsReady = true;
                GLog.Info(LogTags.Player, "[ActionDemo] 队伍和动作已就绪，UI 与刷怪入口已开放。");
            }
        }

        private IEnumerator InitializeSequence()
        {
            GLog.Info(nameof(ActionDemoBootstrap), "===== Game Start =====");

            GlobalPoolManager.Initialize();
            GLog.Info(nameof(ActionDemoBootstrap), "[1/9] Pool ... OK");
            yield return null;

            FSMManager.Instance.Initialize();
            GLog.Info(nameof(ActionDemoBootstrap), "[2/11] FSM ... OK");

            UIManager.Instance.Initialize(this);
            GLog.Info(nameof(ActionDemoBootstrap), "[4/11] UI ... OK");
            yield return null;

            yield return StartCoroutine(ResourceManager.Instance.InitializeAsync(_resourceConfig, this));
            if (!ResourceManager.Instance.IsInitialized)
            {
                GLog.Error(nameof(ActionDemoBootstrap), "ResourceManager initialization failed.");
                Shutdown();
                yield break;
            }
            GLog.Info(nameof(ActionDemoBootstrap), "[4/9] Assets ... OK");

            var configMgrTask = ConfigManager.Instance.InitializeAsync();
            while (!configMgrTask.IsCompleted)
            {
                yield return null;
            }
            if (configMgrTask.IsFaulted) throw configMgrTask.Exception;
            if (configMgrTask.IsCanceled) throw new System.OperationCanceledException("配置初始化已取消。");
            GLog.Info(nameof(ActionDemoBootstrap), "[5/9] Config ... OK");
            yield return null;

            _host = gameObject.AddComponent<global::ActionSystem.ActionSystemHost>();
            var hostTask = _host.InitializeAsync(_systemConfig, new ATAssetLoader());
            while (!hostTask.IsCompleted) yield return null;
            if (hostTask.IsFaulted) throw hostTask.Exception;
            if (hostTask.IsCanceled) throw new System.OperationCanceledException("总控初始化已取消。");

            GLog.Info(nameof(ActionDemoBootstrap), "[6/9] Lua ... (TODO: XLua)");

            AudioManager.Instance.Initialize();
            GLog.Info(nameof(ActionDemoBootstrap), "[7/9] System Audio ... OK");

            SceneManager.Instance.Initialize(this);
            GLog.Info(nameof(ActionDemoBootstrap), "[8/10] Scene ... OK");

            Game.GamePlay.InputManager.Instance.Initialize();
            GLog.Info(nameof(ActionDemoBootstrap), "[9/11] Input ... OK");

            GameCameraManager.Instance.Initialize();
            Game.Presentation.TeamCameraPresenter.Instance.Initialize();
            Game.Presentation.VFX.CrossFlash.CrossFlashManager.Instance.Initialize();
            PerfectEvadeFeedback.Prepare();
            EventCenter.Subscribe<PerfectEvadeTriggeredEvent>(PerfectEvadeFeedback.Confirm);

            Game.GamePlay.TeamManager.Instance.Initialize();
            _ownsTeam = true;
            Game.GamePlay.TeamManager.Instance.ConfigureActionAccess(
                new PartyActionAccess(_host), Game.GamePlay.ActionSystemIntegration.Party.ActionPartyPipeline.Create());
            Game.GamePlay.MonsterManager.Instance.Initialize();
            Game.UI.MonsterStatusUIManager.Instance.Initialize();

            yield return SpawnRoutine();
        }

        private IEnumerator Guard(IEnumerator routine)
        {
            while (!_stopping)
            {
                object next;
                try { if (!routine.MoveNext()) yield break; next = routine.Current; }
                catch (System.Exception error) { GLog.Exception(nameof(ActionDemoBootstrap), error); Shutdown(); yield break; }
                if (next is IEnumerator nested) yield return Guard(nested);
                else yield return next;
            }
        }

        private void RefreshBattleHud()
        {
            bool cinematic = Game.Presentation.BattleCinematic.OwnsViewport;
            _cinematicMask.Refresh(cinematic);
            if (!cinematic) return;
            foreach (var panel in MonsterStatusUIManager.Instance.ActiveModules.Values)
                _cinematicMask.MaskPanel(panel);
        }

        private void Shutdown()
        {
            if (!_ownsServices || _stopping) return;
            _stopping = true;
            EventCenter.Unsubscribe<PerfectEvadeTriggeredEvent>(PerfectEvadeFeedback.Confirm);
            Game.Presentation.CombatFeedbackLens.Cancel();
            Canvas.preWillRenderCanvases -= RefreshBattleHud;
            _cinematicMask.Refresh(false);
            IsReady = false;
            StopAllCoroutines();
            if (_waveManager != null) { _waveManager.StopAllCoroutines(); _waveManager.enabled = false; }
            UIManager.Instance.Shutdown();
            if (_ownsTeam) Game.GamePlay.TeamManager.Instance.Shutdown();
            Game.UI.MonsterStatusUIManager.Instance?.Shutdown();
            Game.GamePlay.MonsterManager.Instance?.Shutdown();
            Game.Presentation.TeamCameraPresenter.Instance?.Shutdown();
            Game.Presentation.VFX.CrossFlash.CrossFlashManager.Instance?.Shutdown();
            _host?.Shutdown();
            InputManager.Instance.Shutdown();
            GameCameraManager.Instance?.Shutdown();
            SceneManager.Instance?.Shutdown();
            AudioManager.Instance?.Shutdown();
            FSMManager.Instance?.Shutdown();
            SpawnObjectManager.EndSession();
            GlobalPoolManager.DisposeAll();
            ResourceManager.Instance?.Shutdown();
            if (_current == this) _current = null;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
        private void OnDestroy() => Shutdown();
    }
}
