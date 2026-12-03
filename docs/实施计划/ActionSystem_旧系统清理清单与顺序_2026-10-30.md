# 旧动作系统清理清单与执行顺序

日期：2026-10-30；更新：2026-10-31。状态：C01—C06开发、编译和F07静态校验均已收尾，保留既有内容缺项；未运行玩法测试。

## C05—C06执行收尾（2026-10-31）

用户已确认退役旧动作入口及对应旧测试，并授权自动编译＋静态校验、不运行玩法测试。C01—C06现已全部完成本批约定的开发与编译／静态校验。

C05归位保留测试／夹具、退役五个历史试点目录，Test_ATEditor只移除两个试点实例。C06将业务动作槽位和请求接口统一为ActionSystem类型，删除旧播放／Domain／指令／输入及映射双轨、旧默认装配、对应旧启动入口和旧专属工具／测试；保留实际共用的业务模块、ATEditor工作区／标签工具和序列化身份保护元数据。

最终Unity退出0，F07为PassedWithKnownContentIssues：102动作／49路由集／98时间轴、20配置对象、96可达动作，10处原有特效缺失继续记录。正式动作／路由／时间轴和ActionDemo未改，保留资产GUID不变。没有运行玩法测试、构建或性能验证，没有提交／推送。

完整净改动与退休路径见 `docs/实施证据/ActionRetirement/files.json`，验证见同目录 `summary.json`、`static-validation.json`、`20261031-07.log`。快照 `Library/ActionRetirement/20261031` 只用于按本批差异恢复。审查路线与业务README已在本批收尾后更新。

以下章节是此前的清点与分批记录；其中“待执行”“暂保留旧入口／迁移表”的语句以本节最终结果为准。

## 前批验证收尾（2026-10-31）

用户已保存共享系统配置。复跑源码编译与F07完成，Unity退出0，errors为空，状态为PassedWithKnownContentIssues；102动作／49路由集／98时间轴、20配置对象、96可达动作。10处既有特效引用缺失仍保留。未运行玩法测试或Player构建；C05—C06尚未执行。最新证据为 `docs/实施证据/ActionFormalValidation/20261031-configured-summary.json`；下方首次验证失败记录为历史。

## 首次验证（2026-10-31）

C01—C04已实际编译通过；F07最终未通过，仅剩输入编辑器未选择默认共享系统配置。`ProjectSettings/ActionSystemInput.asset` 不存在；正式运行时ActionSystemConfig与输入资产仍存在。应在输入配置窗口Settings选择正式ActionSystemConfig并保存后复跑。本轮不修改设置、运行玩法测试或执行C05—C06。

校验工具已纠正4份离线MigrationDescriptor被当作依赖根的误报。最终仍检查正式配置与场景的实际旧引用；没有删除描述资产，也没有忽略10处已知旧特效缺失。证据见 `docs/实施证据/ActionFormalValidation/20261031-summary.json`。

## 本批执行结果

- C01：ActionEventInfo 及 RouteEventType／ExecuteEvent 移至 Entity 下的业务共用文件，类型名、命名空间、枚举数值和声明内容保持。
- C02：FormalActionValidation 从当前正式目录和根动作读取数据；数量基线102／49／98及10处旧缺失位置独立保存于 Editor/Configuration/FormalValidationBaseline.json，不再读取历史报告或原试点资产。新增缺失仍报错；旧缺失明确列在结果中。报告输出改为 docs/实施证据/ActionFormalValidation，旧历史证据不覆盖。
- C03：FormalActionAssets 原文件／meta 归位为 FormalActionPaths，共享路径和目录辅助方法保留，原meta GUID保持；FormalSceneBuilder、NativeActionAssets 及其meta删除。F03工作台配置与两处正式测试的路径调用同步更新；F07校验菜单保留。
- C04：正式 Ellen／QingYi／TyrfingInfested 三份 MigrationMap.asset 及meta删除。保留兼容映射类型和隔离目录四份资产；未改动作、RouteSet、时间轴、Prefab、场景、原业务算法或第三方。
- 本批修改前逐文件副本：Library/ActionCleanupImplementation/20261030-C01-C04。只用于按本批差异恢复，不得覆盖其他未提交工作。开发文件清单见 docs/实施证据/ActionCleanupImplementation/development.json。

以下清点描述保留为执行前依据；涉及“正式三份迁移表”和已退役工具的现状以上述结果为准。

## 结论

ActionDemo 已使用新动作链，但“旧播放路径不用了”和“旧目录可以整个删除”是两回事。当前仍有共用声明、实体继承、历史制作工具和回归测试引用旧代码。建议先整理共用声明、让正式校验脱离迁移来源，再退役历史内容；不再扩建动作框架。

证据位于 `docs/实施证据/ActionCleanupInventory`：`inventory.json`、`资产直接引用.csv`、`源码词法引用.csv`。源码索引包含注释、字符串及同名符号，只用于找消费者，不能当作编译器解析结果；本清单中的关键链路另读实际代码确认。

## 1. 已核实的边界

