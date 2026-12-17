using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ATEditor;
using ATEditor.Editor;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;

namespace Game.Editor.Combat
{
    /// <summary>一份指令只负责一个已有动作。先在临时工作簿和时间轴副本中预检。</summary>
    public static class CombatInstruction
    {
        private const string Tool = "Tools/CombatAuthoring";
        private const string Sheet = "Configs/Datas/#ZZZ.Skill.xlsx";
        private const string Data = "Assets/Configs/zzz_tbskill.json";

        // 这些字段由 prepare.py 校验并归一化后反序列化。
#pragma warning disable CS0649
        [Serializable] private sealed class Plan
        {
            public string workspace, action;
            public Skill skill;
            public Effect[] hitEffects;
            public Hit[] clips;
            public string[] changes;
            public bool dataChanged;
        }

        [Serializable] private sealed class Skill { public int id; public string name; }
        [Serializable] private sealed class Effect
        {
            public int id;
            public string name;
            public bool create;
            public List<HitEffectEntry> effects;
        }

        [Serializable] private sealed class Hit
        {
            public string trackId, clipId;
            public int frame, durationFrames, hitEffectId, detectIndex, strikeIndex, layerMask;
            public float radius;
            public bool create;
        }
#pragma warning restore CS0649

        [MenuItem("Tools/Combat/战斗配表/预览差异")]
        public static void Preview() => Run(false);

        [MenuItem("Tools/Combat/战斗配表/应用指令")]
        public static void Apply() => Run(true);

        [MenuItem("Tools/Combat/战斗配表/核对已发布动作图")]
        public static void Verify() => Run(false, true);

