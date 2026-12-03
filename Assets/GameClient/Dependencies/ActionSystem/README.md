# ActionSystem（建设中）

## 隔离样例迁接 T07（2026-10-20，开发交付）

包内 BuiltinInput 使用 BuiltinInputHost.prefab＋BuiltinInputSample.prefab，多 Player 共用一个 Host；新增 BuiltinInputSystemConfig，角色开启响应，Director 自动添加。EllenPilot.unity 已含 Host，裸角色 prefab 需配 EllenPilotHost；引用独立 EllenPilotSystemConfig。

Ellen 改为借用 Player 的 Controller／输入和 External Tick；保留业务向量、战斗、服务覆盖及默认视听链。额外受击／调试动作显式预加载，完成后开放输入。模型及动作／时间轴／过渡引用保持，不切正式角色。

Player 增加 Initialize On Start（默认 true）。Ellen 关闭自动初始化，显式传入服务和根动作，避免重新启用时与自动流程抢跑。这是本轮唯一的核心调整；其余改动在样例／试点与说明。未编译／测试；下一步 T08 定向验证，下方“样例未迁接”保留为历史。

## 编辑器共用配置 T06（2026-10-19，开发交付）

输入配置窗口 Settings 选择 ActionSystemConfig，并在同一面板编辑“系统默认输入集”；场景 Host 引用同一份配置 SO。默认输入不再单独保存在编辑器设置中。点击“创建系统配置”会在输入配置根目录生成独立资产并选用，保留已有同名文件。

旧编辑设置若有 _defaultBindings，保存设置时迁入共享配置：未选配置则创建，目标为空则填入；目标已有不同值时保留双方并提示，不覆盖。需要保留旧值时可创建新配置迁入。当前工作树没有已保存的旧输入编辑设置，本轮未实际运行迁移或创建配置资产。

Action／RouteSet 的单资产覆盖和“恢复默认”保留，来源显示共享配置路径或当前覆盖；覆盖只影响编辑选项，不改变 Host 当前输入集。修改共享配置会刷新已打开的输入选择缓存。运行时不读取 ProjectSettings，也不自动扫描或替换场景／角色配置。

本轮未编译／测试；旧业务与资产不改，样例配置留 T07。下方历史“项目默认输入编辑绑定集”的独立默认字段由本节替代。

## 预加载与准备播放 T05（2026-10-19，开发交付）

Host.InitializeAsync 现在拥有 ATEditor 准备会话；未传加载器时沿用已有注入值，否则安装默认 Resources 后端。Player.InitializeAsync 自动收集根动作的可达图并等待准备，再装配播放。提前调用 `await host.PreloadAsync(rootAction, extraAction)` 可复用准备结果；动态选出、没有静态引用的额外动作必须先预加载。

收集包括自身路由、RouteSet 和完成后续动作，按资产引用去重并处理循环；相同 ID 不代表同一资产。扩展执行目标可覆写 `CollectActionDependencies(ICollection<ActionConfigAsset> dependencies)` 添加静态动作引用。总控仅收集与编排，加载和两层缓存仍在 ATEditor。

多个相同角色的初始化共用准备／加载任务，各自拥有 Controller、Process、输入和播放进度。一个 Player 关闭只取消自己的等待；Host.Shutdown 先关闭注册 Player，再清理会话副本和缓存引用，不卸载借用资源或释放外部后端。

Player 的适配器只播放已登记动作的准备副本，保留原过渡、时间参数与元数据；不改 ActionConfigAsset 或源 SO。未准备目标会在切换和费用提交前拒绝，不在 Tick 中同步加载；ForcePlay 返回 Rejected，会话 Error 提示预加载。仅事件路由仍可执行。ActionSession.Timeline 保留配置源身份，Director 的实际时间轴为副本。

本轮未迁接包内／Ellen 样例资产，未编译／测试；下方 T03／T04 的“尚未接资源准备”描述由本节更新。下一步 T06 编辑器统一配置，样例迁接留 T07。

## ATEditor 准备服务 T04（2026-10-19，开发交付）

ATEditor 已提供 `ActionSystemContext.BeginPreparationSession(loader)` 和 `session.PrepareAsync(sourceSO)`；同一 SO 共用准备任务／运行时副本，不同 SO 的相同地址资源共用缓存加载任务。直接资源引用不重新加载；原 SO、clipId 和资源对象保留，缺失引用只填入副本。`TryGetPrepared` 可查询就绪副本而不触发加载。

会话只允许一个活动实例，加载器优先显式参数，其次已有注入值，最后默认 Resources；期间资源解析共用 Context 的缓存适配器。会话结束前先停止所有使用副本的播放；Dispose 清理副本／缓存引用并恢复原加载器，不释放外部后端或借用资源。单个等待者取消不应 Dispose 共享会话。

默认后端使用 Resources 相对无扩展名路径，也支持从 Resources 内完整资产路径转换；目录外资源需注入加载器。子资源没有异步 LoadAll，只在显式准备阶段同步读取。外部后端可实现 IAssetAddressNormalizer 统一地址别名，缓存不按显示名／动作 ID 猜测身份。

本轮尚未修改 ActionSystem 的 Host／Player／播放桥；T05 才由总控持有该会话，自动收集可达动作并等待准备。本轮未编译／测试，不能将服务源码交付当作样例闭环通过。

## 异步装配 T03（2026-10-19，开发交付）

运行入口示例（资源准备尚待 T04／T05 接入）：

```csharp
await host.InitializeAsync(config);
var player = character.GetComponent<ActionSystemPlayer>();
if (player == null) player = character.AddComponent<ActionSystemPlayer>();
await player.InitializeAsync(rootAction, new ActionPlayerInitializationOptions
{
    InputEnabled = true
});
```

Player 自动获取／添加 Director，并独占其播放、启停和逻辑推进；业务无需手动创建 Controller 或通用 Handler。未传选项时采用组件初始驱动／输入开关（默认 UnityUpdate、输入关闭）。Inspector 配有默认动作时在 Start 自动初始化，等待活动 Host；未配动作则由业务显式提供。

选项 Services 供路由规则／操作查询；TimelineServiceProvider 只返回需要覆盖的时间轴服务，null 沿用既有／默认能力。内部路由窗口服务由 Controller 持有，不能被外部覆盖。外部服务仍由提供者更新和释放；不由 Player 接管所有权。

只有根动作实际成功开始后 IsInitialized 才为 true；失败通过 Task 返回并清理装配。Shutdown／禁用／销毁取消等待、结束播放并停用 Director，组件保留供重用；重新启用后可按已保存根动作和服务重新初始化。取消后的旧任务不会继续播放。相同根动作且省略选项可复用初始化任务；更换根动作或选项前先 Shutdown。旧同步 Initialize 已替换为 InitializeAsync。

