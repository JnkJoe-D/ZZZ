using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;
using System;
using System.Collections.Generic;
using UnityEngine;
using cfg.ZZZ;
using Game.Framework;
namespace Game.GamePlay
{
    /// <summary>
    /// 水平受击相对方位
    /// </summary>
    public enum HitHorizontalZone
    {
        /// <summary>
        /// 正面受击 [-45°, +45°] (或 2 向下的 [-90°, +90°])
        /// </summary>
        Front = 0,

        /// <summary>
        /// 背后受击 [>135° 或 <-135°] (或 2 向下的背后半球)
        /// </summary>
        Back = 1,

        /// <summary>
        /// 左侧受击 [-135°, -45°]
        /// </summary>
        Left = 2,

        /// <summary>
        /// 右侧受击 [+45°, +135°]
        /// </summary>
        Right = 3
    }

    /// <summary>
    /// 垂直受击方位（高低位，主要用于大型怪物细分受击）
    /// </summary>
    public enum HitVerticalZone
    {
        /// <summary>
        /// 中段平击
        /// </summary>
        Center = 0,

        /// <summary>
        /// 仰角/自下而上
        /// </summary>
        Up = 1,

        /// <summary>
        /// 俯角/自上而下
        /// </summary>
        Down = 2
    }

    /// <summary>
    /// 受击转向决策策略
    /// </summary>
    public enum HitTurnaroundPolicy
    {
        /// <summary>
        /// [推荐默认] 自适应：若有对应方向动作则不转向；若只有正面动作则自动面向攻击袭来方向
        /// </summary>
        AutoByAvailability = 0,

        /// <summary>
        /// 强制面向攻击者（无论有什么动画，受击前均强行转向攻击袭来方向）
        /// </summary>
        AlwaysFaceAttacker = 1,

        /// <summary>
        /// 坚决不转向（保持当前朝向）
        /// </summary>
        NeverTurn = 2
    }

    /// <summary>
    /// 单个受击类型的多方向与转向配置条目
    /// </summary>
    [Serializable]
    public class HitReactionTypeEntry
    {
        [Tooltip("受击反馈类型")]
        public HitReactionType reactionType;

        [Tooltip("转向策略")]
        public HitTurnaroundPolicy turnaroundPolicy = HitTurnaroundPolicy.AutoByAvailability;

        [Tooltip("覆盖受击硬直时长 (秒)。若 <= 0 则回退使用全局 defaultHitStunDuration")]
        public float overrideHitStunDuration = -1f;

        [Header("基础方向动作插槽")]
        [Tooltip("正面受击动作 (核心必填，作为保底动作)")]
        public global::ActionSystem.ActionConfigAsset frontAction;

        [Tooltip("背面受击动作 (选填。有此动作且背后受击时，角色将不转向直接播放前倾踉跄受击)")]
        public global::ActionSystem.ActionConfigAsset backAction;

        [Tooltip("左侧受击动作 (选填)")]
        public global::ActionSystem.ActionConfigAsset leftAction;

        [Tooltip("右侧受击动作 (选填)")]
        public global::ActionSystem.ActionConfigAsset rightAction;

        [Header("高精细高低位动作插槽 (可选，用于怪物的 8 向细分受击)")]
        public global::ActionSystem.ActionConfigAsset frontUpAction;
        public global::ActionSystem.ActionConfigAsset frontDownAction;
        public global::ActionSystem.ActionConfigAsset backUpAction;
        public global::ActionSystem.ActionConfigAsset backDownAction;

        [Header("缺省回退")]
        [Tooltip("当该受击类型所有插槽均为空时（例如怪物无击飞 Launch），回退到的备选受击类型")]
        public HitReactionType fallbackType = HitReactionType.None;

        public bool HasAnyAction => frontAction != null || backAction != null ||
                                    leftAction != null || rightAction != null ||
                                    frontUpAction != null || frontDownAction != null ||
                                    backUpAction != null || backDownAction != null;

        public IEnumerable<ActionConfigAsset> GetAllActions()
        {
            if (frontAction != null) yield return frontAction;
            if (backAction != null) yield return backAction;
            if (leftAction != null) yield return leftAction;
            if (rightAction != null) yield return rightAction;
            if (frontUpAction != null) yield return frontUpAction;
            if (frontDownAction != null) yield return frontDownAction;
            if (backUpAction != null) yield return backUpAction;
            if (backDownAction != null) yield return backDownAction;
        }
    }

    /// <summary>
    /// 受击反应配置。定义角色与怪物级别的多方向受击参数与动画动作路由。
    /// </summary>
    [CreateAssetMenu(fileName = "HitReactionConfig", menuName = "Config/Role/Hit Reaction Config")]
    public class HitReactionConfig : GameConfigAsset
    {

        [Header("多方向受击动作分组配置")]
        [SerializeField]
        public List<HitReactionTypeEntry> reactionEntries = new List<HitReactionTypeEntry>();

        [Header("通用受击物理参数（接口占位）")]
        [Tooltip("击退力")]
        public float knockbackForce = 0f;

        [Tooltip("击飞力")]
        public float launchForce = 0f;

        [Tooltip("霸体阈值")]
        public float superArmorThreshold = 0f;