        private static void Run(bool apply, bool verify = false)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "请先退出播放模式");
            string file = Environment.GetEnvironmentVariable("ZZZ_COMBAT_INSTRUCTION");
            if (!Application.isBatchMode)
                file = EditorUtility.OpenFilePanel("选择战斗配表指令", Path.GetFullPath(Tool), "json");
            if (string.IsNullOrEmpty(file) && !Application.isBatchMode) return;
            Require(File.Exists(file), "请用环境变量 ZZZ_COMBAT_INSTRUCTION 指定 JSON 指令文件");
            string temp = Path.GetFullPath("Temp/CombatAuthoring-" + Guid.NewGuid().ToString("N"));
            try
            {
                var plan = Prepare(Path.GetFullPath(file), temp, verify);
                var change = new Changes(plan, temp);
                string summary = change.Summary;
                if (verify) Require(!change.HasChanges, "正式源数据与指令仍有差异。\n" + summary);
                Debug.Log(summary);
                if (!apply || !change.HasChanges) return;
                if (!Application.isBatchMode && !EditorUtility.DisplayDialog("应用战斗配表", summary, "应用", "取消")) return;
                change.Commit();
                Debug.Log($"已更新技能 {plan.skill.id}。请发布正式动作图，再用 --verify-graph 核对。");
            }
            finally
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
        }

        private static Plan Prepare(string file, string temp, bool verify)
        {
            Require(!file.Contains("\"") && !temp.Contains("\""), "路径含非法引号");
            var info = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("ZZZ_PYTHON") ?? "python",
                Arguments = $"-B -X utf8 {Tool}/prepare.py \"{file}\" --stage \"{temp}\"" + (verify ? " --verify-graph" : ""),
                WorkingDirectory = Directory.GetCurrentDirectory(),
                RedirectStandardError = true, RedirectStandardOutput = true,
                StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false, CreateNoWindow = true
            };
            using var process = System.Diagnostics.Process.Start(info);
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(90000))
            {
                process.Kill();
                throw new TimeoutException("配表预检超时，未写入正式文件。");
            }
            Require(process.ExitCode == 0, errors.Result + output.Result);
            if (verify) Debug.Log(output.Result);
            return JsonUtility.FromJson<Plan>(File.ReadAllText(temp + "/plan.json", Encoding.UTF8));
        }

        private static void Require(bool valid, string reason)
        {
            if (!valid) throw new InvalidDataException(reason);
        }

        private static void Clean(Object obj)
        {
            Require(obj != null && !EditorUtility.IsDirty(obj), $"找不到资产或有尚未保存的编辑 {obj}");
        }

        private sealed class Changes
        {
            private readonly Plan _plan;
            private readonly string _temp;
            private readonly HitEffectCatalog _catalog;
            private readonly ActionTimeline _timeline;
            private readonly Dictionary<int, HitEffectAsset> _index;
            private readonly List<string> _lines;
            private readonly List<Effect> _changed = new();
            private readonly bool _editTimeline;
            private readonly HashSet<string> _files = new();
            private readonly Dictionary<string, byte[]> _backups;
            public bool HasChanges => _files.Count > 0;
            public string Summary => $"{_plan.workspace} / {_plan.skill.id} {_plan.skill.name}\n" +
                (HasChanges ? string.Join("\n", _lines) : "源表、技能 JSON、效果目录与打击片段均无变化。");

            public Changes(Plan plan, string temp)
            {
                _plan = plan;
                _temp = temp;
                _lines = new List<string>(plan.changes);
                if (plan.changes.Length > 0) _files.Add(Sheet);
                if (plan.dataChanged) { _files.Add(Data); _lines.Add("更新 Luban 技能 JSON"); }

                var action = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(plan.action);
                Clean(action);
                Require(action.ID == plan.skill.id && action.Name == plan.skill.name, "技能编号或名称与动作不一致");
                string folder = Path.GetDirectoryName(plan.action)?.Replace('\\', '/');
                foreach (var guid in AssetDatabase.FindAssets("t:ActionConfigAsset", new[] { folder }))
                {
                    var other = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    Require(other == action || other.ID != action.ID, $"同一动作目录已有重复技能 ID {action.ID}");
                }
                _timeline = action.Timeline;
                Clean(_timeline);
                string path = AssetDatabase.GetAssetPath(_timeline);
                var workspace = ATEditorWorkspaceDatabase.Instance.GetWorkspaceByAssetPath(path);
                Require(workspace?.Id == plan.workspace, "动作时间轴不属于指令工作区");
                _catalog = HitEffectEditorSource.Catalog;
                Clean(_catalog);
                _index = _catalog.BuildIndex();
                var range = HitEffectEditorSource.RangeFor(plan.workspace);
                foreach (var item in _index.Values)
                    if (plan.hitEffects.Any(e => e.id == item.Id) || plan.clips.Any(h => h.hitEffectId == item.Id))
                        Clean(item);
                foreach (var guid in AssetDatabase.FindAssets("t:HitEffectAsset", new[] { HitEffectEditorSource.DefinitionsDirectory }))
                {
                    var item = AssetDatabase.LoadAssetAtPath<HitEffectAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    Require(item != null && _index.TryGetValue(item.Id, out var registered) && registered == item,
                        $"存在漏挂或重复的命中效果 {AssetDatabase.GUIDToAssetPath(guid)}");
                }
                foreach (var effect in plan.hitEffects)
                {
                    Require(range.Contains(effect.id), $"命中 ID {effect.id} 超出工作区号段");
                    string assetPath = HitEffectEditorSource.AssetPath(effect.id);
                    if (_index.TryGetValue(effect.id, out var existing))
                    {
                        Require(existing.WorkspaceId == plan.workspace && existing.Name == effect.name,
                            $"命中 ID {effect.id} 已属于其他名称或工作区");
                        if (Same(existing, effect)) continue;
                        Require(!effect.create, $"新建指令不能覆盖不同的已有命中效果 {effect.id}");
                        assetPath = AssetDatabase.GetAssetPath(existing);
                        _lines.Add($"修改 {effect.id} {effect.name}，有序效果列表整体替换，影响所有引用此 ID 的动作");
                        _lines.Add($"原值 {Entries(existing.Effects)}\n新值 {Entries(effect.effects)}");
                    }
                    else
                    {
                        Require(effect.create && !File.Exists(assetPath) && !File.Exists(assetPath + ".meta"),
                            $"命中效果 {effect.id} 缺失或路径冲突。新增请显式指定 create");
                        _files.Add(HitEffectCatalog.AssetPath);
                        _lines.Add($"新建并登记 {effect.id} {effect.name} {Entries(effect.effects)}");
                    }
                    _changed.Add(effect);
                    _files.Add(assetPath);
                }

                var copy = Object.Instantiate(_timeline);
                try
                {
                    _editTimeline = PatchTimeline(copy, _lines);
                    if (_editTimeline) _files.Add(path);
                }
                finally { Object.DestroyImmediate(copy); }
                _backups = _files.ToDictionary(p => p, p => File.Exists(p) ? File.ReadAllBytes(p) : null);
            }

            private static bool Same(HitEffectAsset asset, Effect effect) =>
                asset.Effects.Select(v => JsonUtility.ToJson(v)).SequenceEqual(effect.effects.Select(v => JsonUtility.ToJson(v)));

            private static string Entries(IEnumerable<HitEffectEntry> entries) => string.Join(" | ", entries.Select(e =>
                $"{e.EffectType} {e.EffectTarget} {e.AttrId} {e.Value} {e.DamageElement} 暴击 {e.CanCrit} 增伤 {e.DamageBonus} 积蓄 {e.AnomalyBuildup} Buff {e.BuffId} 概率 {e.Chance} {e.TriggerPolicy} {e.HitReaction} 打断 {e.InterruptLevel}"));

            private bool PatchTimeline(ActionTimeline timeline, List<string> log)
            {
                var changed = new List<(CombatTrack track, HitClip clip)>();
                var all = timeline.AllTracks.ToArray();
                foreach (var hit in _plan.clips)
                {
                    var track = all.OfType<CombatTrack>().SingleOrDefault(t => t.trackId == hit.trackId);
                    Require(track != null && track.isEnabled && !track.isMuted && !track.isLocked &&
                            timeline.FindGroupContainingTrack(track) is { isEnabled: true, isLocked: false },
                        $"战斗轨不存在、未启用或已锁定 {hit.trackId}");
                    Require(_index.ContainsKey(hit.hitEffectId) || _changed.Any(e => e.id == hit.hitEffectId),
                        $"未登记的命中 ID {hit.hitEffectId}");
                    var existing = all.SelectMany(t => t.clips).SingleOrDefault(c => c.clipId == hit.clipId);
                    var clip = existing as HitClip;
                    if (existing == null)
                    {
                        Require(hit.create, $"找不到打击片段 {hit.clipId}，不会按时间猜测或自动新建");
                        clip = track.AddClip<HitClip>(hit.frame / 60f);
                        clip.clipId = hit.clipId;
                        clip.shape.shapeType = HitBoxType.Sector;
                        clip.shape.angle = 360f;
                        clip.positionOffset = Vector3.up;
                        clip.hitLayerMask = hit.layerMask;
                        clip.attackPolicy.serializedHitLayerMask = hit.layerMask;
                    }
                    Require(clip != null && track.clips.Contains(clip) && clip.isEnabled, $"打击片段类型、归属或启用状态错误 {hit.clipId}");
                    var sequence = clip.ReadSequence();
                    Require(hit.detectIndex >= 0 && hit.detectIndex < sequence.rounds.Length, $"检测索引不存在 {hit.clipId}/{hit.detectIndex}");
                    var round = sequence.rounds[hit.detectIndex];
                    Require(hit.strikeIndex >= 0 && hit.strikeIndex < round.strikes.Length, $"命中索引不存在 {hit.clipId}/{hit.detectIndex}/{hit.strikeIndex}");
                    var shape = round.Scope(clip).shape;
                    Require(shape != null && (shape.shapeType == HitBoxType.Sector || shape.shapeType == HitBoxType.Box || shape.shapeType == HitBoxType.TravelPath),
                        $"当前联机发布不支持此形状 {hit.clipId}");
                    Require(shape.shapeType != HitBoxType.Box || hit.radius == shape.radius, "盒体使用尺寸而非半径，请在 ATEditor 调整尺寸");
                    int oldId = sequence.Resolve(hit.detectIndex, hit.strikeIndex).hitEffectId;
                    float start = hit.frame / 60f;
                    float duration = hit.durationFrames / 60f;
                    Require(start + duration <= timeline.Duration + 0.00001f, "打击片段超过动作总时长");
                    string timingError = sequence.TimingError(duration);
                    Require(timingError == null, $"{hit.clipId} {timingError}");
                    if (existing != null)
                    {
                        if (hit.create) Require(round.Filter(clip).hitLayerMask.value == hit.layerMask, "新片段与已存在片段的检测层不同");
                        if (Mathf.Abs(clip.StartTime - start) < 0.000001f && Mathf.Abs(clip.Duration - duration) < 0.000001f &&
                            shape.radius == hit.radius && oldId == hit.hitEffectId) continue;
                        Require(!hit.create, $"不能覆盖已存在的打击片段 {hit.clipId}");
                    }
                    var before = existing == null ? "新增" :
                        $"{clip.StartTime * 60:F2} 帧起 {clip.Duration * 60:F2} 帧，半径 {shape.radius}，命中 {oldId}";
                    log?.Add($"{hit.clipId} 第 {hit.detectIndex + 1} 轮第 {hit.strikeIndex + 1} 击 {before} → {hit.frame} 帧起 {hit.durationFrames} 帧，半径 {hit.radius}，命中 {hit.hitEffectId}");
                    clip.StartTime = start;
                    clip.Duration = duration;
                    if (shape.radius != hit.radius)
                    {
                        if (!round.overrideScope && sequence.rounds.Length > 1)
                        {
                            round.scope = clip.hitBoxScope.Clone();
                            round.overrideScope = true;
                        }
                        round.Scope(clip).shape.radius = hit.radius;
                    }
                    if (oldId != hit.hitEffectId)
                    {
                        var strike = round.strikes[hit.strikeIndex];
                        strike.overrides |= StrikeGroup.Effect;
                        strike.hitEffectId = hit.hitEffectId;
                    }
                    clip.sequence = sequence;
                    clip.detects = Array.Empty<DetectConfig>();
                    changed.Add((track, clip));
                }
                foreach (var pair in changed)
                    Require(pair.track.CheckOverlap(pair.clip), $"打击片段与同轨其他片段重叠 {pair.clip.clipId}");
                TimelineAuthoring.Validate(timeline);
                return changed.Count != 0;
            }

            [Serializable] private sealed class EffectPatch
            {
                public int _id;
                public string _displayName, _workspaceId;
                public List<HitEffectEntry> _effects;
            }

            private void WriteEffects()
            {
                foreach (var effect in _changed)
                {
                    bool create = !_index.TryGetValue(effect.id, out var asset);
                    if (create) asset = ScriptableObject.CreateInstance<HitEffectAsset>();
                    var patch = new EffectPatch
                    {
                        _id = effect.id, _displayName = effect.name, _workspaceId = _plan.workspace, _effects = effect.effects
                    };
                    JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(patch), asset);
                    Require(Same(asset, effect) && asset.Id == effect.id, $"命中效果写入失败 {effect.id}");
                    if (create)
                    {
                        AssetDatabase.CreateAsset(asset, HitEffectEditorSource.AssetPath(effect.id));
                        Require(AssetDatabase.Contains(asset), $"创建失败 {effect.id}");
                        HitEffectEditorSource.Register(_catalog, asset);
                    }
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                    Clean(asset);
                }
                if (_files.Contains(HitEffectCatalog.AssetPath)) AssetDatabase.SaveAssetIfDirty(_catalog);
                Clean(_catalog);
                var index = _catalog.BuildIndex();
                foreach (var item in _changed)
                    Require(index.ContainsKey(item.id), $"命中效果未注册 {item.id}");
            }

            private static void ReplaceFile(string staged, string dest)
            {
                // 暂存目录在本工程 Temp 下，与正式表同卷。替换失败时原文件仍在。
                File.Replace(staged, dest, null);
            }

            public void Commit()
            {
                // 不全局 SaveAssets，不写用户已打开且未保存的资产。失败仅恢复本指令触及的文件。
                foreach (var pair in _backups)
                {
                    bool unchanged = pair.Value == null
                        ? !File.Exists(pair.Key) && !File.Exists(pair.Key + ".meta")
                        : File.Exists(pair.Key) && File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value);
                    Require(unchanged, $"预览后文件已变化，请重新导入 {pair.Key}");
                }
                try
                {
                    if (_files.Contains(Sheet)) ReplaceFile(_temp + "/Datas/#ZZZ.Skill.xlsx", Sheet);
                    if (_plan.dataChanged)
                    {
                        ReplaceFile(_temp + "/data/zzz_tbskill.json", Data);
                        AssetDatabase.ImportAsset(Data, ImportAssetOptions.ForceSynchronousImport);
                    }
                    if (_changed.Count > 0) WriteEffects();
                    if (_editTimeline)
                    {
                        PatchTimeline(_timeline, null);
                        _timeline.RecalculateDuration();
                        EditorUtility.SetDirty(_timeline);
                        AssetDatabase.SaveAssetIfDirty(_timeline);
                        Clean(_timeline);
                    }
                    foreach (string file in _files)
                        Require(File.Exists(file) && new FileInfo(file).Length > 0, $"文件未保存 {file}");
                }
                catch
                {
                    foreach (var file in _backups)
                    {
                        if (file.Value == null) AssetDatabase.DeleteAsset(file.Key);
                        else if (!File.Exists(file.Key) || !File.ReadAllBytes(file.Key).SequenceEqual(file.Value))
                            File.WriteAllBytes(file.Key, file.Value);
                    }
                    foreach (var file in _backups.Where(p => p.Value != null && p.Key.StartsWith("Assets/", StringComparison.Ordinal)))
                        AssetDatabase.ImportAsset(file.Key, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    throw;
                }
                finally { HitEffectEditorSource.Invalidate(); }
            }
        }
    }
}
