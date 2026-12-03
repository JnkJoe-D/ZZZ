# ActionSystem 内置输入、独立配置编辑器与代码生成实施计划

日期：2026-10-19。状态：用户已批准按计划分步执行；IN-01—IN-07 开发交付，用户反馈样例正常；IN-08 本次定向检查通过，具体边界见末尾记录。每轮只推进当前任务，不把历史 T16 试点变为正式角色替换。

## 最新边界修订（2026-10-19，用户已授权开发）

- 内置的是按绑定配置读取真实输入、提供统一状态/事件，以及动态触发源/阶段选择；不内置任何具体条件。具体输入和额外条件由外部实现，并只读取 ActionSystem 数据，不访问原生 InputAction。
- 本次已迁出七个具体条件并同步序列化引用；原生实现/getter 内部化，编辑器通过字段标记支持扩展条件，不引用具体实现。
- Ellen 原先为迁移保留的 RawMove/Move 双身份已合并为配置内唯一 Move；业务向量和停步事件保留。原生调试 Map 移除，功能以面板按钮提供；旧输入演示也改为配置驱动。
- 本次仅开发交付，未编译/测试。历史 IN-08 通过结果不覆盖本次改动，下方按批次保留的旧描述由本节更新。

## 1. 目标与最终使用流程

新项目引入 ActionSystem、ATEditor 与 Unity Input System 后，基础输入驱动动作不再要求项目自己实现适配器、逐输入订阅回调或编写转发 switch。

1. 使用 Unity 原有编辑器创建 `.inputactions`，配置按键、摇杆与交互。
2. 打开 `Tools → ActionSystem → 输入配置` 独立窗口，创建或打开一份 InputBindingAsset（界面称“输入绑定集”）。
3. 在窗口内创建、编辑、纳入已有 InputDefinition，为每项绑定普通 Action 与可选的 Hold Action。
4. 保存配置；需要代码访问时，按输入项的代码名称自动生成 C# 访问类。
5. 在 ActionConfigAsset 或共享路由集 Inspector 中选择输入绑定集作为编辑上下文；输入与阶段下拉仅提供该集中的有效选项。
6. 角色挂载内置 ActionSystemPlayer，指定 Director、默认动作与输入绑定集；进入游戏自动接通输入、路由与播放。
7. 已经由项目创建 Controller 的角色，可使用内置 ActionInputRuntime 接入同一套绑定配置；不要求再写每种输入的转换逻辑。

通用库不内置 Attack、Evade、Ultimate 等业务名称。本文使用这些名字只为说明配置与生成结果。

## 2. 当前事实、变化点与约束

| 当前代码 | 已有能力 / 本次缺口 |
| --- | --- |
| Runtime/Input/InputDefinition.cs | 已有输入身份与值类型；没有统一管理界面 |
| Runtime/Input/InputSignal.cs、InputState.cs | 已有阶段、数值、IsPressed 与点击记录；Canceled 目前强制清空物理状态，需要区分交互取消与实际松手 |
| Extensions/InputSystem/InputBindingAsset.cs | 已有普通/长按引用；目前没有代码名称、稳定条目标识与代码生成设置 |
| Extensions/InputSystem/InputActionAdapter.cs | 已能采集普通阶段和 Hold.performed；普通 Action 被强制必填，不能完成仅 Held 配置；仍有独立 State |
| Runtime/ActionController.cs | 已能按 InputDefinition 与阶段裁决路由，持有 Inputs；没有完整内置输入接线 |
| Runtime/Config/RouteTriggers.cs | IntentCommandTrigger 已按资产身份＋阶段匹配；阶段目前是未经配置筛选的枚举 |
| Editor/RouteImplementationDrawer.cs | 已有多态展开与字段绘制，需沿用，不重做整套路由 UI |
| EllenActionPilot.BuildInput | 在试点代码中临时构建 Action/设备绑定并转发；仍未使用磁盘上的输入绑定配置 |

确定的变化点是输入数量、显示名、代码名称、设备绑定和可用阶段；保持稳定的是 InputDefinition 资产引用、通用输入消息及现有路由裁决。

工程约束：保留 GUID/meta、现有路由/条件序列化兼容、外部逻辑 Tick 和默认动画 Handler。旧业务输入、旧 PlayerControl、旧动作/时间轴不修改。所有改动以当前工作树为基线，不覆盖其他 Agent 的修改。

## 3. 内置边界与方案取舍

