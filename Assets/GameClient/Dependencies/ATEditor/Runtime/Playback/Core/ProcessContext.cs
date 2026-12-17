using System;
using System.Collections.Generic;
using UnityEngine;

namespace ATEditor
{
    public class LayerMaskState
    {
        public AvatarMask OriginalMask;
        public List<AvatarMask> ActiveOverrides = new List<AvatarMask>();
    }
    /// <summary>
    /// 播放上下文，为 Process 提供依赖注入：
    /// - 目标角色的 GameObject / Transform
    /// - 组件惰性缓存
    /// - 系统级清理注册（同 key 去重）
    /// </summary>
    public class ProcessContext
    {
        /// <summary>
        /// 目标角色
        /// </summary>
        public GameObject Owner { get; private set; }

        public event Action<string> OnTimelineMessage;

        public void SendTimelineMessage(string message)
        {
            OnTimelineMessage?.Invoke(message);
        }

        /// <summary>
        /// 目标角色的 Transform
        /// </summary>
        public Transform OwnerTransform { get; private set; }

        /// <summary>
        /// 当前播放模式
        /// </summary>
        public PlayMode PlayMode { get; private set; }

        /// <summary>
        /// 可选扩展数据（外部注入业务相关对象）
        /// </summary>
        public object UserData { get; set; }
        /// <summary>本次播放的请求元信息；与宿主 UserData 分离，在 Process 初始化前注入。</summary>
        public object PlaybackMetadata { get; internal set; }
        /// <summary>一次播放的身份；由 Runner 分配，不依赖可复用的动作 ID。</summary>
        public long PlaybackId { get; internal set; }
        /// <summary>重建播放位置时禁止生成战斗观察；与零 dt 的初次进入不同。</summary>
        public bool IsSeeking { get; internal set; }
        private float _presentationPlaySpeed = 1f;
        private bool _presentationPaused;
        /// <summary>
        /// 表现层播放速度变更事件（供动画、特效等需要即时响应顿帧/慢动作的表现层 Process 订阅）
        /// </summary>
        public event System.Action<float> OnPresentationSpeedChanged;

        public float PresentationPlaySpeed
        {
            get => _presentationPlaySpeed;
            set
            {
                if (!Mathf.Approximately(_presentationPlaySpeed, value))
                {
                    _presentationPlaySpeed = value;
                    OnPresentationSpeedChanged?.Invoke(_presentationPlaySpeed);
                }
            }
        }
        public float CurrentTime { get; set; } = 0f; // 当前时间轴时间
        public void SetPresentationPlayback(float scale, bool paused)
        {
            bool pauseChanged = _presentationPaused != paused;
            _presentationPaused = paused;
            PresentationPlaySpeed = scale;
        }
        
        /// <summary>
        /// 标识当前的执行上下文是否正处于被打断清理状态
        /// 供 Process 在 OnExit 时判断是自然结束还是被强制终止
        /// </summary>
        public bool IsInterrupted { get; set; } = false;

        public float? TransitionCrossfadeOverride { get; set; } = null;

        /// <summary>
        /// 当前播放的技能 ID（由 SkillRunner.Play 注入）
        /// </summary>
        public int SkillId { get; private set; }

        public void SetSkillId(int id) { SkillId = id; }
        
        /// <summary>
        /// 临时标记集合，供时间轴片段（如 SkipClip）查询外部状态
        /// </summary>
        public HashSet<string> Flags { get; private set; } = new HashSet<string>();
        
        // 单层字典，Key 为服务接口类型
        private Dictionary<Type, object> _services = new Dictionary<Type, object>();
        private Func<Type, GameObject, object> _serviceProvider; // 服务提供者（懒加载委托）
        // 组件缓存
        private Dictionary<Type, Component> _componentCache = new Dictionary<Type, Component>();
        // Mask托管栈
        private Dictionary<int, LayerMaskState> _layerMaskStates = new Dictionary<int, LayerMaskState>();

        // 系统级清理注册（同 key 去重）
        private Dictionary<string, Action> _cleanupActions = new Dictionary<string, Action>();
        private Dictionary<string, Action> _startActions = new Dictionary<string, Action>();
        private Dictionary<string, Action<float, float>> _tickActions = new Dictionary<string, Action<float, float>>();
        private Dictionary<string, Action<float, float>> _lateTickActions = new Dictionary<string, Action<float, float>>();
        private bool _startActionsExecuted;

        public ProcessContext(GameObject owner, PlayMode playMode, Func<Type, GameObject, object> serviceProvider = null)
        {
            Owner = owner;
            OwnerTransform = owner != null ? owner.transform : null;
            PlayMode = playMode;
            _serviceProvider = serviceProvider;
        }

