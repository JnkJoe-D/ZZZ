# 第十三批评估：剩余 Gameplay、配置一致性与波次状态机

日期：2026-10-14。本批收口此前待审阅的 Gameplay 源码，包括 AI NodeData、角色/音频配置、输入与移动契约、队伍站位、玩法等待器、波次管理和调试入口。未修改生产代码或资产；Unity 编译仍受 ENG-01 阻断，本批结论均来自代码、序列化资产和配表的静态交叉验证。

## 1. 核心结论

Gameplay 的主要结构已经在前十二批覆盖，本批剩余文件多数是薄契约和可序列化节点。AI NodeData 与 `BehaviorTreeTranslator` 的映射总体完整，队伍站位将候选位置与阻挡检测集中到独立服务，输入/移动接口也没有新出现的反向依赖。

本批确认四项新问题。波次状态机没有闭合异步失败、空波次和并发启动，能够让关卡永久停住；怪物配置的行为树动作收集只识别节点直接字段，无法识别列表中的动作引用；四个已绑定角色的 UI 配置都写入 Ellen 的强化特殊技 ID，当前相同能耗恰好掩盖了串线；Wait 节点的提示与实际开关语义冲突，会把文档声称的黑板模式变成零秒等待或断言。

## 2. 范围与证据边界

| 范围 | 核实结果 |
| --- | --- |
| AI NodeData | 22 个此前待审阅的 Composite、Decorator、Task 数据类型完成静态审阅，并与 Translator 分支和当前行为树资产交叉核对 |
| Config | 7 个角色、怪物和音频配置文件完成静态审阅；抽查全部 5 个 CharacterUIConfigAsset 和 4 个已绑定 RoleConfigAsset |
| Input/Movement/Team/Time | 10 个剩余接口、事件、站位服务和逻辑等待器完成静态审阅 |
| Wave/Debug/入口契约 | WaveManager、7 个 Debug 脚本、GameEvents、IBattleManager 和玩法 Camera 接口完成静态审阅 |
| 当前怪物行为树 | TyrfingInfested 的攻击序列含两个列表内 Action 引用；两者也被 ToAttack 路由集引用，因此当前内容仍可经 ActionRoot 路径被收集 |
| 当前 UI 数据 | 5 个 UI 配置的 `RoleID` 均为 0，由消费端回退 RoleConfig.ID；5 个 `EXSpecialAttackID` 均为 140240，四个已绑定角色中只有 Ellen 与该 ID 对应 |
| 运行验证 | 未执行；ENG-01 仍阻断 Unity 脚本编译和 Test Framework |

本批对所有剩余 Gameplay 文件完成静态阅读，但“静态审阅”不等于场景行为已通过。Debug 场景、物理站位、波次协程和玩法时钟仍需在恢复编译后进入 PlayMode 验证。

## 3. 新增发现

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-126 | P1 / 静态控制流确定 | WaveManager.cs:87-118、124-173 | `StartWaveFlow` 可重复启动；预加载只等 `IsCompleted`，不检查失败或取消；生成后直接读取 `Task.Result`。空波次、全部无效 Spawn、全部生成失败，或生成期间怪物已死亡时，结束生成后存活数为 0，却没有再次推进。异常还会让 `_isSpawning` 保持 true，波次永久停住 | 将流程建成显式阶段与单一运行代次，检查 Task 结果并用 finally 收束生成状态；每波生成完成后统一判断“成功且零存活则推进 / 失败则报告并终止”。验证重复 Start、空波、无效配置、预载异常、生成异常和生成期间死亡 |
| ENG-127 | P2 / 静态确定，当前资产被路由引用掩盖 | MonsterConfigAsset.cs:47-64；MonsterAttackSequenceData.cs:7-27；TyrfingInfested_BT.asset:166-169 | 行为树动作预加载通过反射只收集字段类型本身为 ActionConfigAsset 的直接字段，无法遍历 `List<MonsterAttackEntry>.action` 等嵌套容器。当前两条攻击动作恰好也在 ToAttack 路由集中，所以没有实际漏载；新增只由行为树持有的序列动作会静默缺席 | 让节点显式实现动作依赖枚举契约，或使用受控序列化遍历器递归收集支持的容器，避免无边界反射。添加一个仅由序列节点引用的动作，断言 `GetAllActionConfigs` 包含且预加载一次 |
| ENG-128 | P2 / 资产与配表交叉证实，当前数值掩盖 | CharacterUIConfigAsset.cs:18；UIConfig/Anbi、Ellen、QingYi、Unagi.asset:19；QingYi_Action_ExSpecial.asset:15；zzz_tbskill.json | 四个已绑定角色的 UI 配置均保存 Ellen 技能 ID 140240；青衣自己的强化特殊技为 141190/141200。当前三条技能能耗都为 40，界面阈值暂时相同；角色独立调参后，SkillKey 和 RoleStatus 会继续查询 Ellen 条目并显示错误能量条件 | UI 不再手抄业务技能 ID：从角色动作/路由的明确槽位或角色技能配置派生；若暂保留字段，编辑器保存和 CI 校验 ID 属于当前角色且可在 TbSkill 查询。把青衣成本改成不同测试值后 UI 必须使用青衣条目 |
| ENG-129 | P3 / 静态确定，当前资产未使用 WaitData | WaitData.cs:10-20；BehaviorTreeTranslator.cs:174-181；NPBehave/Task/Wait.cs:18-23、46-66 | Tooltip 声称 `seconds=-1` 表示从黑板读取，但 Translator 只看 `readFromBlackboard`。按提示只填 -1 会调用浮点构造，在开发环境触发断言，随后又退化为零秒等待；作者以为的动态等待不会发生 | 删除双重语义：选中黑板模式时只显示并校验 key，固定模式要求 seconds>=0；迁移旧资产时明确优先级。编辑器校验 -1/空 key，运行测试固定值与黑板值两种路径 |