选择“配置驱动的内置运行时＋可选生成访问类”。不采用“每个项目生成一份独立输入适配器”作为基础运行前提。

- 将现有两份输入接入源码及 meta 从 `Extensions/InputSystem` 移到 `Runtime/Input/InputSystem`，作为默认交付能力。
- 默认依赖 Unity Input System；核心消息/状态保持不直接读取键盘，以便测试或替换输入源。内部目录分层不等于要求项目安装另一个扩展。
- 保持现有序列化类型、字段与命名空间；例如 `ActionSystem.InputSystem` 仍可作为内部功能分组，不因移动目录而更名类型。
- 输入窗口、绑定运行时、自动接线、宿主组件与生成器全部位于 ActionSystem 内。不向 Gameplay 或 ATEditor 增加输入职责。
- 代码生成只生成配置的强类型访问入口；常规运行不需要它。修改绑定数据可以立即改变下一次启动使用的输入，无需改业务代码。
- 代价是 ActionSystem 的默认交付明确依赖 Input System；收益是新项目基础接入不用自己实现设备适配。独立导出/UPM 包与全项目 asmdef 重组不夹带在本批中。

## 4. 资产关系与目录、类拓扑

### 4.1 继续只维护三类输入配置

| 配置 | 权威内容 | 不放什么 |
| --- | --- | --- |
| `.inputactions` | 设备绑定、Action 类型、Interaction、Processor、ActionMap | 路由、角色费用与动作选择 |
| InputDefinition | 可复用的输入身份、显示名称、值类型 | 每个玩家运行状态；特定绑定集的阶段列表 |
| InputBindingAsset | InputDefinition 与普通/Hold Action 的映射；条目代码名称、稳定 ID；生成设置 | 第二份按键表；第二套 Hold 计时 |

InputActionReference 是对某个 Action 的引用，InputActionBinding 是绑定集中的一行，均不再包装成新的业务资产。

每个绑定条目增加持久 EntryId 和 CodeName。EntryId 在创建条目时产生，保存、排序、改名不变；复制为同集新条目时产生新 ID。它用于定位绑定条目，不替代 InputDefinition 的资产身份。路由继续直接引用 InputDefinition。

CodeName 与显示名称分开：创建时提供默认代码名称，之后在窗口明确编辑。相同绑定集内必须合法且唯一，不能与生成类成员冲突。生成类名称、命名空间、输出路径由绑定集保存。

### 4.2 拟议目录

```text
ActionSystem/
  Runtime/
    Input/
      InputDefinition.cs              现有，保留资产身份
      InputSignal.cs                  现有，保留四阶段与 IsPressed
      InputState.cs                   现有，统一状态与点击边沿
      InputPhysicalState.cs           新增：不带路由阶段的物理状态快照
      IActionInputSource.cs           新增：可替换输入源的小接口
      ActionInputRuntime.cs           新增：内置接线、状态更新、阶段过滤
      InputSystem/
        InputBindingAsset.cs          移入并扩展现有配置
        InputActionAdapter.cs         移入并改造现有采集代码
        InputBindingCapabilities.cs   新增：有效映射与阶段能力分析
    Hosting/
      ActionSystemPlayer.cs            新增：默认 Unity 生命周期入口
  Editor/
    Input/
      ActionInputEditorWindow.cs       独立窗口
      InputBindingAssetEditor.cs       Inspector 摘要与窗口入口
      InputBindingValidation.cs        保存诊断
      InputAccessCodeGenerator.cs      访问类生成
      InputEditorContext.cs            编辑上下文与缓存
      InputRouteFieldDrawers.cs        输入选择与阶段下拉
```

以上文件名为拟议职责，不按文件数机械拆分小工具；实施时简单辅助函数可留在所属文件。保留旧类所在文件的 meta；不重新创建已存在的脚本。

```mermaid
flowchart TD
    W[独立输入配置窗口] --> D[InputDefinition]
    W --> B[InputBindingAsset]
    B --> U[已有 InputActionAsset]
    W --> G[生成强类型访问类]
    B --> C[InputBindingCapabilities]
    C --> E[路由输入与阶段下拉]
    H[ActionSystemPlayer] --> R[ActionInputRuntime]
    H --> AC[ActionController]
    R --> A[内置 InputActionAdapter]
    A --> U
    A --> P[物理状态快照]
    A --> S[InputSignal]
    P --> R
    S --> R
    R --> AC
    AC --> ST[InputState：唯一权威状态]
    AC --> Q[现有窗口 / 路由 / 裁决]
    Q --> PB[现有 ATEditorPlaybackAdapter]
    PB --> DR[ActionDirector 默认播放链]
    G --> R
```