        /// <summary>
        /// 获取组件（惰性查找 + 缓存）
        /// </summary>
        public T GetComponent<T>() where T : Component
        {
            var type = typeof(T);
            if (!_componentCache.TryGetValue(type, out var comp))
            {
                if (Owner != null)
                {
                    comp = Owner.GetComponentInChildren<T>();
                    if (comp != null)
                    {
                        _componentCache[type] = comp;
                    }
                }
            }
            return (T)comp;
        }
        public void PushLayerMask(int layerIndex, AvatarMask overrideMask)
        {
            if (overrideMask == null) return;

            var animHandler = GetService<IAnimationHandler>(); // 懒加载
            if (animHandler == null) return;

            if (!_layerMaskStates.TryGetValue(layerIndex, out var state))
            {
                // 第一次有 Clip 进入该层，记录原始 Mask
                state = new LayerMaskState();
                state.OriginalMask = animHandler.GetLayerMask(layerIndex);
                _layerMaskStates[layerIndex] = state;
            }

            // 入栈
            state.ActiveOverrides.Add(overrideMask);

            // 应用栈顶 Mask
            animHandler.SetLayerMask(layerIndex, overrideMask);
        }
        public void PopLayerMask(int layerIndex, AvatarMask overrideMask)
        {
            if (overrideMask == null) return;
            var animHandler = GetService<IAnimationHandler>();
            if (animHandler == null) return;

            if (_layerMaskStates.TryGetValue(layerIndex, out var state))
            {
                // 移除该 Mask（处理中间退出的情况）
                if (state.ActiveOverrides.Remove(overrideMask))
                {
                    // 重新计算应生效的 Mask
                    if (state.ActiveOverrides.Count > 0)
                    {
                        // 还有其他 Override，应用栈顶（List 最后一个）
                        var topMask = state.ActiveOverrides[state.ActiveOverrides.Count - 1];
                        animHandler.SetLayerMask(layerIndex, topMask);
                    }
                    else
                    {
                        // 栈空，恢复原始 Mask
                        animHandler.SetLayerMask(layerIndex, state.OriginalMask);

                        // 可选：清理 State，节省内存（下次进入重新获取 Original）
                        _layerMaskStates.Remove(layerIndex);
                    }
                }
            }
        }

        public void AddService<T>(T service)
        {
            if (service == null) return;
            _services[typeof(T)] = service;
        }

        /// <summary>只查看本次播放已使用的服务，外部通知不触发创建。</summary>
        public T GetCachedService<T>() where T : class =>
            _services.TryGetValue(typeof(T), out var service) ? service as T : null;

        public T GetService<T>() where T : class
        {
            var cached = GetCachedService<T>();
            if (cached != null) return cached;
            var type = typeof(T);

            // 尝试懒加载
            if (_serviceProvider != null)
            {
                var newService = _serviceProvider(type, Owner);
                if (newService != null && newService is T typedService)
                {
                    // 注册到缓存，下次直接获取
                    AddService<T>(typedService);
                    return typedService;
                }
            }
            return null;
        }

        public void RemoveService<T>()
        {
            _services.Remove(typeof(T));
        }
        /// <summary>
        /// 注册系统级清理操作（同 key 去重，后注册覆盖前注册）
        /// Process 在 OnEnable 中调用，Runner 结束时统一执行
        /// </summary>
        /// <param name="key">清理标识（如 "AnimComponent"），同类 Process 注册相同 key</param>
        /// <param name="cleanup">清理回调</param>
        public void RegisterCleanup(string key, Action cleanup)
        {
            if (string.IsNullOrEmpty(key) || cleanup == null) return;
            _cleanupActions[key] = cleanup;
        }

        /// <summary>
        /// 注册匿名系统级清理操作
        /// </summary>
        public void RegisterCleanup(Action cleanup)
        {
            if (cleanup == null) return;
            _cleanupActions[Guid.NewGuid().ToString()] = cleanup;
        }

        public void RegisterStartAction(string key, Action action)
        {
            if (string.IsNullOrEmpty(key) || action == null) return;
            _startActions[key] = action;
        }

        public void UnregisterStartAction(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _startActions.Remove(key);
        }

        public void RegisterTickAction(string key, Action<float, float> action)
        {
            if (string.IsNullOrEmpty(key) || action == null) return;
            _tickActions[key] = action;
        }

        public void UnregisterTickAction(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _tickActions.Remove(key);
        }

        public void RegisterLateTickAction(string key, Action<float, float> action)
        {
            if (string.IsNullOrEmpty(key) || action == null) return;
            _lateTickActions[key] = action;
        }

        public void UnregisterLateTickAction(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            _lateTickActions.Remove(key);
        }

        /// <summary>
        /// 执行所有注册的系统级清理（Runner 结束时调用）
        /// </summary>
        internal void ExecuteCleanups()
        {
            foreach (var action in _cleanupActions.Values)
            {
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    ATLog.Error($"[ProcessContext] 执行系统清理时发生异常: {ex}");
                }
            }
            _cleanupActions.Clear();
            _startActions.Clear();
            _tickActions.Clear();
            _lateTickActions.Clear();
            _startActionsExecuted = false;
        }

        internal void ExecuteStartActionsOnce()
        {
            if (_startActionsExecuted) return;
            foreach (var action in _startActions.Values)
            {
                action?.Invoke();
            }
            _startActionsExecuted = true;
        }

        internal void ExecuteTickActions(float currentTime, float deltaTime)
        {
            foreach (var action in _tickActions.Values)
            {
                action?.Invoke(currentTime, deltaTime);
            }
        }

        internal void ExecuteLateTickActions(float currentTime, float deltaTime)
        {
            foreach (var action in _lateTickActions.Values)
            {
                action?.Invoke(currentTime, deltaTime);
            }
        }

        /// <summary>
        /// 清空组件缓存和清理注册
        /// </summary>
        internal void Clear()
        {
            ExecuteCleanups();
            _services.Clear();
            _componentCache.Clear();
            _layerMaskStates.Clear();
            Flags.Clear();
            PlaybackMetadata = null;
        }
    }
}
