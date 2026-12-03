using System;

namespace ATEditor
{
    /// <summary>本次播放的过渡覆盖；空值表示沿用片段自身配置。</summary>
    public sealed class TimelineTransitionParameters
    {
        public float? CrossfadeDuration { get; }

        public TimelineTransitionParameters(float? crossfadeDuration = null)
        {
            if (crossfadeDuration.HasValue && (float.IsNaN(crossfadeDuration.Value) ||
                float.IsInfinity(crossfadeDuration.Value) || crossfadeDuration.Value < 0f))
                throw new ArgumentOutOfRangeException(nameof(crossfadeDuration));

            CrossfadeDuration = crossfadeDuration;
        }
    }

    /// <summary>起点为时间轴秒数；Speed 仅是本次动作的局部倍率。</summary>
    public sealed class TimelineTimeParameters
    {
        public float StartTime { get; }
        public float Speed { get; }

        public TimelineTimeParameters(float startTime = 0f, float speed = 1f)
        {
            if (float.IsNaN(startTime) || float.IsInfinity(startTime) || startTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(startTime));
            if (float.IsNaN(speed) || float.IsInfinity(speed) || speed < 0f)
                throw new ArgumentOutOfRangeException(nameof(speed));

            StartTime = startTime;
            Speed = speed;
        }
    }

    /// <summary>只包含时间轴播放参数；不包含动作路由或角色控制数据。</summary>
    public sealed class TimelinePlaybackRequest
    {
        public ActionTimeline Timeline { get; }
        public TimelineTransitionParameters Transition { get; }
        public TimelineTimeParameters Time { get; }
        public object Metadata { get; }

        public TimelinePlaybackRequest(ActionTimeline timeline,
            TimelineTransitionParameters transition = null, TimelineTimeParameters time = null,
            object metadata = null)
        {
            Timeline = timeline;
            Transition = transition ?? new TimelineTransitionParameters();
            Time = time ?? new TimelineTimeParameters();
            Metadata = metadata;
        }
    }
}