图中生成访问类调用通用运行时查询，不控制运行时是否启用，也不增加一套订阅循环。

## 5. 输入阶段与配置联动契约

本批保留现有枚举值及数值：Started、Performed、Canceled、Held。普通输入在界面称“普通 Action”，避免与 Unity Tap Interaction 混淆。

| 绑定情况 | 可配置阶段 |
| --- | --- |
| 只有有效普通 Action | Started / Performed / Canceled |
| 只有有效 Hold Action | Held |
| 普通与 Hold 都有效 | 四种阶段 |
| 两项都未绑定 | 草稿可保存，不能作为可用输入运行 |

普通阶段遵循对应 InputAction 的原生回调，不保证所有 Interaction 都产生相同回调时机。Hold 必须具有实际有效的 Hold Interaction；不是按名称猜测，也不是 Started 后自行倒计时。长按时长由该 Interaction/项目默认设置决定。

- 普通 Action 与 Hold Action 必须是不同 Action；同一绑定集中不允许同一 Action 映射给多个不同语义，沿用现有约束。
- 能力分析考虑 Action 及绑定上的 Interaction；不能用简单名字后缀或字符串包含判断。混合交互/绑定差异必须显示诊断，运行时仅将实际 HoldInteraction.performed 转为 Held。
- 只绑定 Held 时，内部仍观察其开始/取消并更新真实按住状态，不对路由额外伪造普通 Started/Performed/Canceled。
- 不自动创建缺少的 Hold Action，不默默复制键位，不修改 `.inputactions`。窗口提供“打开原输入资产”入口，开发者在 Input System 编辑器配置后再引用。
- Held 延迟裁决仍重查最新 IsPressed，窗口、优先级、缓存与消费规则沿用当前系统。
- 六阶段“普通/长按 × Started/Performed/Canceled”属于后续另行确认的模型变更，本批不实施；Hold.started 本身发生在按下时，不能当作已经确认长按。

可用阶段来自当前绑定集的映射能力，不写回 InputDefinition 的全局开关。同一输入定义允许被不同绑定集复用。

路由 Inspector 增加明确可见的“输入绑定集（编辑上下文）”。它只决定该 Inspector 的可选项和诊断；不成为 ActionConfigAsset 的运行时设备依赖。运行时真正使用的绑定集由宿主指定。未指定编辑上下文时提示选择，不擅自拿全项目所有配置的并集代替。

配置失效时保留路由原值并显示“当前绑定集不支持该阶段”，不悄悄改成 Started。切换输入也不自动覆盖已有阶段；只有用户明确选择才改数据。

## 6. 内置采集、状态更新与宿主生命周期

### 6.1 物理状态与交互事件分开

IsPressed、数值与真实按下边沿属于物理状态；Started/Performed/Canceled/Held 属于配置交互产生的路由事件。

现有 InputSignal 在 Canceled 时强制零值/松手，不能覆盖通用 InputAction 语义：例如某个 Tap 交互取消时，玩家可能仍按着按键。本批需要删除这个隐含等式，由实际物理采样更新状态，不能依赖“收到 Canceled 就一定松手”。

内置采集器在原生回调前同步相关物理状态，并在 Input System 更新边界补齐状态采样；后者只同步状态，不产生路由事件，不使用动作逻辑 Tick 计算长按。必要采样限定在当前启用绑定集，无全项目扫描。

```text
Input System 更新
  ├─ 物理状态变化 → InputPhysicalState → 更新 Controller.Inputs
  └─ 原生交互回调 → InputSignal → 检查绑定能力 → Controller.SubmitInput
                                                    ↓
                                            现有路由匹配与裁决
```

InputState 以物理 false→true 边沿记录一次点击，长按完成与重复状态同步不重复计数。直接 SubmitInput 的非设备调用也走同一状态更新规则，保留已有示例的可用性。交互取消不凭空增加或清除真实点击。

Controller.Inputs 作为接通后唯一权威状态；ActionInputRuntime 直接暴露它。采集器不再维护另一份可独立漂移的 InputState。独立输入示例也通过内置运行时获得状态，不要求项目手动拼接两个状态容器。

### 6.2 资产实例、启停与可替换入口

