using System;
using ActionSystem;
using Game.GamePlay;
using UnityEngine;

namespace Game.App
{
    /// <summary>发布时绑定正式队伍、资产身份和表现模型，同一份目录服务本机与远端。</summary>
    [CreateAssetMenu(menuName = "Config/Online/Party Settings")]
    public sealed class OnlinePartySettings : ScriptableObject
    {
        [Serializable]
        public sealed class CharacterEntry
        {
            public int CharacterDefinitionId;
            public RoleConfigAsset Role;
            public GameObject Model;
            public ActionConfigAsset QuickAidAction;
            public ActionEntry[] Actions;
        }
        [Serializable]
        public sealed class ActionEntry
        {
            public string AssetGuid;
            public ActionConfigAsset Asset;
        }
        [Serializable]
        public sealed class SemanticEntry
        {
            public string AssetGuid;
            public UnityEngine.Object Asset;
        }

        [Serializable]
        public sealed class PracticeTarget
        {
            public Vector3 Center = new(-7f, 1f, 4.5f);
            [Min(.01f)] public float Radius = .35f;
            [Min(.01f)] public float HalfHeight = .75f;
            [Min(1)] public int Health = 50000;
            [Min(0)] public float Defense = 20f;
        }

        [Serializable]
        public sealed class EnemyEntry
        {
            public MonsterConfigAsset Config;
            public GameObject Model;
            public Vector3 Spawn;
            [Min(1)] public int Health = 99999;
            [Min(0)] public float Attack = 850;
            [Min(0)] public float Defense = 20;
            [Min(0)] public int Resilience = 1;
            [Min(1)] public int MaxDaze = 100;
            [Min(0)] public float RespawnSeconds = 8;
            [HideInInspector] public ActionEntry[] Actions;
        }

        [Tooltip("场地四面墙后侧的安全边界，X/Z 对应 Rect 的 X/Y。")]
        public Rect Arena = new(-44.4f, -25.7f, 91.9f, 54.8f);
        public EnemyEntry Enemy;
        public PracticeTarget Target = new();
        public TeamConfigAsset Team;
        public ActionSystemConfig ActionSystem;
        [Min(0f)] public float QuickAidWindowSeconds = 3f;
        public TextAsset Catalog;
        public CharacterEntry[] Characters;
        public SemanticEntry[] Semantics;
    }
}
