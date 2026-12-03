# ActionSystem 正式业务扩展：第一批子计划

日期：2026-10-20。状态：BE01—BE04 第一批扩展代码开发交付；未编译／测试，正式角色未切换。承接《ActionSystem_总控与Player闭环_2026-10-19》第 6 节的迁移边界。

本计划只处理第一批正式扩展：业务服务接入、共享输入与移动派生、路由条件、提交操作和业务事件。后续时间轴业务 Handler、正式角色切换和旧代码清理分别安排，不能以“继续”自动跨阶段执行。

## 1．目标与交付结果

把现有 `Assets/GameClient/1_GamePlay/ActionSystemIntegration` 整理为正式项目接入层，让新 ActionSystem 可以使用原业务的配表、角色属性和状态，不依赖 Ellen 试点的临时替身。

本批结束后应得到：

- 可由现有实体提供的实例服务，不额外拖 Skills／HitEffects／Buffs 文件。
- 项目共用的输入、事件配置和生成访问代码；角色实例不重复绑定 Move、LostMove 等。
- 保持旧配置能力的正式条件、费用提交与事件执行目标，不把它们压缩成少数简化分支。
- 清楚的接入说明与后续旧接点清单。本批交付扩展代码，不改变现有角色当前使用的动作系统。

## 2．已核对的代码基础与缺口

以下为规划时核对的源码基线，保留当时的文件名；BE01 更名后的实际路径与交付结果见文末。不把历史报告视为已经实现的功能。

| 现有位置 | 已有能力 | 本批处理方式 |
|---|---|---|
| `ActionSystemIntegration/ZZZActionServices.cs` | 正式构造入口已读 `ConfigManager.Instance.Tables.TbSkill`，借用实体的 `IAttributeResolver` 和 `EntityDataModule`；另有隔离注入构造入口 | 沿用并补齐需要的服务，不再建立读表服务或属性容器 |
| `ZZZSkillCostOperation.cs` | 按实际目标动作 ID 查询技能表，检查／扣费分离；纯事件路由不扣动作技能费用 | 保留现有实现，核对旧规则及各字段，不重写费用系统 |
| `ZZZRouteConditions.cs`、`Conditions/*.cs` | 已有目标、极限视界、招架强度、输入状态、输入向量与条件组等扩展 | 补缺项，保留已序列化类型、字段和编辑器分类 |
| `ZZZEventRouteTarget.cs`、`ZZZRouteEventReceiver.cs` | 业务执行事件仍使用 `ExecuteEvent` 枚举，可接现有 EventCenter；时间轴控制事件可指向新 Director | 继续复用，明确输入事件、路由触发事件和执行目标事件的不同职责 |
| `Input/LocalPlayerInputProvider.cs`、`Input/Commands/CharacterInputEventAdapter.cs` | 旧移动平滑、残留、停步事件和输入指令映射 | 参考实际算法迁出必要部分；正式扩展读取新系统输入，不再采集原生 InputAction |
| `Action/Route/Condition/ExtraCondition/TransitionConditions.cs` | 旧条件类别较完整；`CombatWarningCondition.CheckRole` 实际会写入匹配预警 | 条件不能原样带入写状态副作用；预警匹配按胜出提交语义处理 |
| `Entity/RuntimeData/ActionRuntimeData.cs` | 预警信息可复用；`NextActionToCast` 使用旧动作资产类型 | 不把新动作塞进旧类型字段；新播放状态以新会话为准 |

试点 `EllenPilotMovementInput` 可参考接入方式，但其宿主、战斗假人、独立表文件和调试装配不进入正式扩展。

## 3．确定的变化点

- 输入配置会增删、改名、换绑定；扩展通过生成入口读取，并在连接更换时重新检查依赖。
- 角色动作、费用和业务路由会持续制作；沿用现有配表与状态模块。
- 角色实例各自拥有移动派生状态；输入与事件的定义、项目映射共享。
- 其他项目只复用 ActionSystem／ATEditor，不需要携带本项目的 ZZZ 扩展。

## 4．范围与约束

**本批可修改**：现有 `ActionSystemIntegration` 内必要源码和说明；新增正式共享配置、生成访问代码；后续测试阶段新增隔离用例。

