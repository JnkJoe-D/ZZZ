using System;
using System.Collections.Generic;
using System.Reflection;

namespace ActionSystem
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class InputAccessSourceAttribute : Attribute
    {
        public string AssetGuid { get; }
        public InputAccessSourceAttribute(string assetGuid) => AssetGuid = assetGuid;
    }

    [AttributeUsage(AttributeTargets.Property)]
    public sealed class InputAccessMemberAttribute : Attribute
    {
        public string EntryId { get; }
        public bool IsEvent { get; }
        public InputAccessMemberAttribute(string entryId, bool isEvent)
        { EntryId = entryId; IsEvent = isEvent; }
    }

    /// <summary>扩展声明自己需要的生成成员；编辑器诊断，运行时在扩展连接时检查。</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
    public sealed class InputAccessDependencyAttribute : Attribute
    {
        public Type AccessType { get; }
        public string[] Members { get; }
        public InputAccessDependencyAttribute(Type accessType, params string[] members)
        { AccessType = accessType; Members = members; }
    }

    public static class InputAccessDependencies
    {
        // 类型元数据仅解析一次；不在输入采样／路由 Tick 中反射。
        private static readonly Dictionary<Type, List<(string Name, InputAccessMemberAttribute Member)>> Cache = new();

        public static bool TryValidate(Type extensionType, ActionInputRuntime runtime, out string reason)
        {
            if (!Cache.TryGetValue(extensionType, out var dependencies))
            {
                dependencies = new();
                foreach (InputAccessDependencyAttribute dependency in
                    extensionType.GetCustomAttributes(typeof(InputAccessDependencyAttribute), true))
                    foreach (string name in dependency.Members)
                        dependencies.Add((name, dependency.AccessType.GetProperty(name)?.GetCustomAttribute<InputAccessMemberAttribute>()));
                Cache.Add(extensionType, dependencies);
            }
            foreach (var dependency in dependencies)
            {
                var member = dependency.Member;
                bool available = runtime != null && member != null && (member.IsEvent
                    ? runtime.TryGetEvent(member.EntryId, out _)
                    : runtime.TryGetDefinition(member.EntryId, out _));
                if (available) continue;
                reason = extensionType.Name + " 不可用：当前配置缺少 " + dependency.Name + "。";
                return false;
            }
            reason = null;
            return true;
        }
    }
}
