using System;
using System.Collections.Generic;

namespace ATEditor
{
    /// <summary>
    /// 动作播放器核心：驱动 Process 生命周期的状态机
    /// 纯 C# 类（不继承 MonoBehaviour），支持区间扫描、事件订阅、Seek、三层清理
    /// </summary>
    public sealed class ActionRunner
    {
        private static long _nextPlaybackId;
        /// <summary>
        /// 播放状态
        /// </summary>
        public enum State
        {
            None,
            Playing,
            Paused,
            Prepared
        }

        // ─── 公开状态 ───

        /// <summary>
        /// 当前播放状态
        /// </summary>
        public State CurrentState { get; private set; } = State.None;
        
        /// <summary>
        /// 获取当前所有 Process 实例（供编辑器查看状态）
        /// </summary>
        public IReadOnlyList<ProcessInstance> ActiveProcesses => processes;

        /// <summary>
        /// 当前播放时间（秒）
        /// </summary>
        public float CurrentTime { get; private set; }

        /// <summary>
        /// 当前播放的时间轴
        /// </summary>
        public ActionTimeline Timeline { get; private set; }

        /// <summary>
        /// 动画完成/循环时的残差时间（当前时间 - 总时长），供切招时传递时间补偿
        /// </summary>
        public float OvershootTime { get; private set; }

        // ─── 事件 ───

        /// <summary>
        /// 播放开始时触发
        /// </summary>
        public event Action OnStart;

        /// <summary>
        /// 自然播放完毕或 Stop() 时触发
        /// </summary>
        public event Action OnComplete;

        /// <summary>
        /// 被新技能打断时触发（在旧技能清理后、新技能开始前）
        /// </summary>
        public event Action OnInterrupt;

        /// <summary>
        /// 暂停时触发
        /// </summary>
        public event Action OnPause;

        /// <summary>
        /// 恢复时触发
        /// </summary>
        public event Action OnResume;

        /// <summary>
        /// 循环播放一轮完成时触发
        /// </summary>
        public event Action OnLoopComplete;

        /// <summary>
        /// 每帧触发，参数为当前时间
        /// </summary>
        public event Action<float> OnTick;

        // ─── 内部 ───

        private PlayMode playMode;
        private ProcessContext context;
        public ProcessContext Context => context;
        private List<ProcessInstance> processes = new List<ProcessInstance>();
        private List<ProcessInstance> activeProcesses = new List<ProcessInstance>();
        
        private bool _isTicking = false;
        private float? _pendingSeekTime = null;
        private float _pendingSeekDelta = 0f;
        /// <summary>
        /// Process 实例与其运行状态的绑定
        /// </summary>
        /// <summary>
        /// Process 实例与其运行状态的绑定
        /// </summary>
        public struct ProcessInstance : IEquatable<ProcessInstance>
        {
            public IProcess process;
            public ClipBase clip;
            public bool isActive;

            public bool Equals(ProcessInstance other)
            {
                return ReferenceEquals(process, other.process) && ReferenceEquals(clip, other.clip);
            }

            public override bool Equals(object obj)
            {
                return obj is ProcessInstance other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(process, clip);
            }

            public static bool operator ==(ProcessInstance left, ProcessInstance right) => left.Equals(right);
            public static bool operator !=(ProcessInstance left, ProcessInstance right) => !left.Equals(right);
        }

        public ActionRunner(PlayMode mode)
        {
            playMode = mode;
        }

        /// <summary>
        /// 预热 Context（供编辑器静态预览等非播放状态使用，clipsDrawer能静态访问context的自定义服务以实时预览部分效果）
        /// </summary>
        public void PrewarmContext(ProcessContext initialContext)
        {
            this.context = initialContext;
        }

        // ─── 播放控制 ───

        /// <summary>
        /// 开始播放（如正在播放或暂停则先打断旧技能）
        /// </summary>
        public void Play(ActionTimeline timeline, ProcessContext context,float startTime = 0f)
        {
            Prepare(timeline, context, startTime);
            BeginPrepared();
        }

        /// <summary>建立 Process/服务，但不执行开始事件、OnEnter 或首帧。</summary>
        public void Prepare(ActionTimeline timeline, ProcessContext context, float startTime = 0f)
        {
            if (CurrentState != State.None)
            {
                InterruptInternal();
            }
            this.Timeline = timeline;
            this.context = context;
            this.context.IsInterrupted = false; // 重置打断状态
            this.context.SetPresentationPlayback(this.context.PresentationPlaySpeed, false);
            this.context.PlaybackId = System.Threading.Interlocked.Increment(ref _nextPlaybackId);
            this.context.SetSkillId(timeline.Id); // 注入技能标识
            CurrentTime = startTime < 0f ? 0f : (startTime > Timeline.Duration ? Timeline.Duration : startTime);
            CurrentState = State.Prepared;

            BuildProcesses();

            foreach (var inst in processes)
            {
                inst.process.OnEnable();
            }
        }

