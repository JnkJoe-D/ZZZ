using System;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>Player 的装配选项；外部服务由提供者负责更新与释放。</summary>
    public sealed class ActionPlayerInitializationOptions
    {
        /// <summary>供路由条件、提交操作和执行目标查询的业务服务。</summary>
        public IServiceProvider Services { get; set; }

        /// <summary>覆盖指定时间轴服务；返回 null 则沿用 Director 的既有／默认能力。</summary>
        public Func<Type, GameObject, object> TimelineServiceProvider { get; set; }

        public ActionSystemUpdateMode UpdateMode { get; set; } = ActionSystemUpdateMode.UnityUpdate;
        public bool InputEnabled { get; set; }
    }
}