本轮未编译／测试；尚未自动等待资源准备，也未迁接包内／Ellen 样例资产。下方 T01／T02 为阶段记录，初始化入口和就绪语义以本节为准。

## Player 共享输入 T02（2026-10-19，开发交付）

ActionSystemPlayer 已改为向活动 ActionSystemHost 注册并借用唯一输入源；角色不再配置输入绑定集，各自保留 Controller 和 InputState。自动启动会等待总控出现，显式 Initialize 目前要求总控／Director 已就绪；完整异步初始化与装配属于 T03。此前独立输入的历史用法以本节为准。

`player.InputEnabled` 默认 false；关闭会清除自身输入状态、历史和待执行输入请求，当前动作、系统事件及其他 Player 不受影响。恢复只同步物理基线，不补发禁用期间的 Started／Held。默认动作无论是否响应输入均正常启动。

输入集切换会释放旧连接并重建；订阅 `player.InputRuntimeChanged` 以重新绑定 StateChanged／Submitted 和可选生成访问器：参数非 null 时使用新连接，为 null 时清空访问器。订阅发生在初始化之后时先检查 `player.InputRuntime`。旧访问器访问 GetDefinition 会明确抛 ObjectDisposedException，不会返回旧配置。响应开关保留同一连接，无需重建访问器。

Player.Shutdown／禁用／销毁会注销并释放自身播放；总控 Shutdown 会关闭已注册 Player，释放共享来源。独立使用 ActionInputRuntime 的已有入口仍可用，不属于 Player 的默认链路。

包内样例和 Ellen 试点资产本轮未改：包内旧 Player 样例待 T07 添加总控／系统配置并开启输入响应后再验收，Ellen 自有宿主也留 T07 迁接。本轮未编译／测试；资源准备与预加载尚未接入。

## 总控闭环 T01（2026-10-19，开发交付）

通过 Create → Action System → System Config 创建 ActionSystemConfig，指定默认输入绑定集；场景对象挂 ActionSystemHost 并引用配置。默认在 Start 初始化，也可关闭 Initialize On Start 后调用 `await host.InitializeAsync(config, assetLoader)`。同一时刻只允许一个已初始化的活动总控。

总控持有唯一共享输入源，`SwitchInputBindings(bindings)` 先校验再切换；无效配置保留原来源，不写回配置资产。`Shutdown()` 或组件禁用／销毁释放自有来源，不释放外部加载器。提供 InputBindingsChanged 通知，关闭时参数为 null。

本轮只完成总控基础。现有 ActionSystemPlayer 和 Ellen 试点仍持有各自的输入来源，T02 才接入共享来源，T03 完善根动作装配；不要把新增总控直接叠加到旧样例当作闭环使用。加载器参数暂存，ATEditor 准备与缓存留 T04，动作收集和 PreloadAsync 留 T05。编辑器默认配置统一留 T06，下方“项目默认输入编辑绑定集”仍是当前编辑行为。

已检查本次直接差异，未编译或运行测试。完整任务与缓存契约见 docs/实施计划/ActionSystem_总控与Player闭环_2026-10-19.md。

2026-10-18：本轮改为从旧业务配置和 Editor 源码提炼，不再沿用上一轮自制的通用列表 UI。源码头部标注提炼来源；旧业务文件未改动。当前是开发交付，未编译、未测试、未实际操作 Unity Inspector。

## 项目默认输入编辑绑定集（2026-10-19，开发交付）

在输入窗口 Settings 选择一次“默认输入绑定集”并保存，所有 Action/RouteSet 的编辑选项默认继承它。特殊资产可在 Inspector 另选绑定集，来源显示为“当前资产覆盖”；清空选择或点击“恢复默认”即可重新继承。覆盖按资产 GUID 随项目设置保存，移动或改名不丢失；不修改动作/路由资产的运行时字段。修改默认值会刷新已打开的编辑器。

运行时绑定独立配置：场景/Prefab 上的 ActionSystemPlayer 或 EllenActionPilot 持有 _inputBindings 引用，再传给 ActionInputRuntime。Unity 按资产引用解析绑定集和它的原生输入源；不会扫描配置根目录、读取 Editor 的 ProjectSettings 或依赖生成访问代码。自定义加载流程应先取得绑定集，再交给运行时。编辑默认值不会替角色修改运行时绑定，使用时应保证双方引用同一套输入定义。

本轮未自动选择项目默认绑定集，也未编译/运行测试；此前目录管理中的“默认继承尚未实施”已由本节更新。

## 输入编辑器目录设置（2026-10-19，开发交付）

输入窗口顶部 Settings 子面板可设置配置根目录（默认 Assets/ActionSystemInputs）、定义子目录（默认 Definitions）和新绑定集代码输出根目录。保存到 ProjectSettings/ActionSystemInput.asset，可随项目版本化；本次没有替用户写入设置或迁移存量资产。

新建绑定集只输入名称，例如 PlayerInputs，会自动创建“配置根目录/PlayerInputs/PlayerInputs.asset”和“配置根目录/PlayerInputs/Definitions/”。编辑该绑定集时，新建定义只输入名称，例如 Move，直接保存到 Definitions/Move.asset；不再逐次选择保存位置。存量绑定集的新定义同样放在其现有目录的 Definitions 子目录，旧定义不会移动。

“纳入已有”仅检索配置根目录内的定义，按真实引用它的绑定集分类，同时提供“全部”和“未纳入绑定集”；共享定义可在多个分类中出现，已在当前集内的条目不可重复纳入。根目录之外的定义不会被列出，但既有引用继续保留；检索只发生在打开选择面板时。

代码输出根目录仅给新绑定集预填路径，不开启代码生成，也不修改已有绑定集路径。本次未编译或运行界面验收。Action/RouteSet 编辑绑定集的默认继承方案尚未实施。

## 当前输入与条件边界（2026-10-19）