- 当前 Build Settings 只有 `Assets/Scenes/ActionDemo.unity` 启用，另两项是禁用的历史登记。
- 本轮文本 GUID 闭包含361个路径，没有进入下表的旧代码／试点目录，也没有引用旧动作或迁移表。它不追踪脚本之间的类型依赖、Resources 动态寻址、反射或打包策略；不是 Unity GetDependencies 或 Player 构建结果。上批 Unity 资产 API 校验也确认正式场景不依赖旧动作／迁移表，结果见第七批证据。
- 以旧三个动作脚本 GUID 识别到155份旧动作资产；不等于155份都可删除，也不包含全部旧 RouteSet、Tag 或时间轴。
- 找到7份迁移表：正式目录3份无文本 GUID 引用；隔离目录4份仍被各自 Prefab 引用。正式3份仍被离线转换器按路径读取，不能只看零 GUID 引用便删除。
- 旧资源位于 Resources 的部分仍可能进入发布内容。正式场景无引用不等于发布包已剔除。

| 清点目录 | C#数 | 当前处理意见 |
| --- | ---: | --- |
| `Assets/GameClient/1_GamePlay/Action` | 40 | 暂不整目录删，先抽出共用声明和清理旧消费者 |
| `Assets/GameClient/1_GamePlay/Config/Action` | 5 | 旧资产、旧 Inspector／工作台及兼容字段仍引用 |
| `Assets/GameClient/1_GamePlay/Input` | 10 | 包含正式仍用的接口和输入总开关，不能整体删 |
| `Assets/GameClient/1_GamePlay/ATAdapters` | 19 | 包含正式仍使用的业务服务和资源桥，不能整体删 |
| `Assets/Test/ActionSystemEllenPilot` | 23 | 可退役候选，有 Test_ATEditor 和制作工具引用 |
| `Assets/Test/ActionSystemBusinessScene` | 8 | 不能直接删，内有最新原生验收和兼容测试 |
| `Assets/Test/ActionSystemPartyScene` | 7 | 可退役候选，被怪物试点和正式资产复制工具引用 |
| `Assets/Test/ActionSystemMonsterScene` | 6 | 可退役候选，仍是正式制作工具的复制来源 |
| `Assets/Test/ActionSystemZZZ` | 1 | 可退役候选，被 Test_ATEditor 引用 |

数量按 rg 默认可见文件统计，不评估 lilToon；没有用文件数量代替逐项删除判断。

## 2. 必须保留的共用内容

| 内容及当前声明位置 | 已确认消费者 | 处理 |
| --- | --- | --- |
| `ActionEventInfo`：`Action/ActionPlayer.cs:20` | 新 `MonsterActionAccess`、`IMonsterActionAccess`、怪物 FSM | 单独成文件，保持类型名、命名空间和回调语义；不复制一套新协议 |
| `RouteEventType`／`ExecuteEvent`：`Action/Route/ActionRoute.cs:9,62` | 新 PartyActionAccess、业务 EventRouteTarget、RouteEventBindings | 提取为业务事件声明，保持枚举数值和命名空间，不修改现有资产序列化身份 |
| `ActionRuntimeData`：`Entity/RuntimeData` | 新预警条件／提交、招架和队伍流程 | 保留实际业务状态，不因名字包含 Action 就删除 |
| `IInputProvider`、`InputManager`、`RoleInputConfig` | 新 ActionInputView／MovementInput；ActionDemoBootstrap 初始化及 UI 输入门控 | 保留；前者是业务只读视图，InputManager 是总开关，不是第二份 InputAction 采集器 |
| `ATAssetLoader` | ActionDemoBootstrap 注入总控 | 保留项目资源桥 |
| `ATHitHandler`、`ATAttackTargetResolver`、`ATPhysicsHandler`、`ATCrossFlashHandler` | 新 TimelineServices 显式装配 | 保留业务实现；不为了目录整洁再复制或重写 |
| `RoleEntity`／`MonsterEntity`、原受击基类、Movement／属性／队伍／AI | 新角色和怪物继承、重用 | 保留；清理旧装配钩子不等于重写原业务 |
| 新动作／RouteSet／时间轴、生成 InputAccess、正式工作台配置 | 当前正式运行与制作 | 保留 GUID；不在本批挪动或重制 |

尤其：新 `ActionRoleHitReactionComponent` 继承原 `RoleHitReactionComponent`；新怪物受击组件继承原 `MonsterHitReactionComponent`。直接删除原受击组件会导致编译失败。

## 3. 可退役内容及实际阻塞

### 正式三份迁移表

`Assets/Resources/Serializations/ScriptableObjects/ActionSystem/{Ellen,QingYi,TyrfingInfested}/MigrationMap.asset`。

可以在离线转换工具退役后删除资产及各自 meta，不影响当前 Native Prefab 播放。`NativeActionAssets.Convert()` 当前仍按这些路径加载；`FormalActionValidation.Validate()` 仍读取历史制作台账、加载原件并校验复制关系。须先把“当前正式内容是否有效”和“过去复制得是否正确”拆开，后者保留历史证据，不再作为正式校验入口。