**本批保持现状**：旧角色装配、原输入提供器、属性／Buff／战斗／队伍实现、原角色及动作资产、旧 ATServiceFactory。参考旧代码时复制所需逻辑到扩展，优先直接调用原有服务。

- ActionSystem 和 ATEditor 不引入 ZZZ 类型。若实施中发现通用接口确实不足，先列出具体缺口和最小变更，不借扩展开发重构核心。
- 所有源文件 UTF-8，保留原 GUID、SerializeReference 类型兼容和已有未提交修改。现有带 ZZZ 前缀的扩展按对应任务更名，保留行为与序列化兼容，不混入无关重构。
- 不强制引入 asmdef、UPM 包、DI 容器或全新服务接口；“替换包”在本阶段指集中组织的项目接入代码。
- 百分比费用等既有未定义策略、时间域规则和预警行为差异，不在迁移中自行补充新玩法。

### 正式命名约定（用户补充）

- 正式业务源码文件、类型及生成访问类不加 `ZZZ` 前缀，按职责命名；项目归属由 `ActionSystemIntegration` 目录与命名空间表达。
- 第 2 节仍列当前真实文件名，用于追溯来源。正式目标：`ZZZActionServices → ActionServices`、`ZZZSkillCostOperation → SkillCostOperation`、`ZZZRouteEventReceiver → RouteEventReceiver`、`ZZZEventRouteTarget → EventRouteTarget`；输入访问和移动派生分别使用 `InputAccess`、`MovementInput`。
- 条件类同样按职责命名，例如 `ZZZBulletTimeCondition → BulletTimeCondition`。更名在对应 BE 任务实施，不在规划阶段改源码；检查调用方与 SerializeReference，按需使用 MovedFrom 等兼容手段，保留脚本 meta／GUID。
- 与通用库或旧业务存在同名类型时，使用明确的命名空间／别名，避免再次误解析到旧 ActionController；不为避开命名空间问题增加项目名前缀。

## 5．方案选择

| 方案 | 收益 | 代价与判断 |
|---|---|---|
| 直接将 Ellen 试点脚本改名用于正式角色 | 搬运快 | 会把独立表、临时状态和测试装配带进正式业务，不采用 |
| 在既有集成层补齐扩展，接回原业务服务 | 保留稳定业务能力，改动边界明确 | 需要处理旧动作类型与新会话的交接；采用 |
| 重建角色／属性／Buff／战斗框架 | 可以重新设计全部接口 | 超出需求、增加迁移量，不采用 |

## 6．架构、类职责与数据链路

```mermaid
flowchart TD
    App[原业务启动与角色装配：后续接入] --> Integration[ZZZ ActionSystemIntegration]
    Integration --> AS[独立 ActionSystem]
    AS --> AT[ATEditor 与默认播放能力]
    Integration --> Existing[原 ConfigManager / Entity / 属性 / Buff / 战斗 / 队伍]
    Config[项目共享输入与事件配置] --> Generated[生成的 InputAccess]
    Generated --> InputExt[项目输入派生与事件映射]
    InputExt --> Integration
```

上图表示职责和依赖方向；启动／角色装配是后续调用方，不要求业务其他模块统一改依赖集成层。原服务无需反向引用 ActionSystem 才能被扩展使用。

| 实现 | 处理方式与职责 |
|---|---|
| `ActionServices` | 沿用。提供原实体、属性、运行数据、表查询与本批确有消费者的扩展实例；借用服务，不负责启动／销毁原业务模块 |
| `InputAccess` | 拟定生成类名。来自正式共享输入配置，访问输入与项目事件；不手写 Attack／Evade 等成员，不访问原生资产 |
| `MovementInput` | 拟定新增类名。实例化后连接 Player 输入，派生原始／平滑／残留向量并产生停步事件；复用旧算法和参数 |
| `Conditions` 下的正式扩展 | 在现有类型上补缺。可配置的输入条件继续支持定义选择器；固定项目语义可使用生成入口，不能为每个角色重复绑定 |
| `SkillCostOperation` | 沿用。费用规则从表读取，CanCommit 只检查，胜出后 Commit 一次 |
| 预警匹配提交操作 | 按旧实际消费者补充，拟名 `CombatWarningOperation`。一次配置筛选要求，检查只读，胜出后写入实际使用的预警上下文；不在条件评估时写实体状态 |
| `EventRouteTarget`／`RouteEventReceiver` | 沿用。把新路由结果连接回原领域事件消费者，不重写切人／招架系统 |

