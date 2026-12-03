# ActionSystem 动作过渡工作台

T13 开发交付，未编译、运行或操作 Unity 界面验证。

本目录从 Assets/Editor/ActionTransitionWorkbench 复制后局部解耦；旧工作台、旧拓扑和 ATEditor 源文件保持不变。窗口、视口、播放器、双轨时间轴、微型滑块与 UXML/USS 保留旧实现和布局，新旧命名空间及资源各自独立。

## 入口与配置

- Tools → ActionSystem → 动作过渡工作台。
- 通用动作 Inspector 的“打开过渡工作台”。
- 新配置与资产工作台“动作资产”行的“过渡”按钮。

工作区与动作目录来自 ActionEditorSources.WorkspaceSource，当前为独立 Sample 数据；管理按钮打开新工作台。预览模型可在窗口内手选，或由 ActionTransitionWorkspaceService.PreviewPrefabProvider 提供。没有默认业务角色，不读取或同步 ATEditor 角色/预览数据库。

左侧目标按旧拓扑规则发现：本地路由、共享路由集、真实时间轴循环/显式自身路由、指定后续动作；保留来源和优先级信息。新多目标路由只取其唯一动作槽，纯事件不产生动作目标。运行时前置动作继承依赖实例上下文，静态拓扑不穷举所有继承目标。Stay 在新系统不意味着循环，不据此自动生成自身目标。

## 操作与保存

沿用源/目标动画通道、常规/模拟输入预览、双轨游标、混合手柄、秒/帧/归一化、局部循环、切入/退出微调、N 侧栏、相机操作与复位。参数编辑写入源动作的同一份 TransitionTable，并记录 Undo；恢复默认混合使用 -1 哨兵，保存不把默认值变成固定覆盖。

EndTime 只驱动指定后续动作的提前切换。普通路由仍由实际触发器/窗口决定时机；时间轴的退出游标用于预览，需修改自动路由触发点时使用窗口同步。

“保存”写当前源动作；勾选 AutoRouteWindow 同步时复用 ATEditor 已有窗口调整算法，保存实际引用的时间轴 SO。新动作没有旧业务 TimelineAsset 文本字段，不从旧角色目录推导 JSON/SO 双轨路径。项目需要额外 JSON 等导出时，设置 ActionTransitionWorkspaceService.AdditionalTimelineSave；这不会修改 ATEditor。

编辑窗口关闭时取消更新/Undo 订阅并释放视口与 PlayableGraph。预览沿用旧动画提取与混合播放器，只采样主动画轨道，不运行 ActionController、业务命中、音效或 VFX，不代表整套玩法运行验证。

## 隔离配置例

Sample/Workbench/Actions/Demo 新增：

- Demo_Action_TransitionSource（2001）：普通分支指向现有 Demo_Action_Attack；指定后续指向 Demo_Action_TransitionTarget。
- Demo_Action_TransitionTarget（2002）：独立目标动作。

两者引用 Sample 下新建的空时间轴，分别为 2 秒和 1 秒。源表预填两份过渡：分支混合 0.08、切入 0.1；后续混合 0.15、退出 1.2、切入 0.2。

打开源动作，可查看两个拓扑目标、调整参数并检查 Undo、保存/重开。空时间轴只用于参数与数据链检查；观察动画混合时需要给隔离时间轴配置动画并手选匹配的预览模型。本轮没有执行这些操作，不把上述预期写成通过。
