using System;
using System.Collections;
using System.Collections.Generic;
using Game.Framework;
using Game.GamePlay;
using Game.GamePlay.Online;
using Game.UI;
using UnityEngine;
using YooAsset;
using AS = global::ActionSystem;

namespace Game.App
{
    /// <summary>联机地图角色目录与对应的客户端资源。与场景同生命周期。</summary>
    internal sealed class OnlineCharacterPilot : IDisposable
    {
        private readonly Dictionary<int, OnlineAuthorityActions> _actions = new();
        private AssetHandle _settingsHandle;
        private AssetHandle _payloadHandle;
        private AssetHandle _manifestHandle;
        private OnlineCharacterPilotSettings _settings;

        public OnlineCharacterPresentation Presentation => _settings.Presentation;
        public IReadOnlyDictionary<int, OnlineAuthorityActions> Actions => _actions;
        public OnlineWorldCompatibility Compatibility { get; private set; }
        public float AimRange { get; private set; }
        public string Failure { get; private set; }

        public IEnumerator Prepare(ResourceManager resources)
        {
            _settingsHandle = resources.OpenAssetAsync<OnlineCharacterPilotSettings>(OnlineCharacterPilotSettings.Address);
            yield return _settingsHandle;
            _settings = _settingsHandle.AssetObject as OnlineCharacterPilotSettings;

            _manifestHandle = resources.OpenAssetAsync<TextAsset>(OnlineWorldCompatibility.CharacterMapAddress);
            yield return _manifestHandle;
            OnlineWorldCompatibility.CharacterMap map = null;
            Dictionary<int, OnlineCharacterPilotSettings.Entry> roles = null;
            try
            {
                map = OnlineWorldCompatibility.ReadCharacterMap(_manifestHandle.AssetObject as TextAsset, out var compatibility);
                Compatibility = compatibility;
                roles = ReadConfiguredRoles();
                if (roles.Count != map.roles.Length)
                    throw new InvalidOperationException("联机角色与地图目录的条目数量不一致。");
            }
            catch (Exception error) { Fail(error); }
            finally { Release(ref _manifestHandle); }
            if (Failure != null) yield break;

            foreach (var entry in map.roles)
            {
                _payloadHandle = resources.OpenAssetAsync<TextAsset>(entry.payload);
                _manifestHandle = resources.OpenAssetAsync<TextAsset>(entry.manifest);
                yield return _payloadHandle;
                yield return _manifestHandle;
                try
                {
                    if (!roles.TryGetValue(entry.characterDefinitionId, out var role))
                        throw new InvalidOperationException($"缺少角色 {entry.characterDefinitionId} 的联机配置。");
                    var payload = _payloadHandle.AssetObject as TextAsset;
                    if (!OnlineWorldCompatibility.TryReadPack(payload, _manifestHandle.AssetObject as TextAsset,
                            out var child, out var error, OnlineWorldCompatibility.CombatSchema))
                        throw new InvalidOperationException(error);
                    if (!child.MatchesHash(entry.sha256))
                        throw new InvalidOperationException($"角色 {entry.characterDefinitionId} 的动作与地图目录的校验值不符。");

                    _actions.Add(entry.characterDefinitionId,
                        new OnlineAuthorityActions(payload.text, entry.characterDefinitionId, role.Role, true,
                            ReadPublishedActions(role)));
                }
                catch (Exception error) { Fail(error); }
                finally
                {
                    Release(ref _payloadHandle);
                    Release(ref _manifestHandle);
                }
                if (Failure != null) yield break;
            }

            AimRange = _actions[map.targetCharacterDefinitionId].CombatAimRange;
        }

        private Dictionary<int, OnlineCharacterPilotSettings.Entry> ReadConfiguredRoles()
        {
            if (_settings == null || _settings.Presentation == null || _settings.ActionSystem == null ||
                _settings.Characters == null)
                throw new InvalidOperationException("联机地图缺少角色配置、表现或动作系统设置。");

            var result = new Dictionary<int, OnlineCharacterPilotSettings.Entry>();
            foreach (var entry in _settings.Characters)
            {
                var model = entry == null ? null : Presentation.Find(entry.CharacterDefinitionId)?.Model;
                if (entry == null || entry.CharacterDefinitionId <= 0 || entry.Role == null ||
                    model == null || model.GetComponentInChildren<Animator>(true) == null ||
                    model.GetComponentInChildren<CharacterEntity>(true) != null ||
                    !result.TryAdd(entry.CharacterDefinitionId, entry))
                    throw new InvalidOperationException($"联机角色 {entry?.CharacterDefinitionId} 的模型或配置无效。");
            }
            return result;
        }

        private static Dictionary<string, AS.ActionConfigAsset> ReadPublishedActions(OnlineCharacterPilotSettings.Entry role)
        {
            var result = new Dictionary<string, AS.ActionConfigAsset>(StringComparer.OrdinalIgnoreCase);
            if (role.Actions == null || role.Actions.Length == 0)
                throw new InvalidOperationException($"角色 {role.CharacterDefinitionId} 缺少精确动作引用。");

            foreach (var entry in role.Actions)
            {
                if (entry == null || entry.Asset == null || !Guid.TryParseExact(entry.AssetGuid, "N", out _) ||
                    !result.TryAdd(entry.AssetGuid, entry.Asset))
                    throw new InvalidOperationException($"角色 {role.CharacterDefinitionId} 的发布动作引用无效或重复。");
#if UNITY_EDITOR
                var path = UnityEditor.AssetDatabase.GetAssetPath(entry.Asset);
                var actual = UnityEditor.AssetDatabase.AssetPathToGUID(path);
                if (!string.Equals(actual, entry.AssetGuid, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"角色 {role.CharacterDefinitionId} 的动作引用与发布 GUID 不一致，{path}。");
#endif
            }
            return result;
        }

        public OnlineMotionCatalog FindMotion(int definitionId) =>
            _actions.TryGetValue(definitionId, out var actions) ? actions.Motion : null;

        public OnlineAuthorityInput CreateInput(int definitionId, Transform camera) =>
            new OnlineAuthorityInput(_settings.ActionSystem, camera, true, _actions[definitionId].Motion.SupportsEvade,
                forwardMoveSemantics: true);

        private void Fail(Exception error)
        {
            GLog.Exception(LogTags.Network, error);
            Failure = $"联机角色目录装配失败，{error.Message}";
            Dispose();
        }

        public void Dispose()
        {
            foreach (var actions in _actions.Values)
                actions.Dispose();
            _actions.Clear();
            Release(ref _settingsHandle);
            Release(ref _payloadHandle);
            Release(ref _manifestHandle);
        }

        private static void Release(ref AssetHandle handle)
        {
            if (handle?.IsValid == true) handle.Release();
            handle = null;
        }
    }
}