本批只在实际需要时增加上表的新类，不为每个业务能力机械建立接口或转发层。

输入链路：

```text
Host 唯一输入来源 → Player.InputRuntime / InputState
    → 生成访问入口 → MovementInput 的实例向量
    → 停步事件 → 新系统事件触发路由
```

路由链路：

```text
输入或业务事件 → 新系统路由裁决
    → 正式条件只读查询原业务状态
    → 胜出路由提交费用／必要状态操作
    → 动作与执行事件按配置顺序执行
```

三个配置概念必须分清：

- 输入触发源来自系统的输入配置与阶段能力，不由业务再写一套按键转发。
- 作为触发源的业务事件使用 EventDefinition；旧 `RouteEventType` 如需兼容，仅在项目层做映射。
- 执行目标中的 `ExecuteEvent` 是另一组业务操作；保留现有多态事件目标和可调整顺序，不和触发事件混为一张枚举表。

## 7．取舍与语义保护

- 为继续使用原业务服务，接受项目扩展依赖具体实体和配表；这些依赖不会进入通用库。
- 为保留原配置能力，优先复制旧条件／操作并替换依赖；接受少量项目适配代码，不重写其他业务模块。
- 为保证失败配置不影响其他能力，接受连接时依赖检查；禁止在每帧反射、扫描资产或重新查找输入映射。
- 物理 IsPressed 与长按 Held 分开；平滑向量不决定物理状态。需要角色、残留向量或目标等业务信息的条件使用完整路由上下文，不强塞进只有输入状态的 IInputCondition。
- 旧条件的空 OnCommit 不产生新操作；真正有写入的部分才迁入提交阶段。未胜出路由不得扣费或写预警匹配结果。

## 8．Unity 生命周期与所有权

- 配置表、属性与运行状态由原模块初始化后，才创建业务服务。扩展不偷偷创建第二份实体／Buff／表容器。
- 共享输入和定义由 Host／配置持有；移动派生状态和订阅按 Player 实例持有，连接更换／关闭时解除并清理。
- 缺少输入依赖只禁用对应输入派生扩展；旧连接失效不能被静默复用。
- Director 仍由 Player 装配；业务扩展只在需要时间轴消息时取得已经装配的上下文，不要求使用者手动创建 Director 或默认动画服务。
- 不增加第二条 Tick 链。正式接入实体时钟属于后续装配任务，本批不修改 CharacterEntity 的推进逻辑。

## 9．分步任务与停止点

任务编号使用 BE，避免与已完成的闭环 T01—T08 混淆。每次只执行一个明确授权的任务；开发完成后停下，不自动编译、测试或独立 Review。

| 任务 | 具体改动与交付 | 停止点 | 当前状态 |
|---|---|---|---|
| **BE01：正式业务服务接入** | 将现有 ZZZActionServices 按命名约定更名为 ActionServices，核对并完善正式实体入口和隔离入口；明确表、属性、数据及事件服务的借用关系；需要新播放状态时使用新会话，不沿用旧动作类型缓存。更新集成层说明中已过期的手动创建 Controller／Director 示例 | 正式服务可由原实体与现有服务构造；不改 RoleEntity，不启动旧角色切换 | 开发交付，未编译／测试 |
| **BE02：共享输入与移动派生** | 新增正式项目输入／事件配置和生成访问类；按旧实际输入表核对必需条目，使用新 GUID，不覆盖旧或试点配置。整理 MovementInput，连接生成入口，保留平滑／残留／停步语义。共享关系配置一次，实例状态独立 | 扩展无需逐角色拖 Move／LostMove；缺依赖有提示并跳过自身。此时不接旧 RoleInputAdapterModule | 开发交付，未编译／测试 |
| **BE03：正式路由条件补齐** | 对照旧 KeyInputCondition 和 TransitionConditions，补齐实际使用的移动、时间、前置动作、目标距离、切出状态、预警、极限视界、招架等条件；保留原编辑器分组和组合能力。记录每个条件复用、适配或不需要迁移的原因，不搬入评估副作用 | 条件通过现有服务／新上下文读数据；不为样例重新写角色状态，不改原路由资产 | 开发交付，未编译／测试 |
| **BE04：提交操作与业务事件** | 核对技能表校验／费用、旧有真实提交副作用、预警匹配与事件目标；复用 SkillCostOperation、EventRouteTarget、RouteEventReceiver。必要时新增预警提交操作，保证动作／事件列表与纯事件路由语义 | 本批扩展代码齐备；明确尚待 Handler／实体消费者接入的功能，不把事件发出当作完整切人／招架已接通 | 开发交付，未编译／测试 |

