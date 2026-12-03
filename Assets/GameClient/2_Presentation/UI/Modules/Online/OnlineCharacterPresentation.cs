using System;
using UnityEngine;

namespace Game.UI
{
    /// <summary>服务器角色定义与联机展示资源的对应关系。</summary>
    [CreateAssetMenu(menuName = "Config/Online/Character Presentation")]
    internal sealed class OnlineCharacterPresentation : ScriptableObject
    {
        public const string Address = "OnlineCharacterPresentation";

        [Serializable]
        internal sealed class Entry
        {
            [Min(1)] public int CharacterDefinitionId;
            public GameObject Model;
            public AnimationClip Idle;
            public AnimationClip Move;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        public Entry Find(int characterDefinitionId)
        {
            foreach (var entry in _entries)
            {
                if (entry != null && entry.CharacterDefinitionId == characterDefinitionId)
                    return entry;
            }
            return null;
        }
    }
}