- 内置部分读取绑定配置、监听原生输入、记录状态并提交路由；触发源及阶段由配置动态提供。外部运行时只消费 InputDefinition、InputPhysicalState、InputSignal 和 InputState，不读取或订阅原生 InputAction。
- 核心只提供 IInputCondition / IRouteCondition、上下文与组合执行机制，不提供具体条件实现。项目条件在 ActionSystemIntegration/Conditions；Samples 中仅保留带“示例”前缀的独立演示实现，不依赖 Gameplay。
- 扩展输入字段可标注 `[InputDefinitionReference]`，需要向量时标注 `[InputDefinitionReference(InputValueKind.Vector2)]`，复用当前绑定集的动态选择器；编辑器不识别具体条件类。
- InputActionAdapter 和原生资产 getter 已内部化。带 Editor 前缀的原生配置访问仅在 UNITY_EDITOR 下用于制作/校验，不用于业务接线。独立采集使用 `ActionInputRuntime.CreateSource(bindings)` 返回的 IActionInputSource，由创建者释放；接入动作使用 ActionInputRuntime / ActionSystemPlayer。
- Ellen 试点统一使用配置内的 Move，不再做 RawMove→Move 转发。原始/平滑/残留向量是业务派生；调试键改为面板按钮。MinimalInput / MinimalRoute 也改为读取绑定集，不再在外部代码临时创建原生输入。
- 本次为开发交付，未编译或运行测试；下方 IN-01—IN-08 等历史记录不替代本次修订验证。

## 内置输入样例（IN-07，开发交付）

先等源码编译，再执行 **Tools → ActionSystem → 示例 → 准备输入样例（含艾莲）**；只需要包内样例时执行“准备包内输入样例”。此菜单让 Unity 按稳定 Action ID 补齐两份绑定集的原生引用，不修改旧输入资产，也不覆盖已有映射。仓库中的新绑定集目前是定义/ID 已登记、原生引用待补齐的草稿；本轮没有运行此菜单。

将 Samples/BuiltinInput/BuiltinInputSample.prefab 放到独立空场景进入 Play Mode。默认 ActionSystemPlayer 负责全部输入/播放接线；HUD 只观察。空格按下从 Ready 进入 Feedback，Enter 必须达到原生 Hold 阈值才进入 Feedback，完成后回 Ready；仅 Hold 的 Enter 在达到阈值前仍可查询 IsPressed。样例不使用 ZZZ 业务、动画资源或配表。

Ellen 的新原生源/绑定集在 Assets/Test/ActionSystemEllenPilot/Input，场景与 Prefab 已改引用该集；宿主复用原 Controller，当前仅使用 Move 输入并派生平滑/停步事件，不挂第二个 Player。ActionInputRuntime.SubmissionFilter 可阻止路由提交而继续记录状态，试点用它保留死亡门控。该钩子默认不限制，也不自动撤销先前请求；动作终止与业务状态仍由宿主负责。

输入配置/代码生成均可在独立输入窗口继续编辑；生成访问类仍为可选，样例不依赖尚未生成的 C# 类型。键位/Hold 参数在各自 .inputactions 调整，重复准备不会重建输入源或覆盖编辑后的引用。

本步未编译、未准备引用、未运行或操作 Unity，输入/路由/停步/生命周期与生成代码验收留 IN-08。

## 输入访问代码生成（IN-06，开发交付）

在 Tools → ActionSystem → 输入配置的“代码访问设置”启用生成，设置类名、命名空间和 Assets 内的 `.cs` 输出路径。每项 CodeName 决定生成属性名；点击窗口顶部保存或“保存并重新生成”，也可展开预览复制查看。需要先修正名称、映射与路径诊断；无效配置可保存草稿，但不会覆盖上一份代码。

例如类名 PlayerInputs、命名空间 GeneratedInputs、代码名称 PrimaryAttack，生成类的用法为：

```csharp
var inputs = new GeneratedInputs.PlayerInputs(player.InputRuntime);
bool pressed = player.Controller.Inputs.IsPressed(inputs.PrimaryAttack);
```

生成属性内部按 EntryId 查询定义，不按列表下标或名称猜测。改 PrimaryAttack 为 LightAttack 后，生成属性同步改名，业务调用自行更新；路由和输入定义引用不用改。排序、设备键位、Hold 时长和显示名不改变输出；内容相同不会写入或重新导入脚本。生成类只借用已有运行时，不创建第二套输入实例。

输出以绑定集 GUID 标记归属，不覆盖手写文件或另一绑定集输出；各绑定集需使用不同输出路径和完整类名。改路径时根据隐藏的生成产物 GUID 移动原文件及 `.meta`，避免遗留同名类；目标已存在则报错。关闭生成保留已有代码；确实不用时自行移除文件及相关调用。正常生成先写 Temp 再替换，保留既有文件的 UTF-8 BOM/换行。

本步仅开发交付；未在 Unity 实际生成/编译，改名、排序、路径移动与保存重载仍待 IN-08 验证。

## 自动输入接入（IN-05，开发交付）

新角色：

1. 给角色挂 ActionSystemPlayer，指定 Director、默认 ActionConfigAsset、输入绑定集和驱动方式。Director 保持启用，关闭其独立的 Play On Enable，不要与其他 Controller/播放宿主共用它。
2. 路由使用输入编辑器登记的 InputDefinition 与受支持阶段。角色首次 Start、重新启用后的首个 Update 会自动装配 Controller/输入连接并启动默认动作；不用手写输入订阅或业务按键 switch。
3. 默认 UnityUpdate 使用 Time.deltaTime 推进 Controller，并同步 Time.timeScale 给表现。External 模式由宿主调用 player.Tick(logicDeltaTime, presentationTimeScale)，不额外乘倍率；UnityUpdate 模式禁止再调用该外部 Tick。Controller 及其薄适配器独占 Director 的逻辑推进。
4. 动画/VFX/音频沿用 Director 默认服务。项目服务可在初始化前按现有 Director.ServiceProvider 注入；路由服务可通过显式 player.Initialize(services) 传入。输入接线不代办移动、战斗或相机。

已有 Controller 的角色只添加连接，不再挂第二个 Player：

```csharp
// Controller 仍由原宿主创建、Tick 和 Dispose；此连接自动完成状态更新和路由输入提交。
_input = new ActionInputRuntime(_controller, _bindings);
var state = _input.Inputs; // 与 _controller.Inputs 为同一对象

// 暂停接收输入：清除此集状态/点击历史，撤销本连接尚未执行的输入请求。
_input.SetEnabled(false);
_input.SetEnabled(true); // 同步现有按键基线，不重放 Started/Held，不制造新点击。

// 宿主退出时先释放连接，再按自身所有权处理 Controller。
_input.Dispose();
```

StateChanged 在物理状态写入后通知，Submitted 提供实际提交及接收结果；动作最终执行仍看 Controller.RequestExecuted。GetDefinition(entryId) 以持久 ID 查定义，供后续生成访问类使用。创建连接时缓存映射/能力，运行中更改绑定集需重新创建；同一 Controller 的每个 InputDefinition 只由一个来源维护，避免多个来源相互覆盖。

关闭输入连接保留当前播放、系统事件和直接动作请求；已进入执行的请求不回滚。ActionSystemPlayer 则拥有 Controller，关闭组件时先释放输入、再结束自己的播放。外部来源可用 new ActionInputRuntime(controller, bindings, source, ownsSource: false) 接入；借用来源只退订，不擅自启停或销毁，调用方负责启用它。