**BE01—BE04 第一批扩展代码已开发交付，未完成运行验收。** 后续测试另行指定；下一批先列时间轴业务 Handler 接入任务，再逐步迁移必要消费者和正式资产。

后续已形成 [时间轴业务 Handler 接入计划（2026-10-21）](ActionSystem_时间轴业务Handler接入_2026-10-21.md)：HB01—HB06 约定范围开发交付，实际编译及旧业务场景副本定向验证已通过，非全量验收；新攻击者受击映射及正式实体／队伍接入仍另列下一批。

建议目录归属（保留已有序列化类型位置；只为确有新增内容建立子目录）：

```text
Assets/GameClient/1_GamePlay/ActionSystemIntegration/
  ActionServices.cs                    由现有 ZZZActionServices 更名并完善
  SkillCostOperation.cs                由现有 ZZZSkillCostOperation 更名并完善
  RouteEventReceiver.cs                由现有 ZZZRouteEventReceiver 更名并完善
  EventRouteTarget.cs                  由现有 ZZZEventRouteTarget 更名并完善
  Conditions/                         补齐条件，不强制移动已有类型
  Input/                              项目移动派生／必要的事件映射
  Configuration/                      正式共享配置，非每角色配置
  Generated/                          输入编辑器生成代码
```

## 10．独立验证与后续迁移门槛

测试单列，在用户要求测试后执行；优先覆盖本批实际变化，不重复已通过的通用缓存用例。

| 验证范围 | 验收重点 |
|---|---|
| BE01／BE04 | 使用正式表查询入口；原属性实例收到一次费用变更；纯事件路由不扣动作费用；被拒绝／未胜出路由不写状态 |
| BE02 | 两个实例共享定义、向量独立；输入切换和关闭无残留；改名／删除依赖的兼容与不可用提示；不新增原生输入采集 |
| BE03 | 旧、新条件对代表输入与状态得到预期一致结果；有意差异明确记录，重点覆盖时间域、预警写入与角色专属行为 |
| 配置与 Editor | 条件分类、字段及组合配置保留；原资产不变；新增配置引用和生成代码有效 |

本批不自动创建依赖真实初始化全局服务的重型测试场景。需要真实配置／实体行为的场景，另行使用隔离入口并明确环境要求；不为了测试方便再复制一套业务逻辑。

### 下一批明确保留的任务

1. **时间轴业务 Handler**：逐个核对原 ATAdapters。默认动画／VFX／音频继续使用内置实现；需要项目池、混音或表现约定时只保留必要覆盖。移动／物理／Buff／命中／预警／招架／相机／生成物等按实际耦合复用或复制适配，不统一重写。
2. **业务消费者接入**：当前 CharacterEntity／RoleEntity 仍创建并推进旧 ActionController；TeamManager 仍有旧 ActionPlayer 状态判断；ATParryWindowHandler 等仍向旧入口发指令。这些属于必要动作交接修改，后续逐个处理，不重建实体、队伍或战斗规则。
3. **资产与正式角色切换**：旧 CharacterConfigAsset.ActionRoot、受击和支援配置仍引用旧动作类型，需要独立的引用迁移方案，保留旧资产和 GUID。扩展代码完成不等于这些资产已迁好。
4. **接管后停用旧动作入口**：只停用被接管角色的重复输入转发、预加载、播放和 Tick；未迁移角色继续原链路。实际不再有消费者后再安排旧代码清理。