### 历史隔离目录

明确引用链如下：

```text
Test_ATEditor.unity -> EllenPilot.prefab / ZZZActionIntegrationSample.prefab
BusinessSceneAssets -> EllenPilotTapCountCondition（旧复制数据转换）
PartyScene 的两份角色 Prefab -> BusinessSceneRole 脚本
PartySceneBuilder -> BusinessSceneAssets
MonsterScene.unity -> PartyScene 中的资产
FormalActionAssets -> PartyScene / MonsterScene 的来源路径
FormalSceneBuilder -> MonsterScene.unity
```

因此先退役来源复制工具，再处理试点交叉引用。`Assets/Scenes/Test_ATEditor.unity` 已有未提交修改，本轮只记录其引用；以后也不能为删试点而直接丢弃或替换该场景。

业务试点目录中至少先保留／迁出：

- `Editor/NativeActionAcceptanceTests.cs`：最新正式 Native 真实 PlayerLoop 验收。
- `Editor/ActionReactionAcceptanceTests.cs` 和 `Runtime/ReactionTestActor.cs`：上批7个兼容行为用例及夹具；是否结束兼容支持后再退休，不能误当制作脚本删掉。
- `BusinessSceneAcceptanceTests` 依赖旧隔离场景，选择保留整套历史回归或明确退休；不能留下必然找不到资产的测试。

### 旧控制器、输入和运动实现

旧 `ActionPlayer`／`ActionController`／Domain／路由、旧 `RoleInputAdapterModule`／`LocalPlayerInputProvider`、旧视听 Handler 及 ATServiceFactory，当前仍服务旧实体默认装配、旧场景、调试脚本或旧测试；当前不是无消费者文件。

`CharacterEntity.cs:60,137` 仍创建旧 ATMotionWindowHandler，虽然正式新 TimelineServices 选择内置运动。这属于可进一步撤除的旧装配开销，必须和旧入口支持范围一起处理。Movement 中旧视觉接口、RolePresentation 旧视觉组件也仍为旧入口保留，不能只删除实现而留下接口调用。

## 4. 下一批建议顺序

建议下一批只完成 C01—C04，先减少混杂和后续删除阻塞；C05—C06 属于结束旧入口支持的后续批次。

| 任务 | 具体交付 | 不带入的改动 |
| --- | --- | --- |
| C01 共用声明归位 | 将 ActionEventInfo、两个业务事件枚举移到业务共用文件；保持命名空间／枚举值／类型身份，核对引用与差异 | 不重写回调协议、不更名序列化类型 |
| C02 正式校验独立 | 当前校验从正式配置、Prefab、根动作与依赖闭包出发；保留数量／缺失类型／引用／输入接线检查，解除对旧源资产与复制台账的执行依赖 | 历史报告不删除，不以清理为由忽略原有内容缺项 |
| C03 离线制作入口退役 | 退出 F02／旧 F06 复制制作及 NR Convert 的日常入口；保留仍在用的 F03 工作台配置与正式校验。移除依赖之前先把共用常量和辅助方法移入保留的业务 Editor 文件 | 不删原动作、原场景或历史试点；不把失效菜单留在工具栏 |
| C04 正式映射资产清理 | 退役上述读取入口后删除正式3份 MigrationMap 及对应 meta，保持正式 Native 校验；整理本批说明 | 暂保留映射类型和隔离4份资产，因兼容链和用例仍使用；不删除新动作资产 |
| C05 历史试点退役（后批） | 先归位保留测试、处理 Test_ATEditor 的试点引用、移除历史复制工具，再逐目录删除已确认试点及 meta | 不删 Dependencies/ActionSystem 的可复用样例；不重写旧业务系统 |
| C06 旧入口与兼容分支退出（后批） | 明确停止维护哪些旧场景和测试后，清理旧默认装配／旧控制器／兼容字段／旧 Inspector 工作台，最终删除无消费者的旧 SO 与适配实现 | 不删除仍共用的属性、受击管线、移动、AI、队伍、输入门控及业务 Handler |

这批不引入新架构层、不重写可用功能。保留旧入口和彻底删除旧实现不能同时成立，C06 需要明确退休范围；不能把大量兼容消费者暗中删掉来换取“零引用”。

## 5. 执行与验证范围

- 清点阶段未改代码；本次 C01—C04 已开发。新版校验器尚未执行，编译和运行验收仍待单独安排。
- 后续开发默认检查本次差异；编译、资产 API 校验和定向测试按该批实际授权执行，不沿用上一批已完成任务的无限授权。
- 删除或移动已确认资产时带 meta，保持保留资产 GUID。脚本文件内拆声明保持类型身份；不批量移动命名空间。
- C01—C04 的验证目标：编译无重复／缺失声明；正式校验不再需要旧源目录或迁移表；正式场景和配置无新增缺失引用。若授权运行，只复用与本次影响相关的现有正式用例，不另建完整测试体系。
- Player 构建／资源包依赖、性能和跨项目导出仍独立待办；不把本轮静态清点当作完成证明。