本步未编译、未运行或操作 Unity；自动装配、输入时序和生命周期仍待验收。代码生成留 IN-06；Ellen 输入磁盘资产迁移及样例接入留 IN-07。

## 原生输入与物理状态（IN-04，开发交付）

InputActionAdapter 实现 IActionInputSource，StateChanged 提供 InputPhysicalState，Signal 提供真实交互。普通 Action、仅 Hold 或两者都可配置；Held 仅来自原生 HoldInteraction.performed。Canceled 不等同于松手，InputSignal 不再替调用者清零。

来源克隆一份原资产，按 Action ID 查找映射；继承设备限制/绑定筛选/绑定覆盖，只启停和销毁自己的副本。副本内的无交互 Value Action 复用绑定、复合绑定与 Processor 采样物理状态，不为 Held 计时。普通绑定优先作为物理来源，没有普通绑定才使用 Hold 绑定。

使用者把 StateChanged 接到唯一的 InputState.Record，Signal 交给 Controller.SubmitInput（独立使用时交给同一 InputState.Record）；订阅后调用 SynchronizeState 建立基线。TryGet 查询物理快照，TryGetSignal 查询最近实际交互；点击只计物理按下边沿，基线不计点击。输入源不再提供第二份 State。禁用发布物理释放基线，不伪造路由 Canceled。

MinimalInput、MinimalRoute 与 Ellen 隔离试点已调整必要接线。IN-05 才提供默认运行组件和自动转发；本步未编译或运行验证，实际原生回调与生命周期仍待验收。

## 路由输入与阶段联动（IN-03，开发交付）

ActionConfigAsset 和 ActionRouteSetAsset 的 Inspector 现有“输入绑定集”选择，用于本资产的编辑筛选；选择按编辑器会话记忆，不修改动作资产或游戏运行时绑定。选择后，输入字段支持在当前集合内搜索/分类，阶段菜单仅列该映射支持的阶段；未选择上下文会提示，已有配置不丢失。

输入未登记、映射不可用、定义重复或阶段失效时保留原值并提示；改变输入不会自动改阶段。按住状态与向量条件也可使用相同输入来源，向量条件仅选择 Vector2。输入窗口修改/保存、Undo、项目资产变更和手动刷新都会使共享能力缓存失效，不在重绘时扫描项目。

本轮未改运行时或旧资产，未编译/运行或实际操作 Inspector。原生采集整改、自动运行接线与代码生成仍为后续任务。

## 独立输入配置编辑器（IN-02，开发交付）

入口 **Tools → ActionSystem → 输入配置**，选中 InputBindingAsset 后也可从 Inspector 打开。先创建/打开绑定集并选择已有 `.inputactions`，左侧新建或纳入 InputDefinition，右侧编辑显示名、值类型、代码名以及普通/Hold Action。Action 选择支持搜索和 Map 页签；仅引用源文件内的实际持久子资产，不自动创建长按输入。

可查看阶段能力、错误/提示，排序与移除绑定；移除不删除定义资产。修改支持 Undo/Redo；撤销新增登记会保留新创建文件。保存只处理当前绑定集与本窗口编辑过的定义，允许未配齐的草稿。代码生成设置目前只保存参数，生成器、路由下拉联动和完整运行接线仍待后续任务。

本轮未编译、未运行测试或实际操作界面；显示、Undo、重载等尚未验收。

## 内置输入配置基座（IN-01，开发交付）

输入接入源码与原 meta 已从 Extensions/InputSystem 移入 Runtime/Input/InputSystem，命名空间保持 ActionSystem.InputSystem。InputBindingAsset 现在记录唯一 SourceAsset、绑定条目的 EntryId/CodeName，以及可选代码生成设置；既有 InputDefinition 与普通/Hold Action 引用字段不变。

InputBindingCapabilities.Analyze(bindingAsset, binding) 返回当前映射的阶段能力和错误/警告。普通输入提供三阶段，有实际 Hold Interaction 的长按映射提供 Held；考虑绑定及 Action 上的交互，不按名称后缀判断，不启用 Action 或计时。未声明控制布局时不猜设备值类型，完整运行检查留在接入阶段。

本步只交付配置基座；独立编辑器、路由下拉联动、代码生成和自动运行接线尚未实施。现有采集器内容未改，特别是仅 Held 的运行支持仍待 IN-04；未编译、未运行测试。

## 本轮保留的旧结构和交互

- ActionRoute：Targets → Priority/ArbitrationTiming → TriggerStrategy → ExtraConditionCombine/ExtraConditions，恢复旧字段组织。
- 路由折叠摘要、动作/事件目标卡片、上移/下移、锁定的可空动作槽、事件执行次数、批量展开/折叠、资产看板与健康检查，来自旧 Drawer/Inspector。
- 触发策略完整迁入 IntentCommandTrigger、DirectAssetTrigger、SystemEventTrigger、AutoTransitionTrigger、ConditionOnlyTrigger。各自保留窗口类型筛选、输入修饰条件、AND/OR 及进入/活跃/退出检查时机。
- SubclassSelector、ComboWindowTag 和 ShowIf 的交互直接提炼旧实现；剔除角色/怪物类型过滤和业务配置单例。示例 SampleTraceTarget 已移除，不再出现在类型菜单。
- 默认执行目标只有动作与事件两类。底部添加入口保留事件操作，并发现外部 Serializable 目标实现；项目扩展沿用同一卡片显示，不把演示类型当成正式能力。

## 业务依赖的替换

| 旧依赖 | 通用替代 |
| --- | --- |
| CharacterEntity / RoleEntity | RouteEvaluationContext 与注入的 System.IServiceProvider |
| HardwareInputType / CommandPhase | InputDefinition 资产 / InputPhase |
| 业务事件枚举 | EventDefinition 资产 |
| 业务事件中心 | IActionEventReceiver，由项目接收者对接 |
| 配表费用与有副作用的条件 | IRouteCommitOperation 的只读 CanCommit / 胜出后 Commit；ZZZ 适配留给项目层 |
| 角色/怪物条件范围与清理 | 留在项目层，不进入通用 Editor |
| ActionTagConfig、角色目录查找 | ActionEditorSources.WindowOptionsProvider；默认从当前时间轴或引用该路由集的动作收集 |

InputDefinition 是语义身份，名字只用于显示，ValueKind 指定值类型。实际键位仍在 InputActionAsset 中配置，通过 InputBindingAsset 的语义资产→InputActionReference 映射接入；InputActionAdapter 复制值快照，不保存 CallbackContext。

