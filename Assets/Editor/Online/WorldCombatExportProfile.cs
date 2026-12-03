using System;
using Game.GamePlay;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.Editor.Online
{
    [CreateAssetMenu(menuName = "Config/Online/World Combat Export Profile")]
    internal sealed class WorldCombatExportProfile : ScriptableObject
    {
        public WorldActionExportProfile Movement;
        public AS.ActionConfigAsset[] Attacks;
        public AS.InputDefinition LightAttack;
        public HitEffectCatalog HitEffects;
        public WorldCombatExportTarget Target = new();
    }

    [Serializable]
    internal sealed class WorldCombatExportData : WorldActionExportData
    {
        public WorldCombatExportAttack[] attacks;
        public WorldCombatExportTarget target;
    }

    [Serializable]
    internal sealed class WorldCombatExportAttack
    {
        public int actionId;
        public int turnEndUs;
        public WorldCombatExportAnimation[] animations;
        public WorldCombatExportHit[] hits;
    }

    [Serializable]
    internal sealed class WorldCombatExportHit
    {
        public string clipId;
        public int sampleUs;
        public float radius;
        public float height;
        public float angle;
        public float offsetY;
        public int hitEffectId;
        public float damageMultiplier;
    }

    [Serializable]
    internal sealed class WorldCombatExportAnimation
    {
        public string guid;
        public long fileId;
        public int startUs;
        public int endUs;
        public int blendUs;
    }

    [Serializable]
    internal sealed class WorldCombatExportTarget
    {
        public float x = -7;
        public float y = 1;
        public float z = 4.5f;
        public float radius = 0.35f;
        public float halfHeight = 0.75f;
        public int hp = 500;
        public float defense = 20;
        public float attackerAttack = 100;
        public float aimRange = 6;
    }
}