正式切换前，应给出“旧接点 → 新调用 → 继续复用的业务服务 → 资产影响”的清单，再分步执行。本轮仅提交本子计划。

## BE01 交付记录（2026-10-20）

- `ZZZActionServices.cs → ActionServices.cs`，同一 meta／GUID；正式构造入口复用原实体 AttributeResolver／DataModule 和 ConfigManager 技能查询，必要服务未就绪时明确拒绝。显式注入入口保留，校验所需参数，不访问全局配置／队伍，不初始化或释放原业务模块。
- 必要的事件服务接入同步完成：`ZZZRouteEventReceiver.cs → RouteEventReceiver.cs`，同一 meta／GUID。新增 ForPlayer 延迟读取 Player 自动装配的 Director，保留原独立宿主的直接 Director 构造入口；领域事件分发规则未更改，其余 BE04 行为仍未实施。
- 同步更新费用操作、条件、事件目标和两个隔离样例中的直接类型引用；Ellen 试点事件接收改走 ForPlayer。未更名其余序列化扩展类，未改动作、时间轴、场景、正式实体或其他业务模块。
- 集成层 README 已替换过期的手动创建 Controller／Director 示例，明确根动作类型、外部 Tick、服务借用／重建责任，以及新会话作为播放状态来源。没有添加第二套播放状态或通用注册容器。
- 仅检查直接差异、类型消费者、UTF-8／换行及 meta 保留；未编译、测试或操作 Unity，不把之前 T08 的通过结果套用到本轮改动。修改前直接消费者快照位于 Temp/ActionSystemBE01/before（非持久 Git 检查点）。

BE01 停止于服务层开发交付，下一步为 BE02，共享输入与移动派生。正式角色切换仍未执行。

### BE04 必须处理：事件接收器集中判断问题（用户同意暂缓）

- 定位：`ActionSystemIntegration/RouteEventReceiver.cs` 的 CanReceive／Receive。当前仍集中识别 ExecuteEvent，并以 RoleEntity 类型判断可处理范围；BE01 只完成服务接入，未解决这一设计问题。
- 整改目标：接收器按已注册的业务处理能力查找与调用；可用性判断与实际执行归属同一处理能力。时间轴控制、切人、招架等能力由项目装配点接入，不在接收器中继续追加枚举分支或角色类型判断，也不只把同一串判断换个文件存放。
- 现有 ExecuteEvent 资产标识的兼容策略在 BE04 明确；不在本轮更改枚举、序列化目标或资产。新业务仍可利用多态执行目标扩展，避免中央接收器持续膨胀。
- 实施顺序：用户同意先标记，继续 BE02、BE03，BE04 处理提交／业务事件时一并整改。BE04 完成时必须说明此项已处理或仍然遗留，不能只因现有行为能运行而遗漏。
- 本轮仅更新记录，无源码修改。

## BE02 交付记录（2026-10-20）

- 新增 Configuration/ActionSystemConfig 与 PlayerInputBindings 配置目录。复制旧 GamePlay map 的 13 个 Action／33 条绑定，制作 9 个输入定义、10 个共享触发事件、生成的 InputAccess；所有新增资产使用新 GUID，不覆盖旧或试点数据，不更改项目默认输入设置。
- 原生普通／独立 Held 映射按旧实际配置保留；UI／City 占位 map 不带入动作配置。官方 InputActionReference 作为绑定集子资产，按源资产＋Action GUID 解析；没有依赖猜测的各 Action 导入 fileID。
- 新增 MovementInput 项目扩展，借用 Player 输入并自动重连；复用旧松手衰减／残留算法与 RoleInputConfig 参数。原始状态、平滑、残留各自独立；不采集原生输入、不新增自动 Update，也不实现旧输入命令转发。
- ActionServices 可选借用 MovementInput，并通过 GetService 查询供 BE03 使用；宿主负责 Tick／Dispose，不新增角色输入资产引用字段。
- 必要的最小核心接口补充：ActionInputRuntime.EnabledChanged。原 API 只通知连接更换，无法让扩展及时观察响应开关；新增通知用于立即清理派生状态、恢复基线，不改变原路由裁决或共享来源所有权。
- 本轮仅直接差异／配置映射／引用与编码检查；未编译、未测试、未运行 Unity 导入或行为验收。未改旧角色、原输入实现、试点、动作／时间轴资产或其他业务模块。下一任务 BE03；BE04 的事件接收器集中判断整改仍保留。

