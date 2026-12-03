// 提炼来源：Assets/GameClient/1_GamePlay/Config/Action/ActionRouteSetAsset.cs。保留原交互/配置语义，项目依赖通过通用契约替换。
using System.Collections.Generic;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>
    /// 可复用的路由集合资产
    /// 用于在多个动作间共享相同的路由配置
    /// </summary>
    [CreateAssetMenu(fileName = "ActionRouteSetAsset", menuName = "Action System/Action Route Set")]
    public class ActionRouteSetAsset : ScriptableObject
    {

        [Header("路由列表")]
        public List<ActionRoute> Routes = new();

        /// <summary>
        /// 将此集合中的路由附加到结果列表
        /// </summary>
        public void AppendRoutes(List<ActionRoute> results)
        {
            if (results == null || Routes == null) return;

            foreach (var route in Routes)
            {
                if (route != null)
                {
                    results.Add(route);
                }
            }
        }
    }
}
