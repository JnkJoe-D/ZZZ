using System;
using System.Collections.Generic;

namespace Game.GamePlay.Online
{
    internal sealed class OnlineCharacter
    {
        public long Id { get; }
        public int DefinitionId { get; }
        public int Level { get; }
        public int Experience { get; }

        public OnlineCharacter(long id, int definitionId, int level, int experience)
        {
            Id = id;
            DefinitionId = definitionId;
            Level = level;
            Experience = experience;
        }
    }

    internal sealed class OnlineRoster
    {
        public long PlayerId { get; }
        public string Realm { get; }
        public long ActiveCharacterId { get; }
        public int TrainingCredits { get; }
        public IReadOnlyList<OnlineCharacter> Characters { get; }
        public OnlineCharacter ActiveCharacter
        {
            get
            {
                foreach (var character in Characters)
                    if (character.Id == ActiveCharacterId)
                        return character;
                return null;
            }
        }

        public OnlineRoster(long playerId, string realm, long activeCharacterId, int credits, OnlineCharacter[] characters)
        {
            PlayerId = playerId;
            Realm = realm;
            ActiveCharacterId = activeCharacterId;
            TrainingCredits = credits;
            Characters = Array.AsReadOnly(characters);
        }
    }
}