普通 Action 维护即时物理 IsPressed 及 Started/Performed/Canceled；InputActionBinding 可选的 HoldAction 绑定独立、配置了 Hold Interaction 的 Action。达到其阈值时发送一次 Held，不再由宿主每帧 SampleHeld。时长使用 InputAction 的 Hold 配置，未指定时沿用项目 defaultHoldTime；未绑定 HoldAction 则不产生 Held 阶段。Hold Action 的开始/取消不重复发送普通阶段，Held 路由在裁决时仍重查当前物理按住状态。

## 运行入口

```csharp
var controller = new ActionSystem.ActionController(
    new ActionSystem.ATEditorPlaybackAdapter(director), routeServices);

// 转发各阶段，才能维护按住/松开状态，不能只转发 Started。
input.Signal += signal => controller.SubmitInput(signal);
controller.RequestExecuted += result => Debug.Log(result.Status);

controller.RequestAction(targetAction); // DirectAssetTrigger，受普通路由许可约束
controller.SignalEvent(eventDefinition); // SystemEventTrigger，事件输入不等于事件输出
controller.ForcePlay(action); // 显式强制入口，绕过普通路由许可
controller.SetPresentationTimeScale(effectiveScale);
controller.Tick(logicDeltaTime);

// 输入源和 Controller 分别由宿主释放。
input.Dispose();
controller.Dispose();
```

- Director 由适配器独占逻辑驱动；停止自动更新，释放时恢复原设置和服务提供者。窗口服务注入不覆盖项目的其他 Handler。
- 原输入、直接请求和事件各自有明确入口；ActionRequest 保留请求来源与候选，RequestId 与 PlaybackId 分开。Accepted 不代表已执行，Immediate 可能在提交方法返回前通知结果。
- 排名保持旧规则：Priority 大者优先，同优先级后提交输入优先，同请求按路由配置顺序。Immediate 触发当前候选池裁决，Deferred 等待下一次逻辑边界；片段调度中不嵌套切换。
- RouteWindowRouter 将 Auto 窗口的进入/活跃/退出通知接入同一请求链；打断注销不伪造自然退出。已结束来源不继续执行旧请求。
- 目标配置沿用旧可空动作槽：未配置动作时可执行事件；运行时过滤空槽，不创建伪播放。只执行事件/扩展时返回 Executed，包含动作则在目标所在位置 Start。
- 执行次数保存到源 ActionSession，按路由/目标分别计数。默认动作一次，事件默认一次，非正数不限制；仅执行成功后记数。
- ActionConfigAsset 与 ActionRouteSetAsset 保留旧 Routes/RouteSets/AppendRoutes/CollectEffectiveRoutes 的共享配置方式，当前解析会展开共享路由集。

## T07 窗口级缓冲

- 配置沿用现有触发器的 RequiredWindow 下拉，选 BufferRouteWindow 即可；本轮不新增缓冲配置结构或改画 Editor。窗口外请求不捕获，不添加全局 Preload。
- BufferRouteWindowProcesser 从旧同名处理器提炼，保留 OnEnter / OnCommandReceived / OnExit / OnDisable 与本地捕获集合。旧 CharacterCommand/WindowProcessContext 替换为现有 ActionRequest、Resolver 初评和 Controller 安全裁决点，没有增加第二套上下文或业务指令状态。
- 每个窗口片段实例各自捕获匹配候选。同 Tag 的窗口按对象身份区分；一次输入、直接动作请求或事件可以被多个匹配窗口持有，但请求只得到一个终态，执行/取消后会从其他窗口移除。
- 缓冲中不提前裁决，Immediate 也不能绕过它。自然退出后，在本次后端推进结束的安全点统一重查并排名；原始输入阶段/值不变，当前输入状态、额外条件、资源及源会话执行次数重新检查。旧版只提交最高候选的做法改为保留已捕获候选，支持高优先级失效后回退；不会临时加入捕获时不符合条件的新候选。
- 只有本请求中由真实自然退出释放的缓冲候选获得关闭后的窗口资格；不把同 Tag 的其他请求变为可执行。高候选失效而同请求仍由其他窗口捕获时，继续等待那些窗口退出。
- 打断注销不提交可执行候选；注销后的失效处理排队到安全点。来源停止、切换、完成或失败时定向取消其余待定请求，当前正在执行的请求由执行器报告结果；Dispose 清理全部。普通 Execute 的延迟/即时语义继续沿用已有链路。
- T11 已接入完成安全点：窗口退出与来源自然完成同 Tick 时，先重查/裁决到期候选，再执行完成通知与默认策略；代码交付，尚未运行验收。

### 隔离示例

`Samples/Buffer/BufferSample.prefab` 拖入空场景，进入 Play Mode 后使用组件菜单；示例只由菜单显式 Tick，不自动随 Update 推进。以下为预期，尚未实际运行：

| 菜单 | 预期 |
| --- | --- |
| 1 Buffer | 1.5 秒捕获；1.75 秒仍是来源，2 秒窗口自然退出后转 High |
| 2 Fallback | 捕获后松开 Gate，重查失败的 High 被排除，Low 胜出 |
| 3 Same tag windows | 第一条事件请求被两窗口捕获，在第一窗口退出只执行一次；随后第二条请求只由仍打开的第二窗口捕获，到其退出再执行 |
| 4 Interrupt / 7 Stop | 捕获后强制切换或停止，请求 Canceled，不在以后补执行 |
| 5 Direct request | RequestAction 通过 DirectAssetTrigger 在同一 Buffer 窗口捕获并退出执行 |
| 6 Outside window | 窗口外 Attack 被拒绝，后续窗口不会自动补捕获 |

Gate 没有自己的路由，提交它出现 accepted=false 是预期；它仍更新输入状态，用来演示重查。重叠示例使用不限制次数的事件目标，避免由目标配额掩盖重复执行。

## T08 前置动作继承与路由分桶