默认运行时创建自己的 InputActionAsset 实例，按 Action 的稳定 ID 将配置引用解析到实例；不能一边监听克隆、一边从原资产读取值。启用/停用和销毁只作用于自己持有的实例，不禁用其他玩家或旧系统的资产。

首版绑定集限定一个源 InputActionAsset，可覆盖其中多个 Map；不以 Action 名字重建映射。设备多人配对和完整 PlayerInput 管理不夹带实现，当前本地玩家必须明确谁启用输入。

ActionInputRuntime 内部订阅输入并更新/提交给 Controller。支持启停控制：关闭时撤销自己尚未执行的输入请求并清理相应状态，不停止无关系统事件或销毁借用 Controller；重启采样当前状态，不伪造点击与长按完成。

IActionInputSource 只约定状态、事件与启停/释放，用于以后接入其他输入来源。默认实现随 ActionSystem 交付，常规开发无需实现该接口，不增加来源工厂体系。

### 6.3 默认组件与现有项目接入

ActionSystemPlayer 的 Inspector 仅包含 Director、默认动作、输入绑定集与驱动方式；不出现 Attack、Evade、目标、相机、移动向量等业务字段。

- 默认组件创建并拥有 Controller 与 ActionInputRuntime，默认在 Start/显式初始化点启动，避免 Director 的同对象 OnEnable 顺序问题。
- 默认 Unity Update 按明确的游戏时间驱动 Controller；外部 Tick 模式不自行再 Tick。时间轴仍由现有 Controller→播放适配器唯一推进。
- Director 的动画/VFX/音频继续默认服务，不手动创建动画 Handler；项目仍可使用现有服务注入覆盖业务能力。
- 禁用/销毁按先撤销输入订阅与待定输入、再结束自己拥有的播放和运行时实例的顺序清理。
- Ellen 等已有 Controller 的宿主调用内置连接方法接入输入，不再写输入枚举映射或逐按键订阅；已有 Controller 仍由原宿主驱动和释放，不能再叠加 ActionSystemPlayer 创建第二个 Controller。

## 7. 独立编辑器与生成代码

### 7.1 窗口布局与保存

入口 `Tools/ActionSystem/输入配置`；InputBindingAsset Inspector 提供打开按钮。复用已有 SelectionPopup 的搜索/分类交互，不新增工作台页签。

- 顶部：绑定集、源 InputActionAsset、创建/打开、保存、刷新。
- 左侧：输入项列表、搜索、新增/纳入已有定义、移除绑定。
- 右侧：InputDefinition 引用、显示名称、值类型、CodeName、普通 Action、Hold Action、阶段能力与诊断。
- 生成区：生成开关、类名、命名空间、路径、生成预览与重新生成。

下拉只列所选 `.inputactions` 的实际 Action，显示 Map/Action 路径和 Interaction 概况。没有 UltimateHeld 就保持未绑定，不能通过勾选启用长按。

新增定义由 Unity 资产 API 创建；修改支持 Undo/Redo。移除绑定不自动删除 InputDefinition，以免破坏路由引用。重命名与编辑保留 GUID，不手写 YAML。

保存只处理本绑定集及本窗口明确编辑的定义，再执行需要的代码生成；不全局保存无关脏资产。无效映射可作为草稿保存并显示诊断，运行时不得默默跳过后宣称初始化成功。生成名称错误时保留上一份生成文件并报告，修正后可重试。

配置保存、相关 `.inputactions` 重新导入、撤销重做时刷新当前绑定集的能力缓存；窗口打开/Inspector 改选输入/手动刷新也使用该缓存。OnGUI 每次重绘不扫描全项目资产，也不轮询整个输入表。

### 7.2 动态代码生成的具体含义

例如窗口里把某输入的 CodeName 配为 `xxxAttack`，自动生成：

```csharp
// 以下为拟议生成结果，非手写业务内置字段。
public sealed class PlayerInputs
{
    private readonly ActionInputRuntime _runtime;

    public PlayerInputs(ActionInputRuntime runtime) => _runtime = runtime;

    public InputDefinition xxxAttack => _runtime.GetDefinition("<持久绑定条目ID>");
}
```

开发者需要查询时可写 `controller.Inputs.IsPressed(inputs.xxxAttack)`。无代码接入的常规组件不必创建这个访问类。

