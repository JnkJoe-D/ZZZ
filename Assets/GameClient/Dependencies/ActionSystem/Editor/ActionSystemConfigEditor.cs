using UnityEditor;

namespace ActionSystem.Editor
{
    /// <summary>共享配置从 Inspector 修改时，同步失效输入选择缓存。</summary>
    [CustomEditor(typeof(ActionSystemConfig)), CanEditMultipleObjects]
    public sealed class ActionSystemConfigEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (DrawDefaultInspector()) InputEditorContext.SettingsChanged();
        }
    }
}