ENG-126 是当前波次演示路径的关键正确性风险，应进入第一阶段。ENG-128 当前被相同的 40 点消耗掩盖，仍应在角色差异化调参前修复。ENG-127、129 尚未被当前内容直接触发，可与行为树制作工具的校验一起处理。

## 4. 保留项与非问题

- 当前 TyrfingInfested 行为树使用的 Service、Selector、Sequence、BBCheck、WaitUntilStopped、Approach、AttackSequence 和 CoolingStrafe 都有 Translator 分支；此前 ENG-72 所列未支持节点没有出现在该资产中。
- 行为树攻击序列的两个 Action 当前也位于 `TyrfingInfested_RoutesSet_ToAttack`，因此不能把 ENG-127 表述为当前怪物必然漏载。
- `CharacterUIConfigAsset.RoleID=0` 在 `SkillBtnModel` 中有明确回退到 `RoleConfigAsset.ID` 的逻辑，当前不是错误；重复的 `EXSpecialAttackID` 没有类似角色归属校验。
- `TeamPlacementService` 使用预设偏移并集中执行阻挡检查，未发现新的状态所有权问题。实际 Collider 尺寸和 LayerMask 是否适配场景仍需 PlayMode。
- `WaitForLogicSeconds` 当前唯一业务调用方是 WaveManager，正式测试入口确实每帧驱动 TimeManager；其隐藏驱动依赖应在统一生命周期中说明，本批不另列新缺陷。
- 五个仅定义而无调用的 GameEvents 暂时属于陈旧契约候选。最终目标架构应删除或标记预留，但静态无消费者本身不等于运行故障。
- Debug 脚本中三项挂接到手工测试场景；它们不属于 Test Framework 的自动回归能力，已由 ENG-108/119 覆盖，本批不重复计项。

## 5. 变化点与约束

波次管理直接决定 Demo 战斗片段能否结束，是求职演示的可见流程；它需要把成功、失败、取消、重启和空内容都定义为状态，而不是依赖死亡事件偶然推进。角色技能和 UI 会持续扩展，跨角色复制资产是高频制作动作，任何手抄 ID 都必须有归属校验。

行为树节点是编辑器生产接口。新增节点数据时不仅要有运行 Translator，还要说明它引用的 Action、VFX 或配置如何进入预加载和引用校验。通用反射可以减少样板代码，但不能仅覆盖直接字段后宣称“所有引用”。

## 6. 方案与取舍

波次最小方案是在现有协程内加入运行标记、Task 状态判断、try/finally 和生成结束后的统一推进判断。结构方案是用 `WaveRunResult` 与 CancellationToken 表达每阶段结果，并让外部关卡流程等待最终结果。当前只有单场景轻量波次，先实现最小闭环，同时保留清晰结果类型，避免引入完整关卡框架。

动作依赖收集可递归反射任意对象图，也可让节点实现 `IActionDependencyProvider`。无限递归反射容易扫描无关对象、遇到循环并产生编辑器成本；显式接口增加少量代码，却能让作者知道新增引用必须登记。建议对行为节点使用显式依赖接口，并由测试枚举所有节点类型验证。