- 将 CodeName 从 xxxAttack 改为 PrimaryAttack，保存后属性变为 PrimaryAttack；绑定 EntryId、InputDefinition GUID 与所有路由引用不变。
- 类中的字段名/属性名来自配置；公共运行时没有 case Attack/case Evade，也不通过名字猜动作。
- 旧项目代码若引用 xxxAttack，会正常出现编译错误提示需要改调用名。本工具不自动修改用户手写源码，也不通过保留隐藏别名掩盖重命名。
- 生成器按模板输出固定结构，由稳定条目 ID 查运行时字典，不使用列表索引；排序不会改变访问结果。不在 Player 中使用 AssetDatabase 或依赖 Resources 路径。
- 绑定键位、Hold 时长或 Action 引用变化不必改代码。只在输入项/代码名称/生成设置影响输出且内容实际变化时写 `.cs`，避免每次保存触发重编译。
- 若同时启用 Input System 自己的包装类生成，两者职责不同；默认组件仍只使用本次运行时持有的同一套资产实例，不意外创建两份输入。

## 8. 修改清单与逐步执行任务

现有文件主要修改点：InputDefinition、InputBindingAsset、InputActionAdapter、InputSignal、InputState、ActionController、RouteTriggers，以及与输入选择相关的字段绘制。窗口/路由/裁决主体保留；输入条件类的 SerializeReference 类型名与字段保持兼容。

新组件不改 ATEditor 的 Director API。只迁移 Extensions/InputSystem 两份源码的物理位置，保留 meta/命名空间；不同时做全模块程序集迁移。

| 任务 | 本步实现 | 可审阅的交付 / 本步停止点 |
| --- | --- | --- |
| IN-01 内置配置基座（开发交付） | 两份源码与 meta 已移入 Runtime/Input/InputSystem；绑定集已增加源资产、EntryId、CodeName、生成设置；已增加统一能力分析 | 旧字段/命名空间/GUID 保留；未编译/运行验证；未写窗口/宿主 |
| IN-02 独立输入编辑器（开发交付） | 独立窗口＋绑定集 Inspector 入口；定义管理、Map 分类 Action 选择、诊断、Undo/保存/刷新已编写 | 未编译/运行或实际操作界面；生成设置只保存参数，等待用户审阅 |
| IN-03 路由配置联动（开发交付） | Action/RouteSet Inspector 上下文选择、输入/阶段筛选、条件输入选择、失效值保留与提示、缓存失效联动已编写 | 仅 Editor 改动；未编译/实际界面验收，不改目标列表/窗口/运行裁决 |
| IN-04 原生采集与状态（开发交付） | 原生来源契约、仅普通/仅 Held/两者、独立物理快照、唯一状态容器、按 ID 解析的运行时资产副本已编写 | 必要消费者已调整；未编译/运行验证；自动宿主与接线仍待 IN-05 |
| IN-05 自动运行接线（开发交付） | ActionInputRuntime、ActionSystemPlayer、配置能力过滤、订阅/清理、已有 Controller 接入与输入请求定向撤销已编写 | 默认组件与借用 Controller 接法已说明；未编译/运行验收，不含移动/战斗实现 |
| IN-06 代码生成（开发交付） | 保存/手动生成、名称/路径诊断、缓存预览、稳定 ID 访问、未变不重写及输出移动已编写 | 未在 Unity 运行生成或编译；两次改名/排序和路径迁移结果待指定验证 |
| IN-07 隔离样例接入（开发交付） | 包内默认 Player 样例、Ellen 独立原生输入源/绑定集草稿、内置接线、原生引用准备菜单已编写 | 首次引用准备尚未运行；未编译/玩法验证；旧源/旧角色不改 |
| IN-08 指定验证（本次范围通过） | 四项 Editor 检查通过；实际 Play Mode 原生组通过，组内五项通过；用户反馈样例正常 | 证据及未覆盖项见本节末尾；未切正式角色、未扩大 Player/性能回归 |

每次“执行下一步”只推进一个明确任务，必要调用方在该步一并调整；任务结束交付本步改动，不自动串行执行剩余任务。开发任务不自动启动 Unity 编译、测试、Computer Use 或独立 Review。

Ellen 的 RawMove/Move 双身份转发、平滑/残留方向和 LostMove 系统事件要单独对照保留：普通项目的单输入映射不要求写这些；试点保留确有业务含义的处理，不把它们硬编码进公共输入库。其 H/U/P/R 调试按键可保留在试点，不当作通用包功能。

## 9. 针对性验收与回退

以下是后续测试范围，不是本轮已执行结果：

