# 配置与资产工作台

开发交付，尚未编译、测试或操作 Unity 界面。

新旧工作台分别保留入口与窗口，原业务入口未被替换。新窗口标题为 ActionSystem 工作台，选择记录使用独立 EditorPrefs 键；当前新工作台读取 ActionSystem/Sample 下的隔离公共配置，旧工作台继续使用原数据。

工作台属于 ActionSystem 的 Editor 工具。Core 不引用动作资产、ATEditor 或 ZZZ；动作页面依赖 ActionSystem，时间轴/预览扩展依赖 ATEditor，ZZZ 业务实现放在 Assets/Editor/Workbench。运行时不依赖本目录。

## 入口与使用

1. 打开 Tools → ActionSystem → 配置与资产工作台。
2. 工作区配置页面管理公共身份、分类、目录分组、排序和说明；原 SharedWorkspaces.json 的条目/字段保持兼容。删除工作区不删除资产或扩展配置，目录分组修改不移动文件。
3. 选中工作区，在 ActionSystem 制作配置中填写动作目录和文件名模板，按需添加内容数据源，点击保存。配置存入 ProjectSettings/ActionSystemWorkbench.asset，基础工作区 JSON 不包含这些字段。
4. 动作资产页面列出目录内的通用动作，可直接打开 Inspector。动作映射页面选择来源后查看源 ID、名称、预期文件名和实际候选。没有来源时可以直接制作动作。
5. ATEditor 扩展区块编辑原有预览模型、站位、朝向，或打开原时间轴工具；公共工作区不持有预览字段。

当前测试通过 Sample/Editor/WorkbenchSampleSetup 指定 Sample/Workbench/Workspaces.json，配置与动作目录见 Sample/README.md。ZZZWorkbenchModule 与 ZZZActionContentSource 不再自动注册；需要接入业务时显式调用其 RegisterExtension，不会自行修改工作区数据路径。没有项目/测试初始化时，壳默认读取 ProjectSettings/Workbench/Workspaces.json。仅查看不自动创建基础配置。ZZZ 原页面、生成、同步和修复保留为可选扩展，当前隔离测试不加载这些页面和来源。

## 模块与配置区块

继承 WorkbenchModule，在 Editor 初始化时注册工厂；每个窗口各建模块实例。Register 接收 WorkbenchRegistration，可 AddPage 和 AddSettingsSection；公共上下文仅包含 Workspace、Refresh 和 Repaint。

```csharp
[InitializeOnLoad]
public sealed class ExampleModule : WorkbenchModule
{
    static ExampleModule() => WorkbenchModules.Register("example", () => new ExampleModule());

    public override void Register(WorkbenchRegistration registration)
    {
        registration.AddPage(new WorkbenchPage("example.content", "项目内容", 300, Draw));
    }

    private void Draw(WorkbenchContext context) { /* 绘制本模块内容 */ }
}
```

模块自行持有强类型业务上下文、缓存和扩展配置；Refresh 重建自身数据，Dispose 释放自身资源。页面可提供 Opened/Closed 回调。配置区块可声明不要求选定工作区，用于模块全局配置。模块数据按稳定 WorkspaceId 关联，切勿把业务字段加回公共上下文或基础 JSON。未加载的扩展不会因为保存基础工作区而丢失自身配置。

## 内容来源与映射

IActionContentSource 提供来源 Id/DisplayName，以及当前工作区的 ActionSourceItem 列表。每项包含 int Id 和非空 Name；Name 是参与命名的原名。来源自己的标识用于选择来源，与条目的动作 ID 分开。

- SO 数据可继承 ActionContentSourceAsset，实现 ReadAllItems 返回完整条目，基类负责角色索引；自带 ActionContentCatalog 可直接使用 Inspector/Odin 编辑。创建入口：Create → Action System → Editor → Content Catalog，然后添加到工作区来源列表。
- 代码数据可直接实现接口，通过 ActionContentSources.Register/Unregister 注册；可以与多个 SO 来源共存。
- ZZZActionContentSource 接入现有 Luban/JSON 读取和角色过滤。壳和通用映射不引用 cfg 或 Luban。
- 已由 Odin 编辑最终 ActionConfigAsset 时，直接使用动作资产页面，不必再配置一份来源或生成第二份资产。

