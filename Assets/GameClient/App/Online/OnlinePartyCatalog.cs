using System;
using System.Collections.Generic;
using ActionSystem;
using Game.GamePlay;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.App
{
    internal sealed class OnlinePartyCatalog
    {
        public readonly OnlinePartySettings Settings;
        private readonly Dictionary<int, OnlinePartySettings.CharacterEntry> _roles = new();
        private readonly Dictionary<CharacterConfigAsset, int> _definitions = new();
        private readonly Dictionary<Object, string> _ids = new();
        private readonly Dictionary<string, ActionConfigAsset> _actions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EventDefinition> _events = new(StringComparer.Ordinal);
        private readonly Dictionary<ActionRoute, string> _routes = new();

        public OnlinePartyCatalog(OnlinePartySettings settings)
        {
            Settings = settings;
            foreach (var role in settings.Characters)
            {
                _roles.Add(role.CharacterDefinitionId, role);
                _definitions.Add(role.Role, role.CharacterDefinitionId);
                foreach (var entry in role.Actions)
                {
                    Register(entry.Asset, entry.AssetGuid);
                    if (_actions.TryGetValue(entry.AssetGuid, out var existing) && existing != entry.Asset)
                        throw new InvalidOperationException("已发布的动作 GUID 对应多个资产：" + entry.AssetGuid);
                    _actions[entry.AssetGuid] = entry.Asset;
                    IndexRoutes(entry.AssetGuid, entry.Asset.Routes);
                }
            }
            if (settings.Enemy?.Config != null)
            {
                foreach (var entry in settings.Enemy.Actions)
                {
                    Register(entry.Asset, entry.AssetGuid);
                    _actions.Add(entry.AssetGuid, entry.Asset);
                }
            }
            foreach (var item in settings.Semantics)
            {
                Register(item.Asset, item.AssetGuid);
                if (item.Asset is EventDefinition signal) _events[item.AssetGuid] = signal;
                if (item.Asset is ActionRouteSetAsset set) IndexRoutes(item.AssetGuid, set.Routes);
            }
        }

        private void Register(Object asset, string id)
        {
            if (asset == null || !Guid.TryParseExact(id, "N", out _) ||
                (_ids.TryGetValue(asset, out var existing) && existing != id))
                throw new InvalidOperationException("联机动作或语义的发布标识无效：" + id);
            _ids[asset] = id;
        }

        private void IndexRoutes(string owner, List<ActionRoute> routes)
        {
            if (routes == null) return;
            for (int i = 0; i < routes.Count; i++)
                if (routes[i] != null) _routes[routes[i]] = owner + ":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public bool IsChainAttack(int role, ActionConfigAsset action) =>
            action != null && _roles.TryGetValue(role, out var entry) && entry.ChainAttackAction == action;

        public float ChainEntryYaw(int role, ActionConfigAsset action, float phase)
        {
            var entry = _roles[role];
            var samples = entry.ChainEntryTurns;
            if (action != entry.ChainAttackAction || samples == null || samples.Length < 2 || phase <= 0f) return 0f;
            int i = 1;
            while (i + 1 < samples.Length && phase > samples[i].x) i++;
            var a = samples[i - 1];
            var b = samples[i];
            return Mathf.Lerp(a.y, b.y, Mathf.InverseLerp(a.x, b.x, phase));
        }

        public bool IsEnemy(int id) => Settings.Enemy?.Config != null && id == Settings.Enemy.Config.ID;
        public GameObject Model(int id) => IsEnemy(id) ? Settings.Enemy.Model : _roles[id].Model;
        public int Definition(CharacterConfigAsset asset) => _definitions[asset];
        public string Id(Object obj) => _ids.TryGetValue(obj, out var id) ? id :
            throw new InvalidOperationException("当前联机发布目录未收录资产：" + obj.name);
        public bool TryId(Object value, out string id) => _ids.TryGetValue(value, out id);
        public bool TryEvent(string guid, out EventDefinition signal) => _events.TryGetValue(guid, out signal);
        public string RouteKey(ActionRoute route) => _routes[route];
        // 本机与观察端均可播放作者跨角色引用的动作。成员归属和准入由权威路由检查。
        public ActionConfigAsset Action(int role, string guid) => (IsEnemy(role) || _roles.ContainsKey(role)) && _actions.TryGetValue(guid, out var action)
            ? action : throw new InvalidOperationException($"角色 {role} 收到未登记的角色或动作 {guid}。");
    }
}