| 检查 | 预期 |
| --- | --- |
| 无 Gameplay 的最小角色 | 仅 Director＋默认组件＋输入/动作配置即可从输入流转播放，默认动画链工作 |
| 自定义输入名 | 新增 XxxAttack、改名、调整顺序，生成访问正确，公共源码无新增分支 |
| 无 Hold 的输入 | 阶段下拉不提供 Held，运行无伪造 Held |
| 仅 Hold 的输入 | 无普通路由阶段；按下/松开仍即时更新 IsPressed，达到阈值仅一次 Held |
| 普通 Tap Interaction 取消 | 取消事件与实际物理按住分开，不错误判松手；点击仅按真实按下边沿计一次 |
| 配置变更与失效 | 重新导入输入资产后能力刷新；旧无效阶段有提示，不覆盖或默默回退 |
| 生命周期 | 禁用/重启不重复订阅、不重放旧请求，不影响外部拥有的 Controller 与原资产 |
| 时间语义 | Hold 依赖 Input System 原生真实时间；慢动作不重复倍率；外部 Tick 模式无双驱动 |
| 保存和代码生成 | Undo/重载保留映射与 GUID；代码名变化才改变访问接口，内容未变不重写 |
| 旧资产隔离 | 旧 PlayerControl、旧角色输入/路由/时间轴内容与 GUID 保持 |

按用户授权分别执行必要编译、少量核心行为验证与一个最小真实输入场景；不每步重复全量测试。Input System 原生回调、尤其交互取消后的物理状态，必须有真实引擎证据，不能仅靠自造消息证明。

每个任务实施前查看当前 Git 差异；仅在用户要求时提交检查点。回退基于明确提交或本任务文件差异，不对脏工作树执行整体 reset/restore。代码生成输出单列，旧资源不纳入替换；源码移动须连同 meta 一起恢复。

## 10. 已确认方案与当前进度

已明确的用户要求：ActionSystem 内置输入链；独立编辑器；按实际 InputAction 能力配置；代码访问名随输入配置生成；不包含业务按键常量；旧代码/资产继续隔离。

本批采用：保留四阶段、每份绑定集一个源 InputActionAsset、每个绑定条目持久 ID＋代码名称、可选访问代码、默认组件＋已有 Controller 接入、编辑上下文按绑定集筛选。用户已批准按计划分步实施，各项是否交付以任务记录为准。

2026-10-19，IN-01 开发交付：

- 原 InputBindingAsset.cs、InputActionAdapter.cs 连同各自 meta 与目录 meta 移入 Runtime/Input/InputSystem；采集器代码内容未改。
- 绑定集新增 SourceAsset、生成开关/类名/命名空间/路径；条目新增持久 EntryId 与 CodeName，构造方式兼容现有调用。EnsureEntryIds/编辑器 OnValidate 仅补空标识与同集重复标识，改名/排序不主动重建身份。
- InputBindingCapabilities 提供 SupportedPhases、Supports、Errors、Warnings；按实际源资产、Action 类型、声明值布局、绑定路径、绑定级＋Action级注册交互类型分析。混合交互与部分 Hold 绑定单独提示；不启用 Action、不读设备、不计时。
- 配置能力分析支持仅 Held，但原采集器的仅 Held 接入与物理状态整改仍是 IN-04；当前路由下拉尚未联动，不把配置基座交付写成完整输入功能已完成。
- 未修改旧代码/资产、InputDefinition、现有路由及序列化条件；未编译、未运行测试。下一步 IN-02，独立输入编辑器。


2026-10-19，IN-02 开发交付：

- Editor/Input 新增 ActionInputEditorWindow、InputBindingAssetEditor、InputBindingValidation；未修改既有 Runtime 或旧资产。
- 左列表/右详情，支持新建/打开绑定集、新建/纳入定义、修改显示名/值类型/代码名、排序/移除；复用 SelectionPopup 搜索与 Map 分类选择普通/Hold Action。
- 选择实际导入的持久 InputActionReference，按 Action ID 去重并排除旧版隐藏兼容引用，不创建临时引用或自动配置长按。不兼容 Action 显示禁用原因，保留已有失效配置以便修正。
- 保存限定当前绑定集与本窗口编辑定义；允许草稿，Undo/Redo 刷新，移除/撤销登记保留定义文件，不覆盖已有创建路径；生成设置提示仅保存配置，代码生成留在 IN-06。
- 仅做直接差异、调用/字段与 UTF-8/meta 检查；未编译、运行测试、操作 Unity 界面。下一步 IN-03。


2026-10-19，IN-03 开发交付：

