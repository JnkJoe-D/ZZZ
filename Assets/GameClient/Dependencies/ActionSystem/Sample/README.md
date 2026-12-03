# 新工作台隔离测试数据

打开 Tools → ActionSystem → 配置与资产工作台，选择“动作系统测试 Demo”。

- Workbench/Workspaces.json：本次独立公共工作区，新工作台默认读取此文件。
- Workbench/ActionProfiles.json：首次加载的动作目录、命名模板和 SO 数据源配置。
- Workbench/Actions/Demo：Idle（1001）、Attack（1002）、Missing（1003）及过渡示例动作。
- Workbench/Timelines/Demo：两份独立空时间轴，不修改 ATEditor 工作区。
- Workbench/Sources/DemoContent.asset：Demo_Idle、Demo_Attack、Demo_Missing，以及用于角色隔离检查的 Other_Attack。

“动作映射”选择 DemoContent 后只应显示 Demo 的三条源数据，不包含 Other_Attack；已有 Idle/Attack/Missing 资产。源条目保留完整 Name，命名模板使用 `{WorkspaceName}_Action_{FilterName}`，预期文件名保持 Demo_Action_Idle 等。此为预期，未运行验证。

Sample/Editor/WorkbenchSampleSetup.cs 在 Editor 初始化时指定独立公共配置，导入完成后只补缺失的测试制作配置到内存，不自动覆盖已有配置或保存。手动点击“保存动作制作配置”仍由现有扩展保存到 ProjectSettings/ActionSystemWorkbench.asset，以独立测试 WorkspaceId 隔离；公共身份保存只写本目录 Workspaces.json。

旧 ZZZ 页面和 Luban 来源不再自动注册，也不再把新工作台保存通知给旧工作区。ATEditor 的代码、工作区、预览配置均未更改或同步，本测试不使用其预览管理入口。

本目录 Sample 与已有运行示例 Samples 分开，按本次请求命名；新工作台测试结束后可移除本目录及 meta，并通过其他项目初始化代码指定 WorkspaceStore.FilePath。不要自动删除或迁移已有运行示例。

## T13 过渡配置例

同一 Demo 动作目录另有 TransitionSource（2001）和 TransitionTarget（2002），分别引用新建空时间轴。源动作包含到原 Attack 的分支与指定后续目标；可在新工作台动作行点击“过渡”，或通过动作 Inspector 打开。表预填混合/切入/退出参数，仅供配置、Undo、保存重开检查；实际动画混合需补动画并手选模型。本轮未执行这些验证。详见 Editor/ActionTransitionWorkbench/README.md。

## JSON 数据源 SO 示例

Sources/DemoJsonContent.asset 引用同目录 DemoActions.json，提供 1001/Demo_Idle、1002/Demo_Attack、1003/Demo_Missing，以及 3001/Other_Attack。把 DemoJsonContent 拖入工作区来源列表即可与原 SO 数据源分别选择；不自动覆盖已保存的用户配置。新建配置的 ActionProfiles.json 已包含该来源。

创建自己的 JSON 来源：Create → ActionSystem → JSON 动作数据源 (SO)，指定 JSON 文件，再加入原来源列表；不必将 JSON 条目复制到 SO。本轮仅静态检查，未编译或运行验证。

## 角色索引与命名

SO 与 JSON 示例共用同一角色分组规则；工作区 FolderName 为 Demo，因此只查询 Demo 组。已有保存的工作区制作配置不会被初始化覆盖；如原模板为 `{WorkspaceName}_Action_{Name}`，当前项目全局配置已修正；其他自定义模板请将其改为 `{WorkspaceName}_Action_{FilterName}`，以免重复加 Demo 前缀。`{Name}` 始终表示源条目的完整名称。

索引是每个来源首次读取时建立的内存缓存，不逐次遍历全表。SO Inspector 修改后自动失效，JSON 变更后重新读取；SO 右键可重建角色索引，JSON SO 另有“刷新 JSON 数据”。本次未编译、未运行测试或操作工作台验证。
