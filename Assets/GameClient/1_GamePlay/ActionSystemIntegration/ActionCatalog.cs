using System;
using System.Collections.Generic;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>只收集业务配置的外部入口；动作图递归及资源准备继续交给 Host。</summary>
    public static class ActionCatalog
    {
        public static AS.ActionConfigAsset[] Collect(CharacterConfigAsset config, AS.ActionConfigAsset root)
        {
            if (config == null || root == null)
                throw new InvalidOperationException("动作装配需要角色配置及根动作。");
            var actions = new HashSet<AS.ActionConfigAsset> { root };
            foreach (var action in config.GetExternalActionConfigs()) if (action != null) actions.Add(action);
            var result = new AS.ActionConfigAsset[actions.Count]; actions.CopyTo(result); return result;
        }
    }
}
