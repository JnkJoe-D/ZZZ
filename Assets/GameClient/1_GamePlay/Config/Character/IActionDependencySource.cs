using System.Collections.Generic;

namespace Game.GamePlay
{
    /// <summary>业务配置显式声明所引用的动作，不反射扫描运行时对象。</summary>
    public interface IActionDependencySource
    {
        IEnumerable<global::ActionSystem.ActionConfigAsset> GetActionDependencies();
    }
}
