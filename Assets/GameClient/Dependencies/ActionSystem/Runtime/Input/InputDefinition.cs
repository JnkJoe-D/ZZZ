using UnityEngine;

namespace ActionSystem
{
    public enum InputValueKind
    {
        Button,
        Float,
        Vector2
    }

    /// <summary>语义标识与值类型，不包含设备键位或角色状态。</summary>
    [CreateAssetMenu(fileName = "Input", menuName = "Action System/Input Definition")]
    public sealed class InputDefinition : ScriptableObject
    {
        [SerializeField] private string _semanticName;
        [SerializeField] private InputValueKind _valueKind;

        public string SemanticName => _semanticName;
        public InputValueKind ValueKind => _valueKind;
    }
}