        public void BeginPrepared()
        {
            if (CurrentState != State.Prepared) return;
            var timeline = Timeline;
            CurrentState = State.Playing;
            this.context.ExecuteStartActionsOnce();

            DispatchTimelineEvents(Timeline.beforePlayEvents);
            if (CurrentState != State.Playing || Timeline != timeline)
            {
                return;
            }

            OnStart?.Invoke();

            Tick(0f); //保证开始时间为0的片段能第一时间进入
        }

        /// <summary>
        /// 暂停播放
        /// </summary>
        public void Pause()
        {
            if (CurrentState != State.Playing) return;
            CurrentState = State.Paused;
            context?.SetPresentationPlayback(context.PresentationPlaySpeed, true);
            for(int i = 0; i < activeProcesses.Count; i++)
            {
                var inst = activeProcesses[i];
                inst.process.OnPause();
            }
            OnPause?.Invoke();
        }

        /// <summary>
        /// 恢复播放
        /// </summary>
        public void Resume()
        {
            if (CurrentState != State.Paused) return;
            CurrentState = State.Playing;
            context?.SetPresentationPlayback(context.PresentationPlaySpeed, false);
            for (int i = 0; i < activeProcesses.Count; i++)
            {
                var inst = activeProcesses[i];
                inst.process.OnResume();
            }
            OnResume?.Invoke();
        }

        /// <summary>
        /// 停止播放
        /// </summary>
        public void Stop()
        {
            if (CurrentState == State.None) return;
            InterruptCleanup();
            CurrentState = State.None;
            ClearEvents();
        }

        /// <summary>
        /// 跳转到指定时间点（编辑器 Seek）
        /// 直接跳转：Exit 脱离区间的 Process，Enter 进入新区间的 Process
        /// </summary>
        public void Seek(float targetTime,float deltaTime)
        {
            if (CurrentState == State.Prepared) return;
            if(Timeline == null || targetTime < 0f)
            {
                return;
            }
            
            if (_isTicking)
            {
                _pendingSeekTime = targetTime;
                _pendingSeekDelta = deltaTime;
                return;
            }
            var seekingContext = context;
            bool wasSeeking = seekingContext != null && seekingContext.IsSeeking;
            if (seekingContext != null) seekingContext.IsSeeking = true;
            try { SeekImmediate(targetTime, deltaTime); }
            finally { if (seekingContext != null) seekingContext.IsSeeking = wasSeeking; }
        }

        private void SeekImmediate(float targetTime, float deltaTime)
        {
            if (targetTime > Timeline.Duration)
            {
                targetTime = Timeline.Duration;
            }
            CurrentTime = targetTime;
            if (context != null) context.CurrentTime = targetTime;

            ATLog.Info($"[SkillRunner] Seek called! targetTime={targetTime}, dt={deltaTime}, processes={processes.Count}");

            // 阶段 1: 退出阶段 (Exits) —— 优先清理所有脱离区间的 Process
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                bool willBeActive = IsClipActive(inst.clip, targetTime);

                if (inst.isActive && !willBeActive)
                {
                    inst.process.OnExit();
                    inst.isActive = false;
                    activeProcesses.Remove(inst);
                    processes[i] = inst;
                }
            }

            // 阶段 2: 保持/进入阶段 (Seeks & Enters)
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                bool willBeActive = IsClipActive(inst.clip, targetTime);

                if (inst.isActive && willBeActive)
                {
                    inst.process.OnSeek(targetTime);
                }
                else if (!inst.isActive && willBeActive)
                {
                    inst.process.OnEnter();
                    inst.isActive = true;
                    activeProcesses.Add(inst);
                    processes[i] = inst;
                }
            }