- 新增 InputEditorContext、InputRouteFieldDrawers，Action/RouteSet Inspector 接入上下文与重绘通知；原 RouteImplementationDrawer 两处高度/一处绘制委托给输入字段辅助器，非输入字段沿用原绘制。
- 仅识别现有 IntentCommandTrigger 的 RequiredInput/RequiredPhase，以及 InputHeldCondition/Vector2 输入条件对应字段，无新增运行时 Attribute、字段或类型迁移。
- 绑定集按当前资产在编辑器会话记忆，分析快照按绑定集复用。源配置修改/保存、Undo/Redo、项目变更与手动刷新使缓存失效；不使用全项目绑定并集或每次重绘资产扫描。
- 输入选择仅列当前集合（无效项禁用并带诊断）；阶段菜单只列受支持项。原引用/阶段即使失效仍保留显示，改变输入不自动改阶段。向量条件限制 Vector2。
- 只完成直接差异和编码/meta/调用检查；未编译、运行测试或操作 Inspector。下一步 IN-04。


2026-10-19，IN-04 开发交付：

- 新增 InputPhysicalState、IActionInputSource；现有 InputActionAdapter 分别发布物理更新/交互事件，支持仅普通、仅 Held 与两者共存。Hold 达到阈值只转发原生 HoldInteraction.performed，不合成计时事件。
- 每个来源克隆唯一源资产，以稳定 Action ID 查找；绑定覆盖、绑定筛选与设备限制继承到副本。副本内增加无交互的原生 Value 采样 Action，复用复合绑定/Processor。普通 Action 存在时由它的绑定提供物理状态，仅 Held 时使用 Hold 绑定；不会把不同键位自动合并。
- InputSignal 的 Canceled 不再隐式清零；物理采样单独到 InputState，不伪造路由事件。InputState.TryGet 返回 InputPhysicalState，新增 TryGetSignal；真实按下边沿记一次点击，启用/重新订阅的基线同步不制造点击。移除适配器的第二份 State，使用者持有唯一容器。
- 输入源独立启用/禁用/释放，禁用同步物理零状态而不伪造交互。MinimalInput/MinimalRoute 与 Ellen 试点消费者同步调整；Ellen 的 LostRawMove 使用物理释放边沿，平滑方向不参与物理判定。旧 Gameplay/旧资产与 ATEditor 不改。
- 只完成本次差异、直接调用、编码/换行与 meta 检查；未编译/测试/操作界面。真实 Input System 行为仍需 IN-08 验收。下一步 IN-05，当前尚无默认宿主自动接线、代码生成或磁盘样例迁移。


2026-10-19，IN-05 开发交付：

- 新增 ActionInputRuntime：自动连接原生来源与已有 Controller，按绑定集快照过滤输入/阶段，状态直接写入 Controller.Inputs。GetDefinition 按稳定条目 ID 查询，供下一步生成器使用；StateChanged/Submitted 供业务观察，不要求逐按键转发。
- Controller 仅补输入请求来源与定向撤销，原 SubmitInput 调用保持兼容。来源标记在即时裁决前随请求创建；关闭连接时从原窗口/裁决生命周期移除待执行输入请求，跳过正在执行的请求，不取消系统事件或直接动作请求。InputState.Remove 仅清除相关定义及点击历史；同一 Controller 的每个定义由一个输入源维护。
- 新增 ActionSystemPlayer，四个 Inspector 配置项：Director/默认动作/输入绑定集/驱动方式。Start 或重新启用后的首个 Update 装配自有 Controller 与输入连接，再启动默认动作；异常回收已装配对象。默认 UnityUpdate 与外部 Tick 互斥，外部 dt 不再乘表现倍率，不手动装配动画 Handler。
- 输入连接借用 Controller，不推进或销毁它；默认来源由连接启停/释放。外部 IActionInputSource 构造方式显式标注 ownsSource=false 时仅订阅/退订，不控制外部来源生命周期。禁用先退订，再关闭自有来源、清相关状态、撤销自己未执行的输入请求；重启同步基线，不伪造点击/Held。
- README 补默认组件配置及已有 Controller 的代码接入；旧代码/资产、ATEditor 与隔离样例本轮未修改。Ellen 的磁盘输入与专用适配仍在 IN-07；可选生成器在 IN-06。
- 本步仅检查直接差异/调用与 UTF-8、换行、meta；未编译、未运行测试或操作 UI。自动装配、原生输入及生命周期真实行为未验收。下一步 IN-06。


