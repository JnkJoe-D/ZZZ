using System;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.Online
{
    /// <summary>联机动作试点使用的正式角色和输入配置。</summary>
    internal sealed class OnlineActionPilotSettings : ScriptableObject
    {
        public const string Address = "OnlineActionPilotSettings";

        [Serializable]
        internal struct ReplicatedAction
        {
            public AS.ActionConfigAsset Action;
            public AnimationClip Clip;
        }

        [Min(1)] public int CharacterDefinitionId;
        public RoleConfigAsset Role;
        public AS.ActionSystemConfig ActionSystem;
        [SerializeField] private ReplicatedAction[] _replicatedActions = Array.Empty<ReplicatedAction>();

        public AnimationClip FindReplicatedClip(int actionId)
        {
            foreach (var entry in _replicatedActions)
                if (entry.Action != null && entry.Action.ID == actionId && entry.Clip != null && !entry.Clip.isLooping)
                    return entry.Clip;

            return null;
        }
    }
}