- `ActionConfigAsset.InheritMode` 沿用旧 RoleActionConfigAsset 的字段、四个枚举值与说明；Inspector 在原“动作完成策略”卡片内显示“派生继承策略”，完成/后续动作本身仍待 T11。
- None：只用自身路由和挂载路由集；InheritPrioritizeInherited：前置路由在前；InheritPrioritizeSelf：自身在前；InheritAndOverrideSelf：存在前置动作时仅用前置路由，否则回退自身。数值 Priority 始终先比较，“继承/自身优先”只影响同请求同优先级的配置顺序。
- 前置动作是本 Controller 上一次真正 Started 的动作资产；拒绝或准备失败但未 Started 的目标不会覆盖它。普通路由与 ForcePlay 都传给目标 ActionSession.PreviousAction；Stop/自然完成保留记录，Dispose 清除。每个 Controller 独立，不写回资产，也不链接全部历史会话。
- 只继承直接前置资产的 Routes 和 RouteSets，不递归其历史继承结果。继承路由的唯一动作槽若指向当前动作则整条排除，事件/扩展专用路由可继承。使用资产身份比较，不要求 ID 已注册。
- 从旧 ActionWindowRouteTable.cs 搬用 RouteWindowKey，并提炼分桶、合并与过滤代码；旧 actor/history/RoleActionConfigAsset 查询替换为会话前置资产，旧 ExecuteType/ExecuteAction 判断替换为现有目标列表。私有路由和共享路由集在每次会话创建时展开合并，按窗口类型＋Tag 分桶，匹配窗口后按稳定序号评估；global 条目仍走现有窗口/触发器检查。
- 分桶集合属于会话，运行中修改 Routes/RouteSets/InheritMode 后需重播以重建；不把此说明当成对字段、条件对象做了深克隆。继承路由的过渡参数仍取当前播放动作的 TransitionTable，执行次数也记当前源会话。
- PreviousActionCondition 从旧同名条件提炼，以会话前置资产替代业务历史列表；通过现有“动作状态”分类选择，不新增业务依赖。

`Samples/Inheritance/InheritanceSample.prefab` 在空场景 Play Mode 下提供 10 个组件菜单，仅显式 Tick、不自动 Update。预期：1/3 选择 SelfTarget，2/4 选择共享路由集的 InheritedTarget，5 无前置时回退 SelfTarget，6 数值优先级使 SelfTarget 胜出，7 经普通路由进入后仍选 InheritedTarget，8 拒绝继承返回当前动作的直接请求，9 前置条件匹配可执行，10 没有前置时拒绝。菜单各自重建 Controller 隔离历史；未实际运行，不作为通过证据。

## T09 提交操作

`ActionRoute.CommitOperations` 与 ExtraConditions 分开，复用现有字段绘制与通用类型选择面板。项目实现：

```csharp
bool CanCommit(in RouteEvaluationContext context, ActionConfigAsset targetAction);
void Commit(RouteExecutionContext context);
```

- CanCommit 必须只读，可能在初评、缓冲释放、裁决、实际准备后及每项提交前多次调用。实际 targetAction 按剩余动作配额确定，不是只在直接请求中存在的 RequestedAction；纯事件/扩展路由及动作槽已耗尽时为 null。
- Commit 只对胜出路由按列表顺序调用一次，然后执行原有目标列表。Commit 中可通过 context.Candidate/TargetAction、SourceSession、TargetSession 和 Services 获取所需能力；同一费用不再同时配置一个重复的额外条件。
- 保留旧费用 Check/Consume 与条件 OnCommit 的职责分离，但不引入 CharacterEntity、属性枚举、Luban 配表或费用单例。具体 ZZZ 费用/标记适配仍属 T14。示例操作位于 Samples，不进入正式类型选择菜单，运行时核心只提供通用契约。
- 顺序：只读检查 → 需要时准备唯一动作 → 检查准备实例仍有效 → 重查全部操作 → 按顺序提交 → 按顺序执行目标。准备失败不提交；准备后的服务状态可能因旧动作 Interrupted 回调变化，必须重查。仅含事件时不准备新播放，提交完成后发事件并保留来源动作。
- 多个操作不构成原子事务：前项可能改变后项所需状态，每项提交前再次检查；提交开始后条件失效或 Commit 抛异常，报告 Failed，清理本次仍拥有的失败目标播放并传播异常，不退款、不恢复标记/旧动作、不重试其他路由。纯事件路由没有新目标播放可清理，失败报告在请求层，沿用既有执行器的异常边界。
- 在准备前拒绝仍保留来源播放；准备已结束来源后再次拒绝，不伪造来源恢复。ForcePlay 继续绕过普通路由，不隐含提交路由费用。

`Samples/Commit/CommitSample.prefab` 提供 8 个组件菜单，空场景 Play Mode 下显式 Tick，以下为预期，尚未运行：

| 菜单 | 预期 |
| --- | --- |
| 1 Winner | 100→70，标记 true→false，费用/标记各提交一次，再播放 HighTarget |
| 2 Insufficient / 3 Missing flag | 拒绝，余额与标记不变，提交次数为 0，来源继续播放 |
| 4 Competing routes | 只胜出高优先级费用 30，不扣落选费用 50 |
| 5 Before resolution | 请求接收后余额改为 0，执行前拒绝且来源继续播放，无提交 |
| 6 Prepare callback | 旧动作中断回调将余额改为 0，准备后拒绝，无提交，不自动恢复旧动作 |
| 7 Commit throws | 扣费后标记提交抛异常，余额仍为 70，标记未消费，失败目标停止，不退款 |
| 8 Events only | 先扣费/消费标记，事件读取到更新后的状态，来源仍播放 |

## T10 有序目标与执行配额

- RouteExecutionTracker 从旧同名源码提炼，保留目标次数、整条耗尽判断、成功记数与查询职责；每个 ActionSession 独占一份，延续新系统按“路由＋目标对象”组合计数的语义。重播新建会话，而非清空旧会话，所以动作后的尾部事件仍写入原来源的计数。
- 保留原 Targets 列表及 Editor：一个可空动作槽、可排序事件/扩展、动作固定一次、事件非正次数不限。候选只检查尚有配额的有效目标；耗尽事件的接收者不可用，不阻止其他剩余目标。整条耗尽则不再进入提交操作。
- 执行前收集本次剩余目标并保留原顺序；只有剩余列表中仍有动作槽时才准备播放。无剩余目标直接拒绝，无需准备或 Commit；动作槽耗尽而还有事件时只执行事件，不重新播放或依赖该动作的过渡参数。
- 每项执行前再检查播放身份、剩余次数和目标能力；目标成功返回后才记数。事件回调替换播放，即使它是最后一项，也返回 Canceled 并停止旧执行链；刚成功完成的项保留记数。异常项不记成功，之前成功的项不回滚；沿用 T09 已提交操作不退款的边界。
- 计数可通过 `sourceSession.GetExecutedCount(route, target)` 读取；不暴露共享资产上的运行计数，也不把旧来源次数转移给目标会话。
- Candidate.TargetAction 保留配置的动作槽身份；本次有效动作由剩余配额决定。操作 CanCommit 的 targetAction 与 ExecutionContext.TargetAction 是本次实际准备的动作，没有动作要执行时为 null；路由级 CommitOperations 仍按每次成功选定的执行尝试运行，技能费用适配可据实际动作判断是否需要消耗。

