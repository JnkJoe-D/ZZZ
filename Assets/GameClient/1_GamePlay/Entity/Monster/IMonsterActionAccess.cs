using System;
using System.Threading.Tasks;

namespace Game.GamePlay
{
    public enum MonsterActionState { Pending, Playing, Completed, Interrupted, Rejected, Failed }

    /// <summary>业务请求的观察值；持有实际动作引用，不按ID猜测资源。</summary>
    public sealed class MonsterActionRequest
    {
        public long RequestId { get; internal set; }
        public global::ActionSystem.ActionConfigAsset Action { get; internal set; }
        public MonsterActionState State { get; internal set; }
        public long PlaybackId { get; internal set; }
        public string Reason { get; internal set; }
        public bool Accepted { get; internal set; }
        public bool IsTerminal => State != MonsterActionState.Pending && State != MonsterActionState.Playing;
    }

    public interface IMonsterActionAccess
    {
        bool IsReady { get; }
        global::ActionSystem.ActionConfigAsset CurrentPlayingAction { get; }
        MonsterActionRequest Request(global::ActionSystem.ActionConfigAsset action, ActionEventInfo callbacks = null, float startTime = 0f);
        MonsterActionRequest LastRequestFor(global::ActionSystem.ActionConfigAsset action);
        MonsterActionRequest FindRequest(long requestId);
        bool IsPlayingRequest(MonsterActionRequest request);
    }

    /// <summary>明确安装新动作路径的池化怪物；生成器不能仅凭有 Player 就猜测已接入。</summary>
    public interface IMonsterActionLifecycle
    {
        Task PreloadActionsAsync(MonsterConfigAsset config = null);
        Task Initialization { get; }
        int ActionGeneration { get; }
        void StopActionRuntime();
    }
}