            // 阶段 3: 刷新当前帧画面 (Updates)
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                if (inst.isActive)
                {
                    inst.process.OnUpdate(CurrentTime, deltaTime); 
                }
            }

            context?.ExecuteTickActions(CurrentTime, deltaTime);
            context?.ExecuteLateTickActions(CurrentTime, deltaTime);
        }

        // ─── 每帧驱动 ───

        /// <summary>
        /// 每帧驱动（由外部调用）
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (CurrentState != State.Playing) return;

            _isTicking = true;
            try
            {
                var actingTimeline = Timeline; // 保存当前正在运行的时间轴，以检测运行中是否切招

                CurrentTime += deltaTime;
                context.CurrentTime = CurrentTime;
                bool isReversing = deltaTime < 0;

                // 阶段 1: 退出阶段 (Exits) —— 优先执行终态插值并清理所有脱离区间的 Process
                for (int i = 0; i < processes.Count; i++)
                {
                    var inst = processes[i];
                    bool shouldBeActive = IsClipActive(inst.clip, CurrentTime);

                    if (!shouldBeActive && inst.isActive)
                    {
                        // 如果因为正向或反向步进刚好越界，在退出前强制做一次边界插值保证终态
                        if (CurrentTime >= inst.clip.EndTime)
                        {
                            inst.process.OnUpdate(inst.clip.EndTime, deltaTime);
                        }
                        else if (CurrentTime < inst.clip.StartTime)
                        {
                            inst.process.OnUpdate(inst.clip.StartTime, deltaTime);
                        }
                        inst.process.OnExit();
                        if (this.Timeline != actingTimeline || this.CurrentState != State.Playing) return;

                        activeProcesses.Remove(inst);
                        inst.isActive = false;
                        processes[i] = inst;
                    }
                }

                // 阶段 2: 进入阶段 (Enters) —— 激活所有新进入区间的 Process（确保在所有 Exits 完成后触发）
                for (int i = 0; i < processes.Count; i++)
                {
                    var inst = processes[i];
                    bool shouldBeActive = IsClipActive(inst.clip, CurrentTime);

                    if (shouldBeActive && !inst.isActive)
                    {
                        inst.process.OnEnter();
                        // 如果 OnEnter() 中的事件触发了外界强切技能，则 Runner 会重建，当前需要直接打断
                        if (this.Timeline != actingTimeline || this.CurrentState != State.Playing) return;

                        inst.isActive = true;
                        activeProcesses.Add(inst);
                        processes[i] = inst;
                    }
                }

                // 阶段 3: 更新阶段 (Updates) —— 推进所有当前处于激活状态的 Process
                for (int i = 0; i < processes.Count; i++)
                {
                    var inst = processes[i];
                    if (inst.isActive)
                    {
                        inst.process.OnUpdate(CurrentTime, deltaTime);
                        if (this.Timeline != actingTimeline || this.CurrentState != State.Playing) return;
                    }
                }

                context?.ExecuteTickActions(CurrentTime, deltaTime);
                context?.ExecuteLateTickActions(CurrentTime, deltaTime);

            OnTick?.Invoke(CurrentTime);

            // Tick(0f) 只采样。正向或反向的小步长到达边界时，仍须完成或回卷。
            if (deltaTime != 0f && Timeline != null && !_pendingSeekTime.HasValue &&
            ((!isReversing && CurrentTime >= Timeline.Duration)||(isReversing && CurrentTime <= 0f)))
            {
                OvershootTime = !isReversing ? CurrentTime - Timeline.Duration : CurrentTime;

                if (Timeline.isLoop)
                {
                    ResetActiveProcesses();
                    CurrentTime = !isReversing ? OvershootTime : Timeline.Duration + OvershootTime;
                    context.CurrentTime = CurrentTime;
                    OnLoopComplete?.Invoke();

                    // 防止 Timeline.Duration 为 0 导致的无限死循环
                    if (Timeline.Duration > 0.001f)
                    {
                        Tick(0f); // 结束时间作为下轮循环的开始时间，需保证开始时间为0的片段能第一时间进入
                    }
                }
                else
                {
                    ActionTimeline completedTimeline = Timeline;
                    CompleteCleanup();
                    CurrentState = State.None;
                    DispatchTimelineEvents(completedTimeline?.onCompleteEvents);
                    if (CurrentState != State.None || Timeline != completedTimeline)
                    {
                        return;
                    }

                    OnComplete?.Invoke();
                }
            }
            }
            finally
            {
                _isTicking = false;
            }
            
            if (_pendingSeekTime.HasValue)
            {
                float target = _pendingSeekTime.Value;
                float dt = _pendingSeekDelta;
                _pendingSeekTime = null;
                Seek(target, dt);
            }
        }

        // ─── 私有方法 ───

        /// <summary>
        /// 判断片段在指定时间点是否应当处于激活状态（半开半闭区间 [StartTime, EndTime)）
        /// </summary>
        private bool IsClipActive(ClipBase clip, float time)
        {
            if (clip == null) return false;

            // 零时长片段：浮点容差精确匹配
            if (Math.Abs(clip.StartTime - clip.EndTime) <= 0.0001f)
            {
                return Math.Abs(time - clip.StartTime) <= 0.0001f;
            }

            // 播放到时间轴最末尾时，允许右边界包含（避免最后一个压轴片段在终点因微小误差或 == Duration 提前退出）
            if (Timeline != null && time >= Timeline.Duration && clip.EndTime >= Timeline.Duration)
            {
                return time >= clip.StartTime && time <= clip.EndTime;
            }

            // 标准规范：左闭右开区间 [StartTime, EndTime)
            return time >= clip.StartTime && time < clip.EndTime;
        }

        /// <summary>
        /// 内部打断：触发事件 → 清理 → 重置
        /// </summary>
        private void InterruptInternal()
        {
            if (context != null)
            {
                context.IsInterrupted = true;
            }
            OnInterrupt?.Invoke();
            InterruptCleanup();
            ClearEvents();
            CurrentState = State.None;
        }

        /// <summary>
        /// 为当前 Timeline 中所有启用的 Clip 创建 Process
        /// </summary>
        private void BuildProcesses()
        {
            processes.Clear();

            if (Timeline == null) return;

            foreach (var track in Timeline.AllTracks)
            {
                if (!track.isEnabled || !track.CanPlay) continue;
                if (track is CameraTrack && (track.isMuted || Timeline.FindGroupContainingTrack(track)?.isEnabled != true))
                    continue;

                foreach (var clip in track.clips)
                {
                    if (!clip.isEnabled) continue;

                    var process = ProcessFactory.Create(clip, playMode);
                    if (process == null) continue;

                    process.Initialize(clip, context);
                    processes.Add(new ProcessInstance
                    {
                        process = process,
                        clip = clip,
                        isActive = false
                    });
                }
            }
        }

        /// <summary>
        /// 自然播放完毕时的清理（仅正常退出，绝不调用 OnStop）
        /// </summary>
        private void CompleteCleanup()
        {
            // 级别 1: 实例级清理（补全压轴仍在激活状态的片段的 OnExit）
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                if (inst.isActive)
                {
                    inst.process.OnExit();
                    inst.isActive = false;
                    processes[i] = inst;
                }
            }

            // 级别 2: 系统级清理（此时所有 Process 字段依然完整有效）
            context?.ExecuteCleanups();

            // 级别 3: 归还对象池（清洗入池，切断外部强引用）
            foreach (var inst in processes)
            {
                ProcessFactory.Return(inst.process);
            }

            processes.Clear();
            activeProcesses.Clear();
        }

        /// <summary>
        /// 中断 / 强制停止时的清理（仅触发 OnStop，绝不调用 OnExit）
        /// </summary>
        private void InterruptCleanup()
        {
            // 级别 1: 进程级清理。Play 时所有 Process 都执行过 OnEnable，
            // 因此即使尚未进入时间区间，也必须收到 OnStop 释放预加载资源和订阅。
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                inst.process.OnStop();
                inst.isActive = false;
                processes[i] = inst;
            }

            // 级别 2: 系统级清理（此时所有 Process 字段依然完整有效）
            context?.ExecuteCleanups();

            // 级别 3: 归还对象池（清洗入池，切断外部强引用）
            foreach (var inst in processes)
            {
                ProcessFactory.Return(inst.process);
            }

            processes.Clear();
            activeProcesses.Clear();
        }

        /// <summary>
        /// 重置所有活跃 Process（循环播放时调用）
        /// </summary>
        private void ResetActiveProcesses()
        {
            for (int i = 0; i < processes.Count; i++)
            {
                var inst = processes[i];
                if (inst.isActive)
                {
                    inst.process.OnExit();
                    inst.isActive = false;
                    processes[i] = inst;
                }
            }
            activeProcesses.Clear();
        }

        private void DispatchTimelineEvents(IReadOnlyList<ActionTimelineEvent> timelineEvents)
        {
            if (timelineEvents == null || timelineEvents.Count == 0 || context == null)
            {
                return;
            }

            IEventHandler eventHandler = context.GetService<IEventHandler>();
            if (eventHandler == null)
            {
                return;
            }

            for (int i = 0; i < timelineEvents.Count; i++)
            {
                ActionTimelineEvent timelineEvent = timelineEvents[i];
                if (timelineEvent == null || string.IsNullOrEmpty(timelineEvent.eventName))
                {
                    continue;
                }

                eventHandler.OnActionTimelineEvent(timelineEvent.eventName, timelineEvent.parameters);
                if (CurrentState != State.Playing || Timeline == null)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// 清除所有事件订阅（Interrupt / Stop 后调用）
        /// </summary>
        private void ClearEvents()
        {
            OnStart = null;
            OnComplete = null;
            OnInterrupt = null;
            OnPause = null;
            OnResume = null;
            OnLoopComplete = null;
            OnTick = null;
        }
    }
}
