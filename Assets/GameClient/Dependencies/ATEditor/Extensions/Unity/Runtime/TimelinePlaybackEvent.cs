using System;

namespace ATEditor
{
    public enum TimelinePlaybackPhase
    {
        Started,
        Completed,
        Interrupted,
        Failed
    }

    /// <summary>在上下文清理前保存身份；回调收到的是该次播放的快照。</summary>
    public readonly struct TimelinePlaybackEvent
    {
        public long PlaybackId { get; }
        public ActionTimeline Timeline { get; }
        public object Metadata { get; }
        public TimelinePlaybackPhase Phase { get; }
        public Exception Error { get; }

        internal TimelinePlaybackEvent(long playbackId, ActionTimeline timeline, object metadata,
            TimelinePlaybackPhase phase, Exception error = null)
        {
            PlaybackId = playbackId;
            Timeline = timeline;
            Metadata = metadata;
            Phase = phase;
            Error = error;
        }
    }
}