2026-10-19，IN-06 开发交付：

- 新增 Editor/Input/InputAccessCodeGenerator；沿用 InputBindingValidation 名称检查，补路径完整校验；窗口保存启用生成的绑定集后生成，另有手动重新生成、可复制代码预览和错误结果。预览在配置刷新时缓存，不逐重绘分析全部输入。
- 输出属性名来自 CodeName，通过稳定 EntryId 调用既有 ActionInputRuntime.GetDefinition；按 EntryId 排序固定生成顺序。改名不保留别名，排序/键位/Hold 参数/显示名变化不重写相同内容；不生成设备监听、不修改路由或用户调用。
- 无效配置仍保存草稿但停止生成；归属标记阻止覆盖手写或其他绑定集产物。InputBindingAsset 新增隐藏产物 GUID；改路径移动原文件及 meta，内容变化才同卷替换，保留原 UTF-8 BOM/换行。关闭生成保留旧文件；目标冲突明确提示，不删除冲突文件。
- README 已补配置步骤、调用示例和路径/改名规则。未创建正式生成输出，未编译/测试/操作界面；两次改名/排序及路径迁移的实际结果尚未验收，留 IN-08。旧代码/资产、ATEditor 和试点未改。
- IN-01—IN-06 开发交付；下一步 IN-07 隔离样例资产化与内置接线。


2026-10-19，IN-07 开发交付（首次原生引用准备尚未运行）：

- 包内 BuiltinInput 新增独立输入源、两份定义、绑定集草稿、两个动作/时间轴、默认 Player Prefab 与观察 HUD；空格普通＋Hold、Enter 仅 Hold。沿用既有路由资产/窗口格式，HUD 不接管 Controller 或输入逻辑。
- Ellen 输入源从旧原生配置提炼 9 个既有 Action，ID 保留，绑定采用迁移前试点键位。五项玩法映射进入独立绑定集，场景/Prefab 指向它；宿主使用 ActionInputRuntime，移除对应按键构建/逐项转发。只保留 RawMove/Move 业务别名与事件、平滑、死亡门控和 H/U/P/R 调试 Map。
- ActionInputRuntime 补可选 SubmissionFilter：过滤只阻止路由提交，继续记录物理/交互状态，满足死亡门控的真实消费者；无业务枚举/类型。其他运行时逻辑与旧系统不改。
- NativeInputSampleAssets / EllenPilotInputAssets 提供显式准备菜单，按稳定 ID 读取 Unity 实际导入引用，只填绑定集空字段。首次需在编译后执行 Tools/ActionSystem/示例/准备输入样例（含艾莲）；本轮未运行，绑定集仍待补齐 SourceAsset/Action 引用。没有手写或猜测原生子资产 fileID，没有宣称 Play Mode 已通过。
- 新旧输入、绑定条目与既有试点引用的直接数据/编码核对完成，旧原生源/meta/生成 wrapper 保持；未编译/测试/菜单/UI。IN-01—IN-07 开发交付；下一步 IN-08 指定验证先准备引用，再核对输入、路由、生命周期和生成输出，不切正式角色。


2026-10-19，IN-08 本次定向检查通过：

- 用户反馈样例运行正常；本轮新增隔离测试，未改生产代码。使用匹配 Unity / D3D11 / 禁用 Burst，未附加 -quit。
- 四项 Editor 检查通过：配置阶段能力；两次代码改名/排序稳定；重复生成与移动保留时间戳/GUID；无效名称/文件冲突不覆盖。原生组在一次 Play Mode 会话中执行五项检查，全部通过：短按/仅 Held、Tap 取消仍按住、启停与原资产隔离、过滤与请求归属。原生事件来自真实 Input System 虚拟键盘，并非自造 InputSignal。
- Test Runner 计数分别是 Editor 四项通过（复用上一轮 XML 中的这四项）与最终原生组 1 项通过/组内五项通过；详见 docs/实施证据/ActionSystemIN08/验证说明.md，不能把这些称为九个独立 Test Runner 用例。
- 测试夹具先修正 EditMode 输入域，再补测试动作 Execute 窗口；原生组最后通过，四项已通过的 Editor 检查未重复。无生产修复，临时资产清除、测试进程退出。
- IN-08 本次指定范围完成，输入建设支线收尾；生成文件独立编译、Editor Undo/重导入交互、完整角色跨场景、Player 和性能未在本轮验收。回到 T16 隔离玩法/过渡表现主线，正式替换仍另行确定。
