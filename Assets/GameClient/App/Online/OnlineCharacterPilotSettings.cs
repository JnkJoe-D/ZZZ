using System;
using Game.GamePlay;
using Game.UI;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.App
{
    [CreateAssetMenu(menuName = "Config/Online/Character Pilot Settings")]
    internal sealed class OnlineCharacterPilotSettings : ScriptableObject
    {
        public const string Address = "OnlineCharacterPilotSettings";

        [Serializable]
        public sealed class ActionEntry
        {
            public string AssetGuid;
            public AS.ActionConfigAsset Asset;
        }

        [Serializable]
        public sealed class Entry
        {
            [Min(1)] public int CharacterDefinitionId;
            public RoleConfigAsset Role;
            public ActionEntry[] Actions = Array.Empty<ActionEntry>();
        }

        public OnlineCharacterPresentation Presentation;
        public AS.ActionSystemConfig ActionSystem;
        public Entry[] Characters = Array.Empty<Entry>();
    }
}
