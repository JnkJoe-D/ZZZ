using UnityEngine;
using Game.GamePlay;

namespace Game.GamePlay 
{
    [NodeColor("#FF5555")]
    public class TryPlayActionData : ActionData, IActionDependencySource
    {
        public System.Collections.Generic.IEnumerable<global::ActionSystem.ActionConfigAsset> GetActionDependencies()
        { if (actionConfig != null) yield return actionConfig; }

        [Tooltip("要尝试播放的 Action 配置文件")]
        public global::ActionSystem.ActionConfigAsset actionConfig;
    }
}