        [Header("受击硬直参数")]
        [Tooltip("全局默认受击硬直保底时长 (秒)。当动作较短或需要额外硬直对峙时生效。")]
        public float defaultHitStunDuration = 0.5f;

        /// <summary>
        /// 获取指定受击类型的目标硬直时长 (秒)
        /// </summary>
        public float GetHitStunDuration(HitReactionType type)
        {
            InitializeCache();
            if (_entryMap != null && _entryMap.TryGetValue(type, out var entry) && entry.overrideHitStunDuration > 0f)
            {
                return entry.overrideHitStunDuration;
            }
            return defaultHitStunDuration > 0f ? defaultHitStunDuration : 0.5f;
        }

        [NonSerialized]
        private Dictionary<HitReactionType, HitReactionTypeEntry> _entryMap;

        private void OnEnable()
        {
            _entryMap = null;
        }

        private void OnValidate()
        {
            _entryMap = null;
        }

        public void InitializeCache()
        {
            if (_entryMap != null) return;

            _entryMap = new Dictionary<HitReactionType, HitReactionTypeEntry>();
            if (reactionEntries != null)
            {
                foreach (var entry in reactionEntries)
                {
                    if (entry != null && !_entryMap.ContainsKey(entry.reactionType))
                    {
                        _entryMap.Add(entry.reactionType, entry);
                    }
                }
            }
        }

        /// <summary>
        /// 核心受击裁决接口：根据受击类型、水平夹角、垂直夹角，解析出目标动作与转向决断
        /// </summary>
        /// <param name="requestType">期望受击类型</param>
        /// <param name="signedHorizontalAngle">攻击袭来方向与角色朝向的水平夹角 [-180°, 180°]</param>
        /// <param name="verticalAngle">垂直相对夹角 [-90°, 90°]</param>
        /// <param name="resolvedAction">最终匹配出的动作资产</param>
        /// <param name="needFaceAttacker">是否需要让电机面向攻击袭来矢量</param>
        /// <returns>是否成功解析出可用动作</returns>
        private static readonly Func<HitReactionTypeEntry, int, global::ActionSystem.ActionConfigAsset> Slot = (e, i) => i switch
        {
            0 => e.frontAction, 1 => e.backAction, 2 => e.leftAction, 3 => e.rightAction,
            4 => e.frontUpAction, 5 => e.frontDownAction, 6 => e.backUpAction, _ => e.backDownAction
        };

        public bool TryResolveHitAction(HitReactionType type, float horizontal, float vertical, out global::ActionSystem.ActionConfigAsset action)
        {
            InitializeCache(); action = Resolve(type, horizontal, vertical, Slot); return action != null;
        }

        public bool TryResolveHitAction(HitReactionType type, float horizontal, float vertical, out global::ActionSystem.ActionConfigAsset action, out bool face)
        { face = false; return TryResolveHitAction(type, horizontal, vertical, out action); }
        // 共用原选择顺序；只替换动作槽位类型，不改变阈值、缺省回退或转向规则。
        private T Resolve<T>(HitReactionType type, float horizontal, float vertical, Func<HitReactionTypeEntry, int, T> slot) where T : UnityEngine.Object
        {
            if (type == HitReactionType.None) return null;
            _entryMap.TryGetValue(type, out var entry);
            bool any = false;
            if (entry != null) for (int i = 0; i < 8; i++) if (slot(entry, i) != null) { any = true; break; }
            if (!any)
            {
                if (entry != null && entry.fallbackType != HitReactionType.None && entry.fallbackType != type)
                    return Resolve(entry.fallbackType, horizontal, vertical, slot);
                var fallback = type switch { HitReactionType.KnockDown => HitReactionType.Launch,
                    HitReactionType.Launch => HitReactionType.Heavy, HitReactionType.Heavy => HitReactionType.Light, _ => HitReactionType.None };
                return fallback != HitReactionType.None && _entryMap.ContainsKey(fallback) ? Resolve(fallback, horizontal, vertical, slot) : null;
            }
            bool back = Mathf.Abs(horizontal) > 90f;
            if (vertical > 25f && slot(entry, back ? 6 : 4) != null) return slot(entry, back ? 6 : 4);
            if (vertical < -25f && slot(entry, back ? 7 : 5) != null) return slot(entry, back ? 7 : 5);
            if (horizontal < -45f && horizontal > -135f && slot(entry, 2) != null) return slot(entry, 2);
            if (horizontal > 45f && horizontal < 135f && slot(entry, 3) != null) return slot(entry, 3);
            if (back && slot(entry, 1) != null) return slot(entry, 1);
            return slot(entry, 0) != null ? slot(entry, 0) : slot(entry, 1);
        }
        public IEnumerable<global::ActionSystem.ActionConfigAsset> GetActionDependencies()
        {
            if (reactionEntries != null) foreach (var entry in reactionEntries)
                if (entry != null) for (int i = 0; i < 8; i++) if (Slot(entry, i) != null) yield return Slot(entry, i);
        }

        /// <summary>
        /// 便捷带方向查询重载
        /// </summary>
        public ActionConfigAsset GetHitAction(HitReactionType type, float signedHorizontalAngle, float verticalAngle = 0f)
        {
            if (TryResolveHitAction(type, signedHorizontalAngle, verticalAngle, out var action, out _))
            {
                return action;
            }
            return null;
        }

    }
}
