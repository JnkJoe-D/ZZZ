using UnityEngine;

namespace ActionSystem
{
    [CreateAssetMenu(fileName = "Event", menuName = "Action System/Event Definition")]
    public sealed class EventDefinition : ScriptableObject
    {
        [SerializeField] private string _semanticName;
        public string SemanticName => _semanticName;
    }
}
