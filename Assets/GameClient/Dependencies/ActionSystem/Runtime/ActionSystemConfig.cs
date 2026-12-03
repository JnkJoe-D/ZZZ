using ActionSystem.InputSystem;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>总控与编辑器共用的静态配置；不存放 Player 的输入状态或播放进度。</summary>
    [CreateAssetMenu(fileName = "ActionSystemConfig", menuName = "Action System/System Config")]
    public sealed class ActionSystemConfig : ScriptableObject
    {
        [SerializeField] private InputBindingAsset _defaultInputBindings;

        public InputBindingAsset DefaultInputBindings => _defaultInputBindings;
    }
}