## BE03 开发交付（2026-10-20）

- 新增 Conditions/MovementConditions、TimeConditions；参照旧条件复制字段和判断，补齐原始／阻尼／丢失移动、向量范围、掉头、差值、短移动、动作经过时间和两种窗口点击统计。派生条件用完整路由上下文，物理条件仍是 IInputCondition；搜索与分类沿用现有 Editor，不新增另一套面板。
- ZZZRouteConditions 同 GUID 移为 Conditions/EntityConditions；三个前缀类型改为 BulletTimeCondition／HasTargetCondition／ParryWeightCondition 并加 MovedFrom；补目标距离、切出等待、只读预警、怪物失衡。原状态用索引器读取，不触发 EntityDataModule.Get 的自动创建。
- 唯一额外核心补充是 ActionSession 的成功起播缩放／真实时间戳，由 Controller.Started 设置；保持旧短移动的缩放时间，点击统计与新输入真实时间对齐。未改 Tick、路由裁决或 ATEditor。
- MovementInput 新增响应状态查询；输入关闭／缺依赖不被当作停步。InputHeldCondition 对“未按下”也要求实际采样，避免缺失输入被误当作松开。
- README 已逐项登记旧条件对应、重复条件合并、无操作字段／提交不搬入、时间域差异、类型迁移及原预警服务仍有的旧播放接点。没有修改原条件、动作／RouteSet、正式角色或试点。
- 仅直接差异、消费者和编码／meta 核对；未编译、测试、执行 Unity 导入或独立 Review。更名条件的实际反序列化及行为对比留待测试阶段。

下一任务 BE04：费用提交与业务事件，含用户明确要求的 RouteEventReceiver 集中枚举／类型判断整改和预警胜出提交。BE03 的只读预警条件不代替 BE04 的状态提交，不自动切换正式角色。

## BE04 开发交付（2026-10-20）

- SkillCostOperation、EventRouteTarget 去掉前缀，同 GUID／字段，添加 MovedFrom 兼容原类型。核对原 DefaultSkillCostHandler 与新 RouteExecutor 后保留现有实际目标动作查表、表条件比较、固定费用正扣负回、纯事件无费用语义；非零百分比类型仍按既有策略拒绝，未擅自改变结算规则。
- 新增 CombatWarningOperation，嵌入一次预警要求，自带只读检查；胜出后重新匹配，写已注册 ActionRuntimeData.MatchedWarningMarker。复用 BE03 条件算法，不在共享对象缓存候选，不创建第二份状态。
- 完成接收器整改：RouteEventReceiver 只按注册项检查／调用，不再保留角色、具体事件分支或白名单。新增 RouteEventBindings 装配时间轴与角色事件回调，每个绑定同时持有可用性／执行；明确角色类型只在兼容组合入口选择，不在分发阶段猜测。可单独装配或替换注册，不是把白名单判断移到其他接收器。
- ExecuteEvent 暂保留为旧资产与原领域消费者协议；新业务执行目标可直接扩展多态 RouteExecutionTarget，无需扩大旧枚举。保留现有样例构造／ForPlayer 入口，不要求更改旧／试点资产或手动挂 Director。
- 集成 README 已更新制作方式、提交先后与资源／状态借用边界。只检查直接差异、消费者、编码和 meta；未编译／测试／操作 Unity，类型迁移实际反序列化未验收。未改通用库、原业务模块、旧动作、试点或正式角色。

本批 BE01—BE04 的开发范围完成；后续定向编译／测试单列阶段。下一批先规划原 ATAdapters 的 Handler 迁接，再逐项处理实体／队伍消费者及资产迁移，默认动画／VFX／音频继续走内置能力。不要把事件已发布或扩展已写完当作正式角色已接管。
