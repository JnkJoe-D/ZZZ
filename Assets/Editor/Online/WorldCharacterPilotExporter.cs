using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace Game.Editor.Online
{
    internal static class WorldCharacterPilotExporter
    {
        private const int MapRevision = 4;
        private const int TargetCharacterDefinitionId = 1;
        private const string EllenFolder = "Assets/Configs/Online/Combat";
        internal const string PublishedFolder = "Assets/Configs/Online/Characters";
        internal const string QingYiProfile = "Assets/Editor/Online/QingYiWorldCombatExport.asset";
        internal const string CatalogFile = "world-map-catalog.json";

        [MenuItem("Tools/Online/Publish NetworkActionDemoE02 Data")]
        private static void Publish()
        {
            var output = EditorUtility.OpenFolderPanel("导出双角色服务端数据", "", "");
            if (string.IsNullOrEmpty(output)) return;
            Export(output);
        }

        internal static void Export(string serverFolder)
        {
            var qingyi = AssetDatabase.LoadAssetAtPath<WorldCombatExportProfile>(QingYiProfile);
            var release = Path.Combine(Path.GetFullPath(PublishedFolder), "..", "..", "..", "..", ".tmp", "world-character-release");
            WorldCombatActionExporter.Export(qingyi, release, compactPayload: true);
            var roles = new[]
            {
                ReadRole(1, EllenFolder, "world-actions-v2", "world-combat-manifest"),
                ReadRole(qingyi.Movement.CharacterDefinitionId, release,
                    "qingyi-world-actions-v2", "qingyi-world-combat-manifest")
            };
            if (roles[1].Id <= roles[0].Id)
                throw new InvalidDataException("地图试点的角色定义 ID 必须互异且升序。");
            var map = new MapData
            {
                schemaVersion = WorldCombatActionExporter.SchemaVersion,
                mapRevision = MapRevision,
                targetCharacterDefinitionId = TargetCharacterDefinitionId,
                roles = roles.Select(role => new RoleData
                {
                    characterDefinitionId = role.Id, payload = role.PayloadName,
                    manifest = role.ManifestName, sha256 = role.Sha256
                }).ToArray()
            };

            Directory.CreateDirectory(PublishedFolder);
            WriteRole(roles[1], PublishedFolder);
            var catalog = WorldActionExporter.Serialize(map);
            File.WriteAllBytes(Path.Combine(PublishedFolder, CatalogFile), catalog);

            Directory.CreateDirectory(serverFolder);
            foreach (var role in roles) WriteRole(role, serverFolder);
            File.WriteAllBytes(Path.Combine(serverFolder, CatalogFile), catalog);
            AssetDatabase.Refresh();
        }

        private static (int Id, string PayloadName, string ManifestName, byte[] Payload, byte[] Manifest, string Sha256)
            ReadRole(int id, string folder, string payloadName, string manifestName)
        {
            var payload = File.ReadAllBytes(Path.Combine(folder, WorldCombatActionExporter.PayloadName));
            var manifest = File.ReadAllBytes(Path.Combine(folder, WorldCombatActionExporter.ManifestName));
            var description = UnityEngine.JsonUtility.FromJson<WorldActionExportManifest>(System.Text.Encoding.UTF8.GetString(manifest));
            string digest = WorldActionExporter.Hash(payload);
            if (description.schemaVersion != WorldCombatActionExporter.SchemaVersion || description.sha256 != digest)
                throw new InvalidDataException($"角色 {id} 的发布文件与校验清单不匹配。");
            return (id, payloadName, manifestName, payload, manifest, digest);
        }

        private static void WriteRole(
            (int Id, string PayloadName, string ManifestName, byte[] Payload, byte[] Manifest, string Sha256) role, string folder)
        {
            File.WriteAllBytes(Path.Combine(folder, role.PayloadName + ".json"), role.Payload);
            File.WriteAllBytes(Path.Combine(folder, role.ManifestName + ".json"), role.Manifest);
        }

        [Serializable]
        private sealed class MapData
        {
            public int schemaVersion;
            public int mapRevision;
            public int targetCharacterDefinitionId;
            public RoleData[] roles;
        }

        [Serializable]
        private sealed class RoleData
        {
            public int characterDefinitionId;
            public string payload;
            public string manifest;
            public string sha256;
        }
    }
}
