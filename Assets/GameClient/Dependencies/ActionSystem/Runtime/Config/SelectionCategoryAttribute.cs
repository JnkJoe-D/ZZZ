using System;

namespace ActionSystem
{
    /// <summary>选择面板的分类元数据；分类名由实现提供，不参与运行时判定。</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class SelectionCategoryAttribute : Attribute
    {
        public string Name { get; }
        public SelectionCategoryAttribute(string name) { Name = name; }
    }
}