`Samples/TargetQuota/TargetQuotaSample.prefab` 提供 8 个显式 Tick 菜单，以下为预期，尚未运行：

| 菜单 | 预期 |
| --- | --- |
| 1 Partial quota | 三次请求后 A=1、B=3、C=2，按剩余目标依次执行 |
| 2 Exhausted A | A 已执行一次后禁用其接收能力，第二次仍可执行 B/C |
| 3 All consumed | 第二次请求被拒绝，Commit 计数仍为 1 |
| 4 Ordered | A→动作→C，各记一次到原来源会话 |
| 5 Before action replacement | A 回调切到 Replacement；A=1、动作=0、C=0，结果 Canceled |
| 6 Last event replacement | A/动作/C 已执行并记数，C 回调替换后结果 Canceled，Replacement 保持播放 |
| 7 Event failure | B 抛异常时 A=1、B=0、C=0；显式新请求可继续执行 B/C，不自动重试 |
| 8 Replay | 相同资产重播后新会话重新可执行；旧会话查询仍保留原次数 |

## T11 动作生命周期

- 搬用旧 ActionConfigAsset 的 CompleteMode/CompleteAction 字段、旧 Inspector 的完成卡片及非连续枚举解析；提炼旧 HandleActionComplete/CheckEarlyCompleteActionTransition 的顺序。旧实体 ActionRoot 改由宿主设置 `controller.DefaultAction`；不引入宏观 FSM，也不修改 ATEditor 核心。
- 原生 Completed 到达时暂存完成会话，保留本次结束边界的路由资格。Controller.Tick 后端推进后的安全点先收集并裁决已到期 Buffer/Auto 候选；普通条件、费用、剩余目标仍重查。纯事件退出路由也能执行，不需要虚构一个仍在播放的 Director。
- 退出路由一旦实际接管（包括纯事件），不再叠加自动后续；接管后失败也不改走另一条或自动恢复。只对真实退出/已捕获候选保留资格，不允许结束后的普通新输入绕过窗口。
- 完成通知顺序：先执行胜出退出路由及其目标/RequestExecuted，再清理来源剩余请求，发来源 Completed；若没有路由接管，且回调没有 ForcePlay/Stop/Dispose，才执行完成策略。若路由开始了目标，其 Started 可早于来源的 Completed。自然完成只发 Completed，强切/Stop 走 Interrupted，不将中断伪装成自然退出。
- 完成策略：Stay 不自动切换；TransitToAction 采用 CompleteAction；其他情况或未填 CompleteAction 回退 DefaultAction；未指定默认动作则完成后空闲。后续/默认流转使用源动作 TransitionTable 的 StartTime/混合参数，是显式完成策略，不隐含提交路由费用。循环由 ActionTimeline.isLoop 决定，Stay 不额外持有已释放的动画后端。
- HasEndTime 沿用旧含义：只在 TransitToAction 到 CompleteAction 的自动衔接时，按源动作时间到 EndTime 提前切换；普通路由不因此等待。逻辑步长仅按 Director 局部 Speed 换算动作边界，不再乘全局倍率。切换后新动作从配置 StartTime 开始，本次 Tick 不追加推进新会话。
- Controller 的 Completed 由 Tick 安全点发送；完成回调中 ForcePlay/Stop 优先于旧策略。每次只处理当前完成队列批次，回调中产生的新完成留给下次 Tick，不递归排空零时长自衔接。Shutdown 清理队列，不在 Dispose 后补做自动流转。
- 目标缺时间轴通过 Failed 观察；无效过渡参数/启动异常沿用失败通知与异常传播。准备前失败保留尚在播放的来源；已结束来源不自动恢复。DefaultAction 的 ZZZ 装配留给项目接入，未在正式角色中替换。

`Samples/Lifecycle/LifecycleSample.prefab` 提供 11 个显式 Tick 菜单，以下为预期、未实际运行：

| 菜单 | 预期 |
| --- | --- |
| 1 Default / 2 Stay | Default 完成后 Root；Stay 完成后不自动切换 |
| 3 Follow | 使用源过渡表，FollowTarget 从 0.25 秒开始 |
| 4 Buffer | 暂停时不释放；恢复后源完成同帧 Buffer 优先于 Auto 和配置后续 |
| 5 Auto | Auto 的 OnWindowExit 路由在来源完成同帧胜出，不改走配置后续 |
| 6 Events only | 完成边界事件可执行，之后空闲，不叠加后续 |
| 7 Early | 源 Speed=2，逻辑 0.5 秒达到动作 EndTime=1；后续从 0.25 秒开始，来源 Interrupted |
| 8 Callback ForcePlay | Completed 回调的 Replacement 不被原 CompleteAction 覆盖 |
| 9 Stop | 缓冲期间 Stop 只取消/打断；Completed 回调 Stop 阻止自动后续 |
| 10 Zero self | 每 Tick 有界处理，不在一个调用栈里无限自衔接 |
| 11 Missing target | 来源 Completed 后报告后续目标 Failed，不静默切 Root |

## 过渡与编辑器来源

源动作的 TransitionTable 按目标保存一份切入/混合配置，多条路由共用，不逐路由重复填写。运行时据此构造组合播放参数；ForcePlay 可显式传入 TimelineTransitionParameters/TimelineTimeParameters。普通路由局部 Speed 暂为 1，没有逐路由速度字段。

ActionEditorSources.WindowOptionsProvider 可由项目提供已有工作区的窗口目录；没有项目接入时，从当前动作时间轴读取。路由集默认读取引用它的动作时间轴，不创建新角色数据库。旧无效引用显示/保留/替换及 AllowedTypes 筛选交互仍在。 窗口选项按宿主资产缓存，打开 Inspector、切换触发器、更换时间轴引用或 Undo/Redo 后在下次需要时重新收集；下拉框右侧刷新按钮可手动更新同一宿主的全部窗口选项。Inspector 关闭时释放该宿主缓存，不在每次绘制/计算高度时扫描资产。手动修改时间轴而保持 Inspector 打开时，请点刷新；路由集选项为多个使用方时间轴的并集，不保证每个使用方都存在所选窗口。

### 工作台与工作区（T12-W，开发交付未验证）

工作台位于 `Editor/Workbench`，属于 ActionSystem 编辑器；壳内部只负责公共工作区、模块与页面调度。新入口为 Tools/ActionSystem/配置与资产工作台；旧 Tools/Workbench 入口与原窗口保持独立，选择记录也已分离。当前按测试要求改为读取 Sample/Workbench/Workspaces.json，旧业务不自动注册；测试动作目录与来源见 Sample/README.md。用法与扩展注册见 [工作台说明](Editor/Workbench/README.md)。

