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
                case DetectConfig hit:
                    // 美术引用、编辑器预览偏移均只供本机表现。
                    return new JSONObject
                    {
                        ["type"] = nameof(DetectConfig), ["hitMode"] = (int)hit.hitMode,
                        ["multiHitCount"] = hit.multiHitCount, ["multiHitDuration"] = hit.multiHitDuration,
                        ["enableHitStop"] = hit.enableHitStop, ["hitStopDuration"] = hit.hitStopDuration,
                        ["hitStopScale"] = hit.hitStopScale, ["hitStunDuration"] = hit.hitStunDuration,
                        ["hitEffectId"] = hit.hitEffectId
                    };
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
