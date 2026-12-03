using System;
using System.Collections.Generic;

namespace ActionSystem.Editor.Workbench
{
    /// <summary>公共上下文只包含工作区与窗口操作，扩展自己持有业务索引和缓存。</summary>
    public sealed class WorkbenchContext
    {
        public WorkspaceDefinition Workspace { get; }
        public Action Refresh { get; }
        public Action Repaint { get; }
        public WorkbenchContext(WorkspaceDefinition workspace, Action refresh, Action repaint)
        {
            Workspace = workspace;
            Refresh = refresh;
            Repaint = repaint;
        }
    }

    public sealed class WorkbenchPage
    {
        public string Id { get; }
        public string Title { get; }
        public int Order { get; }
        public bool RequiresWorkspace { get; }
        public Action<WorkbenchContext> Draw { get; }
        public Action<WorkbenchContext> Opened { get; }
        public Action Closed { get; }
        public WorkbenchPage(string id, string title, int order, Action<WorkbenchContext> draw,
            bool requiresWorkspace = true, Action<WorkbenchContext> opened = null, Action closed = null)
        {
            Id = id;
            Title = title;
            Order = order;
            Draw = draw;
            RequiresWorkspace = requiresWorkspace;
            Opened = opened;
            Closed = closed;
        }
    }

    public sealed class WorkbenchSettingsSection
    {
        public string Title { get; }
        public bool RequiresWorkspace { get; }
        public Action<WorkbenchContext> Draw { get; }
        public WorkbenchSettingsSection(string title, Action<WorkbenchContext> draw, bool requiresWorkspace = true)
        {
            Title = title;
            Draw = draw;
            RequiresWorkspace = requiresWorkspace;
        }
    }

    public sealed class WorkbenchRegistration
    {
        internal readonly List<WorkbenchPage> Pages = new();
        internal readonly List<WorkbenchSettingsSection> Settings = new();
        public void AddPage(WorkbenchPage page)
        {
            if (Pages.Exists(p => p.Id == page.Id)) throw new ArgumentException($"重复的工作台页面 ID：{page.Id}");
            Pages.Add(page);
        }
        public void AddSettingsSection(WorkbenchSettingsSection section) => Settings.Add(section);
    }

    /// <summary>每个窗口创建独立模块实例；刷新、工具栏、释放均由模块负责自身内容。</summary>
    public abstract class WorkbenchModule : IDisposable
    {
        public abstract void Register(WorkbenchRegistration registration);
        public virtual void Refresh(WorkbenchContext context) { }
        public virtual void DrawToolbar(WorkbenchContext context) { }
        public virtual void DrawStatus(WorkbenchContext context) { }
        public virtual void Dispose() { }
    }

    public static class WorkbenchModules
    {
        private static readonly SortedDictionary<string, Func<WorkbenchModule>> Factories = new(StringComparer.Ordinal);
        public static void Register(string id, Func<WorkbenchModule> factory) => Factories[id] = factory;
        internal static IEnumerable<WorkbenchModule> CreateModules()
        {
            foreach (var factory in Factories.Values) yield return factory();
        }
    }
}