默认 `WorkbenchActionWorkspaceSource` 从公共工作区身份与 ActionSystem 的动作目录配置获取归属，动作不必先绑定时间轴。Inspector 保留分类导航/使用方浏览；预览字段已从 ActionWorkspace 移除，改由 ATEditor 扩展配置区块负责。`ActionEditorSources.WorkspaceSource` 可替换，null 恢复工作台默认来源；原 ATEditorActionWorkspaceSource 仍可显式指定。

动作制作配置可设置目录、文件名模板和任意 SO 内容来源；代码来源可注册 IActionContentSource。条目必需 Id/Name，映射同时对照动作 ID 与实际资产文件名；重复/冲突保留候选，不自动覆盖。未选来源仍能直接制作动作，Luban/Excel/Odin 均非壳的强制依赖。

T13 已复制旧过渡工具并局部解耦到 Editor/ActionTransitionWorkbench，注册 ActionEditorSources.OpenTransitionWorkbench。动作 Inspector 与新工作台行内“过渡”可打开，菜单为 Tools/ActionSystem/动作过渡工作台；旧过渡工具保持不变。预览模型手选，保存实际源动作与可选同步时间轴 SO，额外导出可通过回调提供。详见该目录 README，尚未运行验证。

## 条件边界与通用选择面板

- `RouteModifierCheck.InputCondition` 使用 `IInputCondition`，只读取 `InputConditionContext` 中的输入状态和当前请求采样；`ActionRoute.ExtraConditions` 使用 `IRouteCondition`，读取完整路由上下文及项目服务。两者不互相继承，也不会出现在彼此的候选列表中。
- 输入条件包含按住状态、向量区间及 AND/OR 条件组；额外条件包含来源动作、请求来源及 AND/OR 条件组。旧角色、怪物、索敌、战斗条件仍属于项目适配工作，不把它们塞回通用核心。
- 类型选择使用 `SelectionPopup`：搜索框→横向分类页签→可滚动列表，支持上下键、Enter、Esc。搜索作用于当前页；默认“全部”页可跨分类搜索。重复选中当前类型不会重置参数；选择支持清空和 Undo/Redo。
- `RouteImplementationDrawer` 按字段声明的接口发现实现；类型可使用 `[SubclassDisplayName("显示名")]`、`[SelectionCategory("分类名")]` 提供列表信息。没有分类的类型归入“其他”；项目实现可声明“角色”“怪物”等分类，不需要改面板源码。分类不等于实体能力校验，条件实现仍须自行检查所需业务服务。
- 面板本体不依赖条件或反射：其他编辑器可构造 `SelectionPopupPage`（页名和条目列表）、`SelectionPopupItem`（显示名、任意值、可选搜索文本），传给 `SelectionPopup` 并接收选中回调。反射发现、配置实例创建和序列化写入由调用方负责。
- 保留 `InputHeldCondition` 的类型名和字段，改为输入条件接口；条件隔离批次检索时未发现旧序列化记录，未批量迁移或清空用户资产；T07 的新 Buffer 示例已正常配置该输入条件。尚未接入输入时间条件，面板不显示空的“输入时间”页。

## 当前限制与示例

T10 多目标/配额与 T11 完成时序/策略已开发交付、未验证，不能将静态检查写成运行验收。

- T07 窗口级缓冲开发已交付，尚未运行验证；T08 前置动作路由继承与分桶开发已交付、未验证；T09 通用提交操作已开发交付、未验证，ZZZ 适配未接入；T11 完成策略、指定后续动作与 CompleteAction 提前退出已接入；全链路验证仍未执行。
- 完成同帧候选优先已接入 T11，仍需用户指定测试后验证真实时序。
- HasEndTime/EndTime 只驱动配置后续动作的提前退出；过渡工作台已在 T13 开发交付，未运行验证。完成策略卡片已恢复旧控件并接入行为。
- T12 工作区来源与 Inspector 导航已开发交付，未验证；T13 过渡工作台已复制提炼、开发交付，未验证。
- 原隔离示例仍位于 MinimalAction、MinimalInput、MinimalRoute、Arbitration；Alignment 示例仅保留事件→动作→事件和纯事件流程。菜单预期与原规则一致，但均未实际运行。

本轮对隔离动作使用 FormerlySerializedAs 保留旧字段映射，同时将资产字段和托管类型名落为提炼后的旧结构命名；保留 GUID/meta。修改前完整 ActionSystem 本地副本保存在临时目录，路径记录于 docs/实施状态.md。没有改动正式角色、旧业务代码、原 Editor 或第三方插件。

## 生成访问与项目扩展（2026-10-20，开发交付）

输入配置中启用“生成访问类”，保存时同步输入与“扩展事件访问”的代码。事件映射仅保存项目共用的 EventDefinition 引用，不映射设备、不自动发送；路由仍引用同一份定义资产。

生成属性提供严格访问（例如 access.Move），同时提供 TryGetMove(out definition)。重命名保留旧别名；移除保留失效成员和 TryGet 方法，避免现有扩展出现缺少成员的编译错误。已经发布的名字不能改指向另一条目；更改生成类名／命名空间、手动删除整个生成文件仍须显式迁移调用方。缺失配置不应依靠捕获属性访问异常来控制流程。

扩展声明所需成员，并在 InputRuntimeChanged 建立连接时检查一次：

```csharp
[InputAccessDependency(typeof(ProjectInputs), "Move", "LostMove")]
public sealed class ProjectMovement
{
    public static ProjectMovement TryCreate(ActionInputRuntime input)
    {
        if (!InputAccessDependencies.TryValidate(typeof(ProjectMovement), input, out string reason))
            return null; // 仅不启用此扩展，其他动作仍正常。
        var access = new ProjectInputs(input);
        access.TryGetMove(out var move);
        // 在此连接输入、创建实例状态；释放／更换连接时退订。
        return new ProjectMovement();
    }
}
```

ProjectInputs 是项目根据自身配置生成的类型，不是系统内置类型。扩展作者负责在连接时调用检查／TryGet，并在失败时跳过自身；属性标注不自动接管任意业务对象的生命周期。配置编辑器、保存生成和脚本重载会对声明依赖的扩展给出缺失警告。旧连接释放后访问仍明确报错，不能用 TryGet 继续借用旧数据。输入／事件的共享身份与每个角色独立的平滑向量、计时状态分开。

Ellen 试点已启用 EllenPilotInputAccess；EllenPilotMovementInput 通过上述流程接入，无需逐角色拖 Move、LostMove、LostRawMove，调试事件也使用共享生成入口。缺失移动依赖只跳过移动扩展；正式旧业务未替换。本轮未编译或运行验证。
