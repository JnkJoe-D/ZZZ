using System.Collections.Generic;
using ATEditor;
using Game.Framework;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>沿用原时间轴领域事件，附带创建本 Handler 的播放身份，不读取后来的当前播放。</summary>
    public sealed class TimelineEventHandler : IEventHandler
    {
        private readonly CharacterEntity _actor;
        private readonly long _playbackId;
        public TimelineEventHandler(CharacterEntity actor, long playbackId)
        { _actor = actor; _playbackId = playbackId; }

        public void OnActionTimelineEvent(string eventName, List<ATEventParam> parameters)
        {
            EventCenter.Publish(new CharacterTimelineEvent
            {
                SourceEntity = _actor as RoleEntity, EventName = eventName,
                Parameters = parameters, PlaybackId = _playbackId
            });
            EventCenter.Publish(new ATGlobalEvent { EventName = eventName, Parameters = parameters });
        }
    }
}
