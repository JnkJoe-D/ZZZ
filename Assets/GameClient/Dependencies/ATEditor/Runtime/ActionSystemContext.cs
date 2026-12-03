using System;

namespace ATEditor.Runtime
{
    /// <summary>
    /// 技能系统全局上下文 / 启动点
    /// 作为服务定位模式 (Service Locator) 的入口，存放各项跨域解耦依赖
    /// </summary>
    public static class ActionSystemContext
    {
        public static IAssetLoader AssetLoader { get; private set; }
        public static TimelinePreparationSession PreparationSession { get; private set; }
        private static IAssetLoader _previousAssetLoader;

        /// <summary>
        /// 主工程启动时调用此方法，注入符合业务（如 YooAsset/Addressables）的资源加载器实现
        /// </summary>
        public static void InjectAssetLoader(IAssetLoader loader)
        {
            if (PreparationSession != null && !ReferenceEquals(loader, AssetLoader))
                throw new InvalidOperationException("请先结束当前时间轴准备会话，再更换资源加载后端。");
            AssetLoader = loader;
        }

        /// <summary>加载器按显式参数、已有注入值、默认 Resources 后端的顺序选择。</summary>
        public static TimelinePreparationSession BeginPreparationSession(IAssetLoader loader = null)
        {
            if (PreparationSession != null) throw new InvalidOperationException("已有活动的时间轴准备会话，请先结束它。");
            var session = new TimelinePreparationSession(loader ?? AssetLoader ?? new ResourcesAssetLoader());
            _previousAssetLoader = AssetLoader;
            PreparationSession = session;
            AssetLoader = session.AssetLoader;
            return session;
        }

        internal static void EndPreparationSession(TimelinePreparationSession session)
        {
            if (!ReferenceEquals(PreparationSession, session)) return;
            if (ReferenceEquals(AssetLoader, session.AssetLoader)) AssetLoader = _previousAssetLoader;
            PreparationSession = null;
            _previousAssetLoader = null;
        }
    }
}
