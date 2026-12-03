using System.Collections.Generic;
using UnityEngine;
using Game.Framework;
namespace Game.GamePlay
{
    /// <summary>
    /// 周旋走位方向枚举。
    /// </summary>
    public enum StrafeDirection
    {
        Forward,
        Backward,
        Left,
        Right
    }

    /// <summary>
    /// 怪物移动决策意图枚举。
    /// 用于行为树与移动代理层的高层决策追踪，仅在决策改变时下发动作指令，防止每帧重播卡死在第一帧。
    /// </summary>
    public enum MonsterLocomotionIntent
    {
        None,
        Stop,
        Run,
        StrafeForward,
        StrafeBackward,
        StrafeLeft,
        StrafeRight
    }

    /// <summary>
    /// 怪物移动表现配置资产。
    /// 集中管理奔跑（RunStart/Loop/End）与全向走位步态（WalkF/B/L/R）的动作资产。
    /// </summary>
    [CreateAssetMenu(fileName = "MonsterLocomotionConfig", menuName = "Config/Role/Monster Locomotion Config")]
    public class MonsterLocomotionConfig : GameConfigAsset
    {

        [Header("步态阈值配置")]
        [Tooltip("奔跑逼近与缓步前压的距离差值阈值（米）。当目标距离与攻击射程之差大于此值时奔跑，小于等于此值时前压慢走")]
        public float runThresholdRadius = 4.0f;

        [Tooltip("对峙横移容差区间半宽（米，即 x）。基准对峙距离为 TargetRadius，周旋稳定区间为 [TargetRadius - x, TargetRadius + x]")]
        public float strafeDistanceTolerance = 0.8f;

        [Tooltip("脱离对峙区的追赶阈值增量（米，即 Δcatch）。当距离大于 TargetRadius + x + Δcatch 时，由走位升档为奔跑")]
        public float strafeCatchUpThreshold = 2.5f;

        [Tooltip("物理接触到位判定容差（米）。当实际距离 <= (自身物理半径 + 目标物理半径 + 容差) 时视为物理接触到位")]
        public float contactTolerance = 0.15f;

        [Header("环绕对峙换向配置")]
        [Tooltip("环绕横移随机换向最小间隔（秒）")]
        public float minStrafeInterval = 2.0f;

        [Tooltip("环绕横移随机换向最大间隔（秒）")]
        public float maxStrafeInterval = 4.0f;

        [Header("奔跑动作表现 (Run)")]
        [Tooltip("奔跑起步/冲刺动作")]
        public global::ActionSystem.ActionConfigAsset RunStart;

        [Tooltip("奔跑循环动作")]
        public global::ActionSystem.ActionConfigAsset RunLoop;

        [Tooltip("奔跑急停/刹车动作")]
        public global::ActionSystem.ActionConfigAsset RunEnd;

        [Header("全向走位动作表现 (Walk)")]
        [Tooltip("慢速前压迈步动作")]
        public global::ActionSystem.ActionConfigAsset WalkF;

        [Tooltip("战术后撤迈步动作")]
        public global::ActionSystem.ActionConfigAsset WalkB;

        [Tooltip("左侧向环绕横移动作")]
        public global::ActionSystem.ActionConfigAsset WalkL;

        [Tooltip("右侧向环绕横移动作")]
        public global::ActionSystem.ActionConfigAsset WalkR;

        /// <summary>
        /// 收集所有配置的动作资产，用于统一预热与资源依赖解析。
        /// </summary>
        public IEnumerable<global::ActionSystem.ActionConfigAsset> GetActionDependencies()
        {
            if (RunStart != null) yield return RunStart;
            if (RunLoop != null) yield return RunLoop;
            if (RunEnd != null) yield return RunEnd;
            if (WalkF != null) yield return WalkF;
            if (WalkB != null) yield return WalkB;
            if (WalkL != null) yield return WalkL;
            if (WalkR != null) yield return WalkR;
        }

    }
}
