using System.Collections.Generic;
using ATEditor;
using UnityEngine;
using UnityEngine.Serialization;
namespace ActionSystem
{
    public enum ActionCompleteMode
    {
        /// <summary>
        /// 动作结束后使用宿主指定的 DefaultAction；未指定则不自动切换。
        /// </summary>
        Default = 0,

        /// <summary>
        /// 动作结束后不自动切换；循环由时间轴自身决定。
        /// </summary>
        Stay = 10,

        /// <summary>
        /// 动作结束后自动衔接后续动作
        /// </summary>
        TransitToAction = 20,
    }

    /// <summary>
    /// 当收集有效路由时 当前动作对于前置动作路由的继承策略
    /// </summary>
    public enum RouteInheritMode
    {
        [InspectorName("不继承")]
        None = 0,
        [InspectorName("继承 继承优先")]
        InheritPrioritizeInherited = 10,
        [InspectorName("继承 自身优先")]
        InheritPrioritizeSelf = 20,
        [InspectorName("继承 覆盖自身")]
        InheritAndOverrideSelf = 30,
    }


    [CreateAssetMenu(fileName = "Action", menuName = "Action System/Action")]
    public class ActionConfigAsset : ScriptableObject
    {
        [Header("基础信息")] public int ID;
        [FormerlySerializedAs("_displayName")] public string Name;
        [Header("核心资产"), FormerlySerializedAs("_timeline")] public ActionTimeline actionTimelineSO;
        [SerializeField, FormerlySerializedAs("_routes")] public List<ActionRoute> Routes = new();
        [SerializeField] private ActionTransitionTable _transitionTable = new();
        public List<ActionRouteSetAsset> RouteSets = new();
        // 提炼来源：旧 RoleActionConfigAsset；通用动作不区分业务实体类型。
        [Header("派生与继承")]
        [Tooltip("当前动作对于前置动作派生路由的继承策略")]
        public RouteInheritMode InheritMode = RouteInheritMode.None;
        // 提炼来源：旧 ActionConfigAsset 的完成策略与后续动作字段。
        [Header("状态转换"), Tooltip("动作正常完成后的后续转换策略")]
        public ActionCompleteMode CompleteMode = ActionCompleteMode.Default;
        [Tooltip("动作结束后自动衔接的后续动作")]
        public ActionConfigAsset CompleteAction;
        public string DisplayName => Name;
        public ActionTimeline Timeline => actionTimelineSO;
        public ActionTransitionTable TransitionTable => _transitionTable;
        public ActionTransitionItem GetTransition(ActionConfigAsset target) => _transitionTable.GetTransition(target);
        public void SetTransition(ActionConfigAsset target, float blendDuration, bool hasEndTime = false,
            float endTime = 0f, bool hasStartTime = false, float startTime = 0f) =>
            _transitionTable.SetOrUpdate(target, blendDuration, hasEndTime, endTime, hasStartTime, startTime);
        public void CollectEffectiveRoutes(List<ActionRoute> results)
        {
            results.Clear();
            if (Routes != null) results.AddRange(Routes);
            if (RouteSets != null) foreach (var set in RouteSets) set?.AppendRoutes(results);
        }
    }
}
