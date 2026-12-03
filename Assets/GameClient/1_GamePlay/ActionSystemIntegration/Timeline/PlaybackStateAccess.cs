using ATEditor;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// 业务只读播放入口。挂载 Player 即表示选择新播放链，初始化、停止和关闭后均不回读旧播放器。
    /// 未挂Player或播放已结束时返回空状态。
    /// 不缓存会话，不负责装配、指令或 Tick；宿主必须避免新旧驱动同时运行。
    /// </summary>
    public static class PlaybackStateAccess
    {
        /// <summary>区分没有播放来源的旧对象与已经接管但当前未播放的新 Player。</summary>
        public static bool HasPlaybackSource(CharacterEntity actor) => actor != null &&
            actor.GetComponent<AS.ActionSystemPlayer>() != null;

        public static int GetCurrentActionId(CharacterEntity actor)
        {
            if (actor == null) return 0;
            var player = actor.GetComponent<AS.ActionSystemPlayer>();
            if (player == null) return 0;
            return (GetActiveContext(player)?.PlaybackMetadata as AS.ActionSession)?.Action?.ID ?? 0;
        }

        public static bool IsPlaying(CharacterEntity actor)
        {
            if (actor == null) return false;
            var player = actor.GetComponent<AS.ActionSystemPlayer>();
            return player != null && GetActiveContext(player) != null && player.Controller.IsPlaying;
        }

        public static float GetCurrentTime(CharacterEntity actor)
        {
            if (actor == null) return 0f;
            var player = actor.GetComponent<AS.ActionSystemPlayer>();
            if (player == null) return 0f;
            return GetActiveContext(player) != null ? player.Controller.CurrentTime : 0f;
        }

        /// <summary>
        /// 供多段命中捕获本次播放身份。首次 OnEnter 早于 Controller 的 Started 通知，直接读当前上下文；
        /// 暂停保留身份，完成、打断、失败和 Shutdown 后返回 0，令旧多段任务停止。
        /// </summary>
        public static long GetPlaybackIdentity(AS.ActionSystemPlayer player) => GetActiveContext(player)?.PlaybackId ?? 0L;

        private static ProcessContext GetActiveContext(AS.ActionSystemPlayer player)
        {
            if (player == null) return null;
            var controller = player.Controller;
            if (controller == null || controller.IsDisposed) return null;
            var runner = player.GetComponent<ActionDirector>()?.GetRunner();
            // Started／Completed 通知在 Director 驱动结束后派发；片段内查询以真实 Runner 为准。
            if (runner == null || (runner.CurrentState != ActionRunner.State.Playing &&
                                   runner.CurrentState != ActionRunner.State.Paused)) return null;
            var context = runner.Context;
            return context?.PlaybackMetadata is AS.ActionSession ? context : null;
        }
    }
}
