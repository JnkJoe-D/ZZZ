using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>独占一个 Director 的逻辑驱动；不销毁组件，不接管外部服务所有权。</summary>
    public sealed class ATEditorPlaybackAdapter : IDisposable
    {
        private readonly ActionDirector _director;
        private readonly bool _previousAutomaticUpdate;
        private readonly Func<Type, GameObject, object> _previousServiceProvider;
        private readonly Func<Type, GameObject, object> _serviceOverrides;
        private readonly Func<ActionConfigAsset, ActionTimeline> _preparedTimelineResolver;
        private Func<Type, GameObject, object> _controllerServiceProvider;
        private bool _disposed;

        public bool IsPlaying => _director != null && _director.IsPlaying;
        public bool IsPaused => _director != null && _director.IsPaused;
        public float CurrentTime => _director != null ? _director.CurrentTime : 0f;
        public float Speed => _director != null ? _director.Speed : 0f;
        public event Action<TimelinePlaybackEvent> PlaybackChanged;

        public ATEditorPlaybackAdapter(ActionDirector director, Func<Type, GameObject, object> serviceOverrides = null,
            Func<ActionConfigAsset, ActionTimeline> preparedTimelineResolver = null)
        {
            if (director == null) throw new ArgumentNullException(nameof(director));
            if (director.GetRunner() != null)
                throw new InvalidOperationException("请先停止 Director，再将其交给动作系统独占驱动。");

            _director = director;
            _previousAutomaticUpdate = director.UpdateAutomatically;
            _previousServiceProvider = director.ServiceProvider;
            _serviceOverrides = serviceOverrides;
            _preparedTimelineResolver = preparedTimelineResolver;
            director.UpdateAutomatically = false;
            director.PlaybackChanged += ForwardNotification;
        }

        public bool Play(TimelinePlaybackRequest request)
        {
            var prepared = MapPreparedRequest(request);
            return prepared != null && _director.PlayRequest(prepared);
        }

        internal ActionDirector.PreparedPlayback Prepare(TimelinePlaybackRequest request)
        {
            var prepared = MapPreparedRequest(request);
            return prepared != null ? _director.PrepareRequest(prepared) : null;
        }

        private TimelinePlaybackRequest MapPreparedRequest(TimelinePlaybackRequest request)
        {
            if (_disposed || _director == null || request?.Timeline == null) return null;
            // 独立 Controller 仍可采用原播放链路；Player 注入的解析器严格要求动作已准备。
            if (_preparedTimelineResolver == null) return request;
            if (request.Metadata is not ActionSession session || !ReferenceEquals(request.Timeline, session.Action.Timeline))
                return null;
            var timeline = _preparedTimelineResolver(session.Action);
            if (timeline == null) return null;
            return new TimelinePlaybackRequest(timeline, request.Transition, request.Time, request.Metadata);
        }

        internal bool IsActionReady(ActionConfigAsset action) => !_disposed && action != null &&
            action.Timeline != null && (_preparedTimelineResolver == null || _preparedTimelineResolver(action) != null);

        internal void BindRouteWindows(IRouteWindowHandler windows)
        {
            _controllerServiceProvider = (type, owner) => type == typeof(IRouteWindowHandler)
                ? windows : _serviceOverrides?.Invoke(type, owner) ?? _previousServiceProvider?.Invoke(type, owner);
            _director.ServiceProvider = _controllerServiceProvider;
        }

        public void Tick(float deltaTime)
        {
            if (!_disposed && _director != null) _director.Tick(deltaTime);
        }

        public void SetPresentationTimeScale(float scale)
        {
            if (!_disposed && _director != null) _director.PresentationTimeScale = scale;
        }

        public void Pause()
        {
            if (!_disposed && _director != null) _director.Pause();
        }

        public void Resume()
        {
            if (!_disposed && _director != null) _director.Resume();
        }

        public void Stop()
        {
            if (!_disposed && _director != null) _director.Stop();
        }

        private void ForwardNotification(TimelinePlaybackEvent notification) =>
            PlaybackChanged?.Invoke(notification);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_director != null) _director.Stop();
            }
            finally
            {
                if (_director != null)
                {
                    _director.PlaybackChanged -= ForwardNotification;
                    _director.UpdateAutomatically = _previousAutomaticUpdate;
                    if (_director.ServiceProvider == _controllerServiceProvider)
                        _director.ServiceProvider = _previousServiceProvider;
                }
                PlaybackChanged = null;
            }
        }
    }
}
