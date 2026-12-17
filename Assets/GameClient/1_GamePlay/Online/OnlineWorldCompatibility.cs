using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Game.Online.Protocol;
using UnityEngine;

namespace Game.GamePlay.Online
{
    internal readonly struct OnlineWorldCompatibility
    {
        public const string PayloadAddress = "world-actions-v1";
        public const string ManifestAddress = "world-actions-manifest";
        private const uint LegacyMapRevision = 1;
        private const uint ActionMapRevision = 3;
        public const int MovementSchema = 1;
        public const int CombatSchema = 2;
        public const int CharacterPilotMode = 3;
        private const uint CharacterMapRevision = 4;
        public const string CharacterMapAddress = "world-map-catalog";
        public const string CombatPayloadAddress = "world-actions-v2";
        public const string CombatManifestAddress = "world-combat-manifest";

        [Serializable]
        private sealed class Manifest
        {
            public int schemaVersion = 0;
            public string sha256 = string.Empty;
        }

        [Serializable]
        internal sealed class CharacterMap
        {
            public int schemaVersion;
            public int mapRevision;
            public int targetCharacterDefinitionId;
            public CharacterEntry[] roles;
        }

        [Serializable]
        internal sealed class CharacterEntry
        {
            public int characterDefinitionId;
            public string payload;
            public string manifest;
            public string sha256;
        }

        private readonly string _actionHash;
        private readonly uint _schema;
        private readonly uint _mapRevision;
        public bool UsesAuthority => _actionHash != null;
        public bool UsesCombat => _schema == CombatSchema;
        private const uint PartyMapRevision = 6;
        public bool UsesParty => (_schema == 3 || _schema == 4) && _mapRevision == PartyMapRevision;

        public static OnlineWorldCompatibility ForParty(TextAsset catalog)
        {
            if (catalog == null) throw new InvalidOperationException("联机队伍缺少发布目录。");
            int version = JsonUtility.FromJson<Manifest>(catalog.text)?.schemaVersion ?? 0;
            if (version != 3 && version != 4)
                throw new InvalidOperationException($"不支持的队伍动作图版本 {version}。");
            return new OnlineWorldCompatibility(Hash(catalog), version, PartyMapRevision);
        }
        public uint MapRevision => UsesAuthority ? _mapRevision : LegacyMapRevision;

        private OnlineWorldCompatibility(string actionHash, int schema, uint mapRevision)
        {
            _actionHash = actionHash;
            _schema = (uint)schema;
            _mapRevision = mapRevision;
        }

        public static CharacterMap ReadCharacterMap(TextAsset manifest, out OnlineWorldCompatibility compatibility)
        {
            if (manifest == null)
                throw new InvalidOperationException("联机角色地图清单缺失。");
            var map = JsonUtility.FromJson<CharacterMap>(manifest.text);
            if (map?.schemaVersion != CombatSchema || map.mapRevision != CharacterMapRevision ||
                map.roles == null || map.roles.Length == 0)
                throw new InvalidOperationException("联机角色地图版本或角色目录无效。");

            var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int previousId = 0;
            bool hasTarget = false;
            foreach (var role in map.roles)
            {
                if (role == null || role.characterDefinitionId <= previousId ||
                    !ValidAddress(role.payload) || !ValidAddress(role.manifest) ||
                    !addresses.Add(role.payload) || !addresses.Add(role.manifest) || !ValidHash(role.sha256))
                    throw new InvalidOperationException($"联机地图的角色清单项无效，位于定义 {previousId} 之后。");
                previousId = role.characterDefinitionId;
                hasTarget |= previousId == map.targetCharacterDefinitionId;
            }
            if (!hasTarget)
                throw new InvalidOperationException("联机角色地图缺少固定靶的数据来源。");

            compatibility = new OnlineWorldCompatibility(Hash(manifest), CombatSchema, CharacterMapRevision);
            return map;
        }

        private static bool ValidAddress(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_'))
                    return false;
            return true;
        }

        private static bool ValidHash(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value)
                if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        private static string Hash(TextAsset asset)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(asset.bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static bool TryReadPack(TextAsset payload, TextAsset manifest, out OnlineWorldCompatibility result,
            out string error, int expectedSchema = MovementSchema)
        {
            result = default;
            if (payload == null || manifest == null)
            {
                error = "联机动作数据包缺失，请重新构建 YooAsset 内置包。";
                return false;
            }

            Manifest data;
            try { data = JsonUtility.FromJson<Manifest>(manifest.text); }
            catch (ArgumentException)
            {
                error = "联机动作数据清单格式无效。";
                return false;
            }
            if (data?.schemaVersion != expectedSchema)
            {
                error = "联机动作数据版本不受当前客户端支持。";
                return false;
            }

            string hash = Hash(payload);
            if (!hash.Equals(data.sha256, StringComparison.OrdinalIgnoreCase))
            {
                error = "联机动作数据的 SHA-256 与清单不一致。";
                return false;
            }

            result = new OnlineWorldCompatibility(hash, expectedSchema, ActionMapRevision);
            error = null;
            return true;
        }

        public bool MatchesHash(string hash) => _actionHash != null &&
            _actionHash.Equals(hash, StringComparison.OrdinalIgnoreCase);

        public WorldCompatibility ToMessage() => UsesAuthority ? new WorldCompatibility
        {
            MapRevision = MapRevision,
            ActionSchemaVersion = _schema,
            ActionSha256 = _actionHash
        } : null;

        public bool Matches(WorldCompatibility reply) => !UsesAuthority
            ? reply == null || (reply.MapRevision == LegacyMapRevision && reply.ActionSchemaVersion == 0 &&
                reply.ActionSha256.Length == 0)
            : reply != null && reply.MapRevision == MapRevision &&
                reply.ActionSchemaVersion == _schema &&
                _actionHash.Equals(reply.ActionSha256, StringComparison.OrdinalIgnoreCase);
    }
}
