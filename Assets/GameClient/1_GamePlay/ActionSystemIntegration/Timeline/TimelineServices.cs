using System;
using ATEditor;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// 单个 Player 的时间轴业务服务组合。未覆盖能力交回 Director 默认链，
    /// 不创建或推进Director，实例缓存只属于当前Player。
    /// </summary>
    public sealed class TimelineServices : IDisposable
    {
        private readonly ActionServices _services;
        private readonly AS.ActionSystemPlayer _player;
        private ICrossFlashHandler _crossFlash;
        private TimelineTransformHandler _transform;
        private TimelineTargetFinder _targets;
        private IPhysicsHandler _physics;
        private TimelineSpawnHandler _spawn;
        private IHitHandler _hit;
        private IAttackTargetResolver _attackTargets;
        private TimelineParryWindowHandler _parry;
        private bool _disposed;

        /// <summary>可以在 Player 初始化前创建；业务实体和 Player 必须属于同一对象。</summary>
        public TimelineServices(ActionServices services, AS.ActionSystemPlayer player)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (services.Actor == null || services.Actor.gameObject != player.gameObject)
                throw new ArgumentException("TimelineServices 需要与 Player 同对象的业务实体。", nameof(services));
            _player = player;
        }

        /// <summary>
        /// 直接传给 ActionPlayerInitializationOptions.TimelineServiceProvider。
        /// 本实例只创建自己的业务 Handler；动画、视听和新路由窗口不在这里覆盖。
        /// </summary>
        public object Provide(Type serviceType, GameObject owner)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TimelineServices));
            if (owner != _player.gameObject)
                throw new ArgumentException("不能把本 Player 的时间轴服务提供给其他对象。", nameof(owner));

            if (serviceType == typeof(IEventHandler))
                return new TimelineEventHandler(_services.Actor, GetPlaybackContext().PlaybackId);
            if (serviceType == typeof(ICrossFlashHandler))
                return _crossFlash ??= new global::Game.GamePlay.ATCrossFlashHandler(_services.Actor);
            if (serviceType == typeof(IATTargetFinder))
                return GetTargets();
            if (serviceType == typeof(ITransformHandler))
                return GetTransform();
            if (serviceType == typeof(IRootMotionSource) || serviceType == typeof(IMotionAlignmentDirectionSource))
                return GetTransform();
            if (serviceType == typeof(IMotionWindowHandler))
                return null;
            if (serviceType == typeof(IPhysicsHandler))
                return _physics ??= new global::Game.GamePlay.ATPhysicsHandler(_services.Actor);
            if (serviceType == typeof(ISpawnHandler))
                return _spawn ??= new TimelineSpawnHandler(_services.Actor);
            if (serviceType == typeof(IHitHandler))
                return _hit ??= new global::Game.GamePlay.ATHitHandler(
                    playbackIdentity: () => _disposed ? 0L : PlaybackStateAccess.GetPlaybackIdentity(_player));
            if (serviceType == typeof(IAttackTargetResolver))
                return _attackTargets ??= new global::Game.GamePlay.ATAttackTargetResolver();
            if (serviceType == typeof(IParryWindowHandler))
                return _parry ??= new TimelineParryWindowHandler(_services.Actor, _player);
            if (serviceType == typeof(IAttackWarningHandler))
            {
                var context = GetPlaybackContext();
                var warning = new TimelineAttackWarningHandler(_services.Actor);
                context.RegisterCleanup(warning.Dispose);
                return warning;
            }
            if (serviceType == typeof(IBuffHandler))
            {
                var context = GetPlaybackContext();
                var buffs = new TimelineBuffHandler(_services.Actor);
                context.RegisterCleanup(buffs.Dispose);
                return buffs;
            }
            if (serviceType == typeof(ICameraHandler) && _services.Actor is RoleEntity role)
            {
                var context = GetPlaybackContext();
                var camera = new TimelineCameraHandler(role);
                context.RegisterCleanup(camera.Dispose);
                return camera;
            }
            return null;
        }

        private TimelineTargetFinder GetTargets() => _targets ??= new TimelineTargetFinder(_services.Actor);
        private TimelineTransformHandler GetTransform() =>
            _transform ??= new TimelineTransformHandler(_services.Actor, _services.Movement, GetTargets());

        // Buff／相机／预警有本次播放私有的资源：由 ProcessContext 缓存一次，并在自然结束／打断时清理。
        private ProcessContext GetPlaybackContext() =>
            _player.GetComponent<ActionDirector>()?.GetRunner()?.Context ??
            throw new InvalidOperationException("请从当前 Player 播放上下文请求有生命周期的时间轴服务。");

        /// <summary>
        /// 宿主先 Shutdown Player，待片段退出后再释放本组合。
        /// Buff／相机／预警由播放上下文清理，运动窗口由片段退出处理；这里只清除 Player 级缓存。
        /// 不关闭 Player，不释放借用的实体、MovementInput、配置或业务模块。
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _parry?.Dispose();
            _parry = null;
            _crossFlash = null;
            _transform = null;
            _targets = null;
            _physics = null;
            _spawn = null;
            _hit = null;
            _attackTargets = null;
        }
    }
}
