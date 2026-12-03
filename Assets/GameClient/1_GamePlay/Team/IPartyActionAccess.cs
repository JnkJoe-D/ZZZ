using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Game.GamePlay
{
    /// <summary>队伍需要的动作能力；不承担切人规则，不暴露动作库或原生输入对象。</summary>
    public interface IPartyActionAccess : IDisposable
    {
        Task PreloadAsync(IReadOnlyList<CharacterConfigAsset> configurations);
        Task WaitUntilReadyAsync(RoleEntity role);
        bool IsReady(RoleEntity role);
        void SetInputEnabled(RoleEntity role, bool enabled);
        bool ReturnToRoot(RoleEntity role);
        void ReleaseMember(RoleEntity role);
        bool CanRequestEvent(RoleEntity role, RouteEventType signal, out string reason);
        IPartyActionRequest RequestEvent(RoleEntity role, RouteEventType signal, float? startTime = null);
        long GetPlaybackId(RoleEntity role);
        bool IsPlaybackActive(RoleEntity role, long playbackId);
    }

    /// <summary>请求被接收与动作实际开始分别观察；不是“当前任意动作是否播放”。</summary>
    public interface IPartyActionRequest
    {
        bool Accepted { get; }
        bool IsResolved { get; }
        bool Started { get; }
        long PlaybackId { get; }
        string Reason { get; }
        event Action<IPartyActionRequest> Resolved;
    }
}
