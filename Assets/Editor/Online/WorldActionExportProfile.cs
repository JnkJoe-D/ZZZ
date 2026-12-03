using System;
using Game.GamePlay;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.Editor.Online
{
    [CreateAssetMenu(menuName = "Config/Online/World Action Export Profile")]
    internal sealed class WorldActionExportProfile : ScriptableObject
    {
        [Min(1)] public int CharacterDefinitionId;
        public RoleConfigAsset Role;
        public AS.ActionConfigAsset RootAction;
        public AS.ActionConfigAsset[] Actions = Array.Empty<AS.ActionConfigAsset>();
        public AS.InputDefinition Move;
        public AS.InputDefinition Evade;
        public AS.EventDefinition LostRawMove;
        public AS.EventDefinition LostMove;
        public AS.EventDefinition[] ExcludedEvents = Array.Empty<AS.EventDefinition>();
        public TextAsset SkillTable;
        public TextAsset BuffTable;
    }
}