默认模板 `{WorkspaceName}_Action_{FilterName}`。WorkspaceName 取工作区 FolderName 末段，未配置则取工作区 ID；`{Name}` 保留完整源名称，`{FilterName}` 仅去掉与当前工作区一致的 `WorkspaceName_` 前缀，保留剩余名称大小写；`{ActionName}` 作为其兼容别名。例如 Ellen_Attack 在 Ellen 工作区生成 Ellen_Action_Attack。另支持 `{Id}`、`{WorkspaceId}`、`{Category}` 和旧 `{RoleName}`。当前项目已保存的全局旧默认模板已修正为新默认值；自定义模板不自动迁移。包含工作区前缀的自定义模板可将 `{Name}` 改为 `{FilterName}`，直接使用源全名时则使用 `{Name}`。模板填写不带 `.asset` 的文件名。比较的是实际文件名，不用动作 Name 字段代替。

资产扫描与反查工作区均使用 ResolveEffective 的生效目录（角色覆盖优先，否则继承全局根目录 + 工作区 FolderName），覆盖目录留空不表示没有资产。

匹配分别查找 ID 与文件名：两者同指一项为正常；只匹配一侧显示具体差异；分别指向不同项为冲突；重复源 ID、源模板重名或多资产候选为重复。页面保留所有候选用于定位，不模糊评分后自动覆盖。

来源读取不要求支持写回。业务生成、同步与迁移由具体扩展执行；通用映射当前仅提供检查与定位。T13 过渡工作台已开发交付，动作行新增“过渡”入口，仍未编译/运行验证；运行时迁移属于后续任务。

## 本次提炼边界

布局、基础管理表单和样式来自现有工作台；ZZZ 页面直接调用旧实现。新动作页面替换了旧业务资产、双轨时间轴与批量写表的耦合入口；旧对应功能保留于项目模块。刷新在打开、工作区切换、项目变更或手动请求时执行，数据源读取/映射不放进每次 GUI 绘制。

## JSON 数据源 SO

Create → ActionSystem → JSON 动作数据源 (SO)，将项目内 JSON 拖到 Json File，再把该 SO 放入工作区内容来源列表；原列表/界面不变。SO 保存引用和可选显示名称，不保存转换后的条目。重新导出 JSON 后刷新工作台即可；文件变化时重新解析，设置面板查询数量不会重复解析未变化文件。SO 右键菜单也可“刷新 JSON 数据”，同时重建角色索引。

使用现有 GenericJsonContentSource 读取器：顶层数组或 `{"items":[...]}`，ID 为 id/Id/ID，名称为 name/Name；Category/Description 为可选常见别名。其他结构或特殊业务过滤仍由专用来源适配，不增加 Luban 依赖。

独立例子位于 Sample/Workbench/Sources/DemoActions.json 和 DemoJsonContent.asset；已存在的工作区设置不会被示例初始化覆盖，请手动添加 DemoJsonContent。未运行验证。

## 角色分组索引

通用 SO 来源（ActionContentCatalog、ActionContentTableSO、JSON 来源 SO）以及 GenericJsonContentSource 统一以 Name 第一个下划线前的内容作为角色键，例如 Ellen_Attack_xxx → Ellen。工作区使用 FolderName 末段匹配（如 Role/Ellen → Ellen），比较不区分大小写；与中文显示名无关。角色键本身不包含下划线。

每个来源首次读取时构建一次“角色名 → 条目列表”的内存索引，之后查询直接取对应列表，不按工作区反复扫描全表，也不把 JSON 条目复制到 SO。重载脚本后首次查询重新建立；这不是新增序列化数据格式。没有匹配角色时返回空列表，不回退全表；无有效前缀的条目不进入任何角色组。GetItems(null) 保留取得全部源条目的能力。重复 ID/名称原样保留，供映射页报告问题。

Inspector 修改 SO 后索引失效，下次查询重建；代码修改 Items 后应调用 InvalidateIndex，也可在 SO 右键选择“重建角色动作索引”。JSON 路径、文件存在性、修改时间或长度变化时失效；需要强制重新读取时使用“刷新 JSON 数据”（代码来源调用 InvalidateIndex）。这里只缓存数据源分组，工作台刷新后才重新生成页面映射。自定义代码来源直接实现 IActionContentSource 时仍自行负责筛选，不改变项目专用适配器。
