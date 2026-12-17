using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ATEditor;
using SimpleJSON;
using UnityEditor;
using UnityEngine;
using AS = global::ActionSystem;
using Object = UnityEngine.Object;

namespace Game.Editor.Online
{
    // 只对调用方选择的权威数据结构投影。多态节点保留实际类型，SO 引用使用 GUID。
    internal sealed class WorldGraphValue
    {
        internal readonly SortedDictionary<string, Object> Symbols = new(StringComparer.Ordinal);

        internal string Reference(Object value)
        {
            if (value == null) return null;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value));
            if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException($"无法发布非持久对象 {value.name}。");
            if (value is AS.InputDefinition or AS.EventDefinition or AS.ActionRouteSetAsset)
                Symbols[guid] = value;
            return guid;
        }

        internal JSONNode WriteHit(HitClip clip, HitSequence plan, string timeline)
        {
            string error = plan.TimingError(clip.Duration);
            if (error != null) throw new InvalidOperationException($"{timeline}/{clip.clipId} {error}");
            var rounds = new JSONArray();
            int durationUs = WorldActionExporter.ToMicroseconds(clip.EndTime) - WorldActionExporter.ToMicroseconds(clip.StartTime);
            for (int i = 0; i < plan.rounds.Length; i++)
            {
                var row = plan.rounds[i];
                var scope = row.Scope(clip);
                var filter = row.Filter(clip);
                var direction = row.Direction(clip);
                if ((scope.shape.shapeType != HitBoxType.Box && scope.shape.shapeType != HitBoxType.Sector && scope.shape.shapeType != HitBoxType.TravelPath) ||
                    scope.hitBoxFollowMode != HitBoxFollowMode.PositionOnly || scope.rotationOffset != Vector3.zero ||
                    filter.isSelfImpacted || filter.maxHitTargets < 0)
                    throw new InvalidOperationException($"{timeline}/{clip.clipId} 检测 {i + 1} 超出联机能力。仅支持盒体、扇形或穿越路径、位置跟随、零旋转偏移、排除自身、非负目标上限。");
                int offsetUs = WorldActionExporter.ToMicroseconds(plan.RoundTime(i, clip.Duration));
                if (scope.shape.shapeType == HitBoxType.TravelPath &&
                    (offsetUs <= 0 || scope.bindPoint != BindPoint.LogicRoot || scope.positionOffset.x != 0 ||
                     scope.positionOffset.z != 0 || !(scope.shape.radius > 0 && scope.shape.height > 0) ||
                     !(scope.shape.pathTargetRadius >= 0) || float.IsInfinity(scope.shape.pathTargetRadius)))
                    throw new InvalidOperationException($"{timeline}/{clip.clipId} 穿越路径需要延迟检测、逻辑根节点、零水平偏移、正半径及高度、有限非负补判距离。");
                if (offsetUs >= durationUs)
                    throw new InvalidOperationException($"{timeline}/{clip.clipId} 检测 {i + 1} 换算为微秒后超出片段。");
                var strikes = new JSONArray();
                for (int j = 0; j < row.strikes.Length; j++)
                {
                    var item = plan.Resolve(i, j);
                    if (item.enableHitStop && (!float.IsFinite(item.hitStopDuration) || item.hitStopDuration < 0 ||
                        item.hitStopDuration * 1e6 > int.MaxValue || !float.IsFinite(item.hitStopScale) ||
                        item.hitStopScale < 0 || item.hitStopScale > 1))
                        throw new InvalidOperationException($"{timeline}/{clip.clipId} 检测 {i + 1} 命中 {j + 1} 顿帧时间或倍率无效。");
                    strikes.Add(new JSONObject
                    {
                        ["offsetUs"] = WorldActionExporter.ToMicroseconds(row.StrikeTime(j)),
                        ["hitEffectId"] = item.hitEffectId, ["enableHitStop"] = item.enableHitStop,
                        ["hitStopDuration"] = item.hitStopDuration, ["hitStopScale"] = item.hitStopScale,
                        ["hitStunDuration"] = item.hitStunDuration
                    });
                }
                rounds.Add(new JSONObject
                {
                    ["offsetUs"] = offsetUs,
                    ["hitBoxScope"] = Write(scope), ["maxHitTargets"] = filter.maxHitTargets,
                    ["targetSortMode"] = (int)filter.targetSortMode, ["hitLayerMask"] = filter.hitLayerMask.value,
                    // 服务端没有 Unity 物理层，将项目的两类目标在导出时映射为可判定的类别。
                    ["allowEnemy"] = (filter.hitLayerMask.value & LayerMask.GetMask("CharHit", "Character")) != 0,
                    ["allowRole"] = (filter.hitLayerMask.value & LayerMask.GetMask("LocalRole")) != 0,
                    ["hitDirectionMode"] = (int)direction.hitDirectionMode,
                    ["customHitDirection"] = Write(direction.customHitDirection), ["strikes"] = strikes
                });
            }
            return new JSONObject { ["rounds"] = rounds };
        }

        internal JSONNode Write(object value)
        {
            switch (value)
            {
                case null: return JSONNull.CreateOrGet();
                case Object asset: return Reference(asset);
                case string text: return text;
                case bool boolean: return boolean;
                case Enum enumeration: return Convert.ToInt32(enumeration);
                case LayerMask mask: return mask.value;
                case Vector2 v: return new JSONObject { ["x"] = v.x, ["y"] = v.y };
                case Vector3 v: return new JSONObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
                case IEnumerable list:
                    var array = new JSONArray();
                    foreach (var item in list) array.Add(Write(item));
                    return array;
            }
            var type = value.GetType();
            if (type.IsPrimitive) return Convert.ToDouble(value);
            var result = new JSONObject { ["type"] = type.Name };
            for (var current = type; current != null && current != typeof(ClipBase); current = current.BaseType)
            {
                var fields = current.GetFields(BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                foreach (var field in fields.OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    if (field.IsNotSerialized || field.IsInitOnly) continue;
                    if (!field.IsPublic && !field.IsDefined(typeof(SerializeField)) &&
                        !field.IsDefined(typeof(SerializeReference))) continue;
                    result[field.Name] = Write(field.GetValue(value));
                }
            }
            return result;
        }

        internal static JSONArray Array<T>(IEnumerable<T> values, Func<T, JSONNode> encode)
        {
            var result = new JSONArray();
            foreach (var item in values) result.Add(encode(item));
            return result;
        }
    }
}