UI 技能 ID 最稳妥的来源是角色配置中的语义槽位，例如 `EXSpecialAction`，由 Action.ID 查询配表。若同一角色存在两个强化特殊技，需要业务规则明确当前按钮显示哪一个成本，不能由 UI 任意选择一个整数。

## 7. 原则与模式评估

- 协程也是状态机。进入 `_isSpawning` 后必须在所有退出路径恢复，推进条件应在状态转换点统一判断。
- 完成与成功是两个不同结果；`Task.IsCompleted` 同时覆盖 RanToCompletion、Faulted 和 Canceled，不能作为成功信号。
- 预加载集合应来自资源依赖契约。字段形状变化不应静默改变依赖发现结果。
- 角色归属属于配置不变量。相同数值只能说明错误尚未显现，不能证明引用正确。
- 编辑器提示、序列化字段和运行解释必须一致；互相冲突的两个开关会把内容错误推迟到运行时。

## 8. Unity 专属验证

恢复编译后，WaveManager 需要 PlayMode 测试真实 Coroutine、GameObject Disable、TimeManager 驱动和 MonsterManager Task。至少构造空波、无效 SpawnPoint、预载失败、生成失败、生成期间死亡、重复启动和禁用后重启七个场景。

配置门禁适合 EditMode：遍历每个 RoleConfigAsset，校验 UIConfig 唯一归属、技能 ID 可查询且属于角色的 Action 集；遍历每个 MonsterConfigAsset，比较显式依赖收集与序列化节点内的 Action 引用。行为树 Wait 测试需要真实 NPBehave Clock，验证固定、随机浮动和黑板模式。

## 9. 整改顺序

1. 将 ENG-126 与初始化/失败传播批次一起修复，先保证 Demo 波次能够确定地成功结束或报告失败。
2. 将 ENG-128 纳入角色配置校验，先更正已绑定资产，再移除 UI 手抄业务 ID。
3. 在下一次行为树工具整改中同时处理 ENG-127、129 与既有 ENG-72～78，形成节点注册、依赖、运行和校验的一份闭合契约。
4. Debug 入口保留为人工演示辅助；关键行为转成少量自动 PlayMode 场景，不继续扩展散落的 Test MonoBehaviour。

## 10. 覆盖与剩余进度

本批将此前待审阅的 50 个 Gameplay 文件登记为静态审阅：AI 22、Config 7、Debug 7，以及 Input/Team/Movement/Time/Wave/Events/Camera/根契约共 14 个。累计新增 ENG-126～129，共 129 项工程发现。

当前 778 个源码文件中，394 个静态审阅、115 个局部/边界审阅、269 个待审阅，原始触达率为 65.4%。排除 Dependencies 与 Generate 后，448 个核心自研文件中 356 个静态审阅、48 个局部审阅、44 个待审阅，核心自研触达率为 90.2%。剩余核心文件已经集中到一个 Framework 网络辅助文件、一个 Presentation VFX 文件和 42 个 Editor 工具文件。

| 阶段 | 当前估算 | 剩余关键工作 |
| --- | ---: | --- |
| A 基线与范围 | 75% | 编译恢复后的测试发现、Player 与运行基线 |
| B Agent 规范 | 80% | 以真实新增动作/角色/UI 任务演练修订草案 |
| C 目录与架构 | 82% | ATEditor/NPBehave 深度边界和最终依赖迁移图 |
| D 基础框架 | 87% | 一个网络辅助类及重入/压力运行验证 |
| E 业务与独立模块 | 92% | 运行串联、波次/配置修复后的行为验证 |
| F 配置/资源/工具 | 65% | ATEditor/Workbench 剩余实现、42 个 Editor 文件和内容生产演练 |
| G 测试/性能/交付 | 25% | EditMode、PlayMode、PC 构建、Profiler 与长时间残留仍未执行 |
| H 综合方案 | 40% | 根因合并、目标架构、整改 Backlog、Demo 展示与验收矩阵 |

按完成条件综合估算，完整评估约完成 74%～78%，剩余约 22%～26%。下一批优先审查 42 个核心 Editor 文件和两个零散运行时文件，并继续抽查 ATEditor/NPBehave 的编辑器扩展边界；之后进入综合目标架构、问题合并、分批整改 Backlog 和 Demo 交付门禁。运行侧证据仍需先处理 ENG-01，在用户当前仅授权评估的范围内，本批没有修改该编译错误。
