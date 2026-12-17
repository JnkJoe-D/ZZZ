using System.Collections.Generic;
using UnityEngine;

namespace Game.GamePlay
{
    public class StatusModule : IEntityModule
    {
        public AttributeSet Attributes { get; } = new();
        public BuffContainer Buffs { get; } = new();

        private CharacterEntity _owner;
        private readonly HashSet<string> _immuneTags = new();
        private IStatusDataProvider _dataProvider;

        public void Initialize(CharacterEntity owner)
        {
            Init(owner, null, 1);
        }

        public void LogicTick(float logicDeltaTime)
        {
            Tick(logicDeltaTime);
        }

        public void Dispose()
        {
            Clear();
            _owner = null;
        }

        public void Init(CharacterEntity owner, IStatusDataProvider dataProvider, int level = 1)
        {
            _owner = owner;
            Attributes.Init(owner);
            Buffs.Init(owner);
            _immuneTags.Clear();
            _dataProvider = dataProvider;

            if (dataProvider == null) return;

            foreach (var attr in dataProvider.GetInitialAttributes(level))
            {
                Attributes.Register(attr);
            }

            foreach (var tag in dataProvider.GetImmuneTags())
            {
                _immuneTags.Add(tag);
            }
        }

        private void Tick(float deltaTime)
        {
            Attributes.Tick(deltaTime);
            Buffs.Tick(deltaTime);
        }

        public void Clear()
        {
            Buffs.Clear();
            Attributes.Clear();
            _immuneTags.Clear();
        }

        public bool IsTagImmune(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            return _immuneTags.Contains(tag);
        }

        public void AddImmuneTag(string tag)
        {
            if (!string.IsNullOrEmpty(tag)) _immuneTags.Add(tag);
        }

        public void RemoveImmuneTag(string tag)
        {
            if (!string.IsNullOrEmpty(tag)) _immuneTags.Remove(tag);
        }

        public bool IsBuffImmune(cfg.ZZZ.Buff buffDef)
        {
            if (buffDef == null || buffDef.Tags == null || buffDef.Tags.Count == 0) return false;

            for (int i = 0; i < buffDef.Tags.Count; i++)
            {
                if (IsTagImmune(buffDef.Tags[i]))
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsBuffImmune(int buffId)
        {
            var config = BuffConfigAsset.Find(buffId);
            if (!config) return false;
            var def = ConfigManager.Instance?.Tables?.TbBuff?.GetOrDefault(config.logicBuffId);
            return def != null && IsBuffImmune(def);
        }

        public float GetEXSpecialAttackCost(int skillId)
        {
            return _dataProvider?.GetEXSpecialAttackCost(skillId) ?? 0f;
        }
    }
}
