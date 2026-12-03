using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionSystem.InputSystem
{
    [Serializable]
    public sealed class InputActionBinding
    {
        [SerializeField, HideInInspector] private string _entryId;
        [SerializeField] private string _codeName;
        [SerializeField] private InputDefinition _definition;
        [SerializeField] private InputActionReference _action;
        [Tooltip("可选：绑定配置了 Hold Interaction 的独立 Action；达到其阈值时发送一次 Held。")]
        [SerializeField] private InputActionReference _holdAction;

        public string EntryId => _entryId;
        public string CodeName => _codeName;
        public InputDefinition Definition => _definition;
        internal InputActionReference Action => _action;
        internal InputActionReference HoldAction => _holdAction;
#if UNITY_EDITOR
        // 原生引用仅供编辑器制作/校验；业务运行时消费 InputDefinition 和统一状态。
        public InputActionReference EditorAction => _action;
        public InputActionReference EditorHoldAction => _holdAction;
#endif

        public InputActionBinding(InputDefinition definition, InputActionReference action,
            InputActionReference holdAction = null, string codeName = null)
        {
            _entryId = Guid.NewGuid().ToString("N");
            _codeName = codeName ?? (definition != null ? definition.name : string.Empty);
            _definition = definition;
            _action = action;
            _holdAction = holdAction;
        }

        // 改名、排序不改标识；仅新条目、缺失标识或同集复制产生的重复标识需要分配。
        internal bool EnsureEntryId(HashSet<string> assigned)
        {
            if (!string.IsNullOrEmpty(_entryId) && assigned.Add(_entryId))
                return false;

            do { _entryId = Guid.NewGuid().ToString("N"); }
            while (!assigned.Add(_entryId));
            return true;
        }
    }

    /// <summary>供项目扩展发送的事件引用；不映射设备，也不自动产生输入阶段。</summary>
    [Serializable]
    public sealed class InputEventBinding
    {
        [SerializeField, HideInInspector] private string _entryId;
        [SerializeField] private string _codeName;
        [SerializeField] private EventDefinition _definition;
        public string EntryId => _entryId;
        public string CodeName => _codeName;
        public EventDefinition Definition => _definition;

        internal bool EnsureEntryId(HashSet<string> assigned)
        {
            if (!string.IsNullOrEmpty(_entryId) && assigned.Add(_entryId)) return false;
            do { _entryId = Guid.NewGuid().ToString("N"); }
            while (!assigned.Add(_entryId));
            return true;
        }
    }

    /// <summary>保留已发布的访问成员身份；改名留下别名，移除后仍可编译并查询可用性。</summary>
    [Serializable]
    public sealed class GeneratedInputMember
    {
        [SerializeField] private string _entryId;
        [SerializeField] private string _codeName;
        [SerializeField] private bool _isEvent;
        public string EntryId => _entryId;
        public string CodeName => _codeName;
        public bool IsEvent => _isEvent;
        public GeneratedInputMember(string entryId, string codeName, bool isEvent)
        { _entryId = entryId; _codeName = codeName; _isEvent = isEvent; }
    }

    /// <summary>ActionSystem 内置输入绑定集；设备配置以 SourceAsset 为准，不复制键位和交互参数。</summary>
    [CreateAssetMenu(fileName = "InputBindings", menuName = "Action System/Input System Bindings")]
    public sealed class InputBindingAsset : ScriptableObject
    {
        [Tooltip("本绑定集引用的唯一 InputActionAsset，可使用其中多个 ActionMap。")]
        [SerializeField] private InputActionAsset _sourceAsset;
        [SerializeField] private List<InputActionBinding> _bindings = new List<InputActionBinding>();
        [SerializeField] private List<InputEventBinding> _events = new();
        [SerializeField, HideInInspector] private List<GeneratedInputMember> _generatedMembers = new();
        [SerializeField] private bool _generateAccessClass;
        [SerializeField] private string _generatedClassName = "PlayerInputs";
        [SerializeField] private string _generatedNamespace = "GeneratedInputs";
        [SerializeField] private string _generatedFilePath = "Assets/Generated/Input/PlayerInputs.cs";

        // 仅记录生成产物身份，编辑器移动输出路径时保留其 .meta；运行时不读取它。
        [SerializeField, HideInInspector] private string _generatedScriptGuid;

        public string GeneratedScriptGuid => _generatedScriptGuid;
        internal InputActionAsset SourceAsset => _sourceAsset;
#if UNITY_EDITOR
        public InputActionAsset EditorSourceAsset => _sourceAsset;
#endif
        public IReadOnlyList<InputActionBinding> Bindings => _bindings.AsReadOnly();
        public IReadOnlyList<InputEventBinding> Events => _events.AsReadOnly();
        public IReadOnlyList<GeneratedInputMember> GeneratedMembers => _generatedMembers.AsReadOnly();
#if UNITY_EDITOR
        public void RecordGeneratedMembers(List<GeneratedInputMember> members) => _generatedMembers = members;
#endif
        public bool GenerateAccessClass => _generateAccessClass;
        public string GeneratedClassName => _generatedClassName;
        public string GeneratedNamespace => _generatedNamespace;
        public string GeneratedFilePath => _generatedFilePath;

        /// <summary>为新建/旧配置补齐标识；返回是否改动，供编辑器按需标脏和保存。</summary>
        public bool EnsureEntryIds()
        {
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            bool changed = false;
            foreach (var binding in _bindings)
                if (binding != null)
                    changed |= binding.EnsureEntryId(assigned);
            foreach (var entry in _events)
                if (entry != null) changed |= entry.EnsureEntryId(assigned);
            return changed;
        }

#if UNITY_EDITOR
        private void OnValidate() => EnsureEntryIds();
#endif
    }
}
