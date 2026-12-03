# 第一批评估：项目基线、Agent 规范与架构入口

日期：2026-10-13。项目定位：PC 个人求职 Demo，以《绝区零》为玩法参考，编辑器体现团队内容制作效率。

## 1. 核心诉求与初步结论

项目已经具有较多可保留的工程基础：玩法/表现目录分离、类型化事件、独立动作路由、命中管线、实体运行状态、分层时钟、配置工作台及行为测试。当前最需要解决的是工程契约与执行结果不一致，而不是立即增加更多框架。

第一批覆盖：阶段 A 的静态盘点和编译尝试、阶段 B 的全部现存规范材料、阶段 C 的架构入口，以及阶段 D/F 的关键基础设施抽查。运行基线未能建立：Unity 实际编译遇到源码错误，测试未开始。完整业务、编辑器、资产引用与性能审查尚未完成，不能把本报告当作全项目审查完成证明。

未修改既有代码、配置、Prefab、场景或规则文件。Unity 验证会更新忽略目录内的导入/编译缓存。本轮持久交付均在 docs/评估/2026-10-13。

## 2. 可追溯基线

| 项目 | 核实结果 |
| --- | --- |
| HEAD | `38773b48c24cca981559cf487e7ef15a54c2a65a` |
| 审查对象 | 当前工作树；不等同于该提交本身 |
| 原有已追踪变更 | 94 个修改文件、8 个删除文件；另有大量未追踪内容 |
| Unity | 2022.3.44f1c1，匹配编辑器位于 D:/Unity/2022.3.44f1c1/Editor/Unity.exe |
| 核心包 | 锁文件确认 YooAsset 2.3.17、URP 14.0.11、Input System 1.7.0、Cinemachine 2.10.6、Test Framework 1.1.33；两个 Git 包有具体 hash |
| 源码台账 | 778 个 C# 文件：GameClient 711、Assets/Editor 67 |
| GameClient 构成 | Framework 55、GamePlay 244、Presentation 58、App 2、Dependencies 286、Generate 44、Tests 21 |
| 测试盘点 | GameClient/Tests 有 21 个源码文件；指定测试目录检索到 135 行测试特性，不等于实际发现/执行的用例数，也不包含全部 ATEditor 内部测试 |
| PlayMode | Assets/Test/PlayMode/Tests 有 asmdef，未找到该路径下 C# 测试源码 |
| 程序集 | GameClient 无 asmdef/asmref，业务主要进入默认程序集；插件和其他测试目录有自己的定义 |
| 场景 | Assets/Scenes 有 13 个场景；Build Settings 两个登记项均禁用且对应文件不存在，Test_Player 未登记 |
| 资产基础盘点 | rg 可见 Assets 文件 3020、meta 3502；未找到文件缺 meta、孤立 meta 或重复 GUID。目录 meta 包含在 meta 数量内 |
| Play Mode 配置 | Enter Play Mode Options 未启用，当前不能把禁用 Domain Reload 的风险当成已发生问题 |

盘点遵循 rg 默认忽略规则，未覆盖被忽略的缓存/外部资源。meta 检查仅证明基础结构一致，不证明 Prefab/场景/动画/SO 的全部引用有效。

证据文件：`代码覆盖台账.csv`、`evidence/worktree-status.txt`、`evidence/asset-meta-inventory.json`、`evidence/duplicate-guids.json`。

### 实际验证结果

1. Unity 批处理 EditMode 验证：首次沙箱启动未生成结果，获准后在沙箱外运行。日志起初出现许可令牌错误，随后继续导入和编译，最终因 `TransitionConditions.cs:306-309` 的 CS1022 退出。
2. 文件末尾实际为 `}           }` 加三个多余右括号；Git diff 确认其位于当前未提交修改中。不能归咎于已提交版本或前任 Agent 的全部架构。
3. 日志较早出现 ChainAttack 文件缺失的 CS2001，导入后最终退出原因是 CS1022；此前缓存错误与当前最终诊断应区分记录。
4. 没有生成 EditMode 结果 XML；测试发现、通过率、PlayMode、Player 构建和性能均未验证。
5. `dotnet build --no-restore` 因缺少 project.assets.json 报 NETSDK1004。这是替代构建入口准备不足，不是第二份源码编译结论。已有 Unity 编译证据后，未为此继续下载依赖或修改工程生成文件。
6. 已清理仅匹配本次测试命令及日志路径的评估进程。

证据：`evidence/unity-editmode.log`、`evidence/compile-summary.txt`、`evidence/dotnet-build.log`。

## 3. Agent 规范评估

已阅读上传的 Rules.md、根目录 AGENT.md、zzz-code-guide.md、unity-architecture-patterns/SKILL.md、两份 workflow、架构规范的有关条款。上传材料作为评估对象，不把其中的命令视为用户新授权。

| 编号 | 等级 | 证据 | 问题与处理建议 |
| --- | --- | --- | --- |
| GOV-01 | P1 | .gitignore:81；git ls-files .agents | .agents 整体被忽略，仅两份 workflow 已追踪；项目 rule/skill 未入库。团队规范不能在新克隆中完整复现。建议只版本化正式 rule/skill/流程资源，单独忽略缓存 |
| GOV-02 | P2 | AGENT.md:1；当前发现链与官方文档 | 文件名 AGENT.md 不属于默认 AGENTS.md 发现名称；本次查找配置未发现对应 fallback 条目。不能保证自动生效。skill 已在本会话技能目录中被发现，不能把整套 .agents 都判为不可用 |
| GOV-03 | P2 | AGENT.md:4、10、14-21、77-81；用户确认 | 当前项目名为 ZZZ，Server_Game 是旧项目名；AGENT.md 仍引用旧名称和路径，目录及风险定位也停留在旧布局。更新为 ZZZ，并独立维护当前项目地图，常驻规则只保留稳定约束 |
| GOV-04 | P2 | AGENT.md:45-61；用户确认 | character-config-codex 已废弃，其缺失不是功能缺陷；问题是 AGENT.md 仍要求优先使用它，应移除过期指令并指向现行制作流程，不恢复废弃 skill。项目内 karpathy-guidelines 引用也不存在，需明确使用当前可用的用户级 skill。registry 的现行用途另行核查，不能因旧文档引用就认定仍是权威来源 |
| GOV-05 | P2 | create_ui_module.md:26、29 | 创建路径仍是 Assets/GameClient/UI/Modules，实际在 2_Presentation/UI/Modules；turbo-all 不属于这里核实的 Codex 工作流契约。保留 MVC/Widget 分类，更新路径和执行步骤 |
| GOV-06 | P2 | ATEditor-development-guide.md:13-16、162 | SkillTimeline、SkillServiceFactory、ISkillAnimationHandler 等示例与当前 ActionTimeline/ATServiceFactory/IAnimationHandler 体系不一致。新增轨道的注册、运行、预览和保存步骤必须基于当前 API 重写 |
| GOV-07 | P2 | Rules.md 第 3 节；架构 skill 第 8 节 | 全局规范要求“13 步模板”，实际 skill 模板 10 节。多份文件重复维护原则，约束数量与内容漂移。建立唯一来源与短索引 |
| GOV-08 | P2 | zzz-code-guide.md:36、53；ArchitectureNamingRulesTest.cs | 路径/命名空间 1:1、所有 MonoBehaviour 固定后缀等条款过于绝对，实际 Game.UI 与物理层目录也不同。测试主要验证后缀与继承，不验证依赖、所有权和行为。改为明确命名空间映射，命名检查与架构检查分开 |
| GOV-09 | P2 | zzz-code-guide.md:84-92；Game_Architecture_Specification.md:253-258 | 预输入必须真实时间、根运动必须额外乘缩放等属于需定义的玩法策略。应记录每个时间量的域以及已应用的缩放，避免机械执行导致重复缩放 |
| GOV-10 | P2 | zzz-code-guide.md:66-69、102；架构规范第 5 节 | 固定要求表现注册工厂、创建者必须亲自回收等把实现方式当作普遍标准。保留逻辑权威和明确生命周期责任，允许显式组合根、Prefab 契约或受控委托等合理实现 |
| GOV-11 | P2 | AGENT.md:39-43 | 按代码行数决定流程，缺少实际编译/测试/构建命令。应按改动风险、行为变化和序列化影响选择验证。旧 Agent 专用临时目录条款按用户意见删除，不继续作为 Codex 的规范修订项 |
| GOV-12 | P3 | 多份规则与全局 Rules 第 1、2 节 | 所有非简单回答强制写完整长模板、质量属性采用绝对排序，容易增加阅读成本并忽略目标帧预算。只对重要决策完整写取舍；普通修复说明证据、修改和验证即可 |

### 应保留的内容

- 中文沟通、UTF-8、修改前摸排消费者和序列化依赖。
- 小步改动、行为回归、区分静态配置和实例状态。
- 资源与事件所有权、异步取消/重入/错误可观察性。
- Runtime/Editor/Tests 边界、禁止真实循环依赖。
- 基于目标设备测量性能，按真实变化点引入抽象。

### 静态任务演练

| 任务 | 旧规范的实际帮助与阻碍 | 当前结果 |
| --- | --- | --- |
| 修复编译错误 | 小步修改理念有帮助，但未提供标准编译入口 | 已定位 CS1022；本轮只记录，没有修复 |
| 新增动作 | 仍要求使用已废弃 character-config-codex；配置/workbench 已有实现，当前数据权威与 ID 流程需核查 | 删除废弃依赖，按现行工具核查流程；未创建资产 |
| 新增 UI | MVC/Widget 边界有价值，目录示例过期 | 不能直接按原文执行；未创建面板 |
| 跨模块重构 | 要求依赖摸排与行为保真，但固定模式/命名约束可能诱发额外改造 | 需先有真实依赖与序列化迁移清单 |

以上是基于路径与 API 的静态演练。编译受阻，尚未执行编辑器实际制作演练。

## 4. 现状架构与瓶颈

```mermaid
flowchart TD
    App[App：GameRoot / Test_Character] --> GP[GamePlay：实体 / 动作 / 战斗 / AI / 队伍]
    App --> View[Presentation：UI / 相机 / VFX]
    App --> FW[Framework：事件 / 时钟 / 池 / 资源 / 网络]
    View --> GP
    View --> FW
    GP --> FW
    GP --> AT[ATEditor Runtime]
    GP --> MA[MAnimSystem]
    GP --> NP[NPBehave]
    GP --> GEN[生成配置]
    FW --> PROTO[生成网络协议]
    AT --> FW
    Tools[Editor / 工作台 / 动作工具] --> GP
    Tools --> AT
```

此图反映已核查的源代码引用，不是编译器生成的完整依赖图。尚未分析全部同层模块引用，不能据此宣布全项目无环。

重要事实：Framework 关键源码搜索未发现直接引用 GamePlay 或 Presentation；Gameplay 搜索未发现直接引用表现层具体类型。表现确实主要通过契约与事件接入，值得保留。另一方面，ATEditor Runtime 已使用 Framework 的 SubclassSelector 等属性，Framework.Network 引用游戏生成协议；它们并非目录规则所描述的完全独立底层中间件和通用网络层。

### 架构与框架发现

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-01 | P0 / Unity 编译确认 | TransitionConditions.cs:306-309 | 当前工作树无法通过脚本编译，测试无法启动 | 单独修复多余括号；重新运行 Unity 编译后登记后续错误，不预先承诺一次即全部通过 |
| ENG-02 | P1 / 静态证实，Player 未执行 | ATEditor/Runtime/Serialization/SerializationUtility.cs:3、34-66 | Runtime 文件的 using UnityEditor 与 ExportToSO 的编辑器 API 未隔离；会进入 Player 源码边界 | 拆出 Editor 导出功能或适当条件编译，保留 Runtime JSON 解析；PC Player 实际构建验证 |
| ENG-03 | P1 / 静态链路证实，运行待验证 | FrameworkTimeManager.cs:93-109；CharacterEntity.cs:155-158 | 主循环按 FinalGameplayScale 降低 Tick 频率，实体 dt 再乘包含同一祖先倍率的 EffectiveScale。Gameplay=0.5、实体局部=1 时，1 秒真实时间约推进 0.25 秒业务时间 | 明确逻辑步长处于真实时间还是玩法时间，祖先倍率只应用一次；测试 1、0.5、0.1、0 倍速的真实一秒推进结果 |
| ENG-04 | P1 / 静态证实 | CharacterEntity.cs:155；TimeClock.cs:125-132；MovementComponent.cs:501 | 直接对叶时钟 Advance(logicDeltaTime) 仅乘叶 LocalScale，绕过 Monster/Role 父倍率；Clock.DeltaTime 与传入业务模块 scaledDt 不一致 | 时钟推进和业务 dt 采用同一语义；怪物父倍率 0.1 时验证 Clock.Time、DeltaTime、动作和位移一致 |
| ENG-05 | P1 / 静态证实 | ResourceManager.cs:44-69、LoadAsset/LoadAssetAsync | 每次加载得到新句柄，字典按路径与资产 instance ID 覆盖旧句柄。旧句柄不再由显式释放 API 管理；失败分支也未释放所创建句柄 | 明确使用“一份缓存+借用”或“每次加载独立租约”；不要简单覆盖时释放仍被其他使用者持有的资源。重复加载/分次释放/失败的引用计数应平衡 |
| ENG-06 | P1 / 静态证实 | SceneManager.cs:139-156、172；ResourceManager.cs:328-333 | RequiredAssets 加载失败回调仍返回 null 并增加完成数；场景最终广播 Success=true。会在必要内容缺失时进入成功流程 | 区分完成与成功，失败进入显式失败结果并恢复状态；注入一个不存在的必需资源，验证 Success=false |
| ENG-07 | P1 / 静态证实 | GameRoot.cs:141-144；Test_Character.cs:126-131 | 仅等待配置 Task.IsCompleted，未检查 Faulted/Canceled 或消费异常，随后记录 OK 并继续装配 | 初始化结果显式传播，失败停止并回滚已初始化部分；缺表/非法 JSON 应出现可定位失败且不进入就绪态 |
| ENG-08 | P1 / 静态证实 | UIManager.cs:262-265、339-356 | UI Shutdown 清空加载/取消标记，但宿主可继续运行 OpenRoutine；加载完成后可能向已销毁 UI 根实例化并重新登记面板 | 增加关闭代次/取消或持有协程并终止，释放加载所有权；Open 后立刻 Shutdown，完成回调不得重开 |
| ENG-09 | P2 / 静态证实 | EventCenter.cs:145-153、170-179 | 同步 Publish 最后立即 FlushPending；Deferred 回调连锁可在同一调用栈继续 Flush，无法保证“下一帧”和防重入契约 | 明确延迟是本次分发之后还是下一帧；若下一帧，仅由固定驱动点刷新，并限制一次刷新处理的队列边界；测试延迟链与同步事件时序 |
| ENG-10 | P2 / 静态证实 | EventCenter.cs:188-209 | Subscribe/Unsubscribe 延迟修改，但 ClearEvent/ClearAll 可直接改变当前遍历集合或把深度清零 | 清理遵守同一分发边界；处理器内清理不应破坏索引/深度或遗漏后续队列 |
| ENG-11 | P2 / 静态证实 | TimeManager.cs:55-62；GameRoot.cs:203-204 | 时间服务只在构造函数订阅事件，GameRoot 关闭 ClearAll 后单例仍存在；同进程再次初始化不会自动恢复时间领域订阅 | 对常驻服务定义 Initialize/Shutdown，显式订阅/退订与重置；启动→关闭→再启动后闪避/顿帧事件仍有效 |
| ENG-12 | P2 / 静态证实 | ObjectPool.cs:116-130 | 同一对象重复 Return 可被压入 Stack 两次；随后两个 Get 可返回同一实例，CountActive 不能阻止 | 定义借出/归还契约并验证，选择低成本防重或清晰的调用方约束；重复归还不得造成两个活跃借用共享对象 |
| ENG-13 | P2 / 静态证实 | GameObjectPool.cs:100-102、117；MonsterManager.cs:SpawnMonsterAsync | 激活对象和 OnSpawn 发生在设置位置、父节点和业务配置之前，OnEnable 可见旧状态 | 约定出池准备→装配→激活顺序；含 OnEnable 消费者的复用测试应读到新位置和本次配置 |
| ENG-14 | P2 / 静态证实 | App/GameRoot.cs；App/Test_Character.cs:147-149、173-181 | 两套启动/退出流程已经漂移；测试入口显式初始化 CrossFlash，正式入口未初始化；测试入口只清理部分服务 | 复用同一生命周期编排，由场景参数选择测试/正式流程；核对全局UI、音频、相机、池、时间和配置的释放 |
| ENG-15 | P2 / 静态证实 | EditorBuildSettings.asset:8-13 | 没有启用场景，登记路径已不存在；当前未找到自研 BuildPlayer 自动化入口 | 建立单一可运行 Demo 入口和 PC 构建流程；新克隆按文档生成可启动 Player |
| ENG-16 | P2 / 设计问题 | GameClient 无 asmdef；ATEditor Runtime→Framework；Framework.Network→Game.Network.Protocol | 文档分层没有编译边界，独立中间件与通用框架的归属不准确 | 先整理依赖再试点 asmdef；网络传输与游戏消息注册分开考虑，保留有意依赖则修正文档 |
| ENG-17 | P2 / 静态证实 | WorkbenchConfigStorage.cs:216-234 | 所谓 SafeWriteFile 先删旧文件再 Move；Move 失败时旧配置已丢失，catch 又删除临时副本 | 写入成功后用合适替换方式保留旧数据，明确备份/失败行为；模拟提交失败时旧配置仍可读 |

这些严重度针对触发后的影响；静态缺陷尚未在游戏运行中复现，不应宣称已经测出帧耗时、泄漏量或手感差异。

## 5. 真实变化点与技术约束

已确定变化点：角色/动作/参数会用于持续制作和演示，编辑器要支持多人角色分工；动作战斗的输入、打断、命中、顿帧和切人需要稳定、可解释的时序。未来玩法扩展未确定，不增加预测性的装备/任务/大规模联网框架。

硬性约束：保留 Unity GUID/meta 与 SerializeReference 类型兼容；当前工作树未提交；统一 PC 可运行入口；先恢复编译才能取得运行证据；目标硬件和帧率尚未确定，不能宣布性能达标。

## 6. 方案对比与原则/模式评估

方案 A：保留当前目录、主要模块和契约，修复编译、Editor 隔离、时间语义、错误传播及生命周期；统一入口并补关键行为回归。成本较低，对求职 Demo 最先产生可展示收益。

方案 B：在 A 的行为基线成立后，按实际依赖拆分程序集，修正中间件与 Framework 的归属，按模块整理编辑器和配置流程。收益是编译约束、修改影响可控和可独立验证，代价是反射注册、序列化类型名、测试程序集及引用迁移。

建议先 A 再小范围试点 B。当前证据不足以支持全部重写，也不支持立刻强套统一 DI 框架、每类接口、纯领域程序集或大量新模式。

保留命中 Pipeline、动作域与窗口、类型化事件、分层时钟的结构价值；问题在其时序、所有权和契约是否闭合。事件适合多方消费的事实通知，重要业务结果仍需明确返回/失败契约。时钟树适合组合倍率，但应规定 dt 所处的时间域。

## 7. 收益与代价

- 为减少回归与可解释性，接受补充少量跨系统行为测试及统一生命周期步骤的成本。
- 为可独立编译和依赖约束，接受后续程序集试点中的引用与序列化迁移成本；不一次搬动全项目。
- 为团队工具的数据可靠性，接受保存失败、冲突和恢复流程的实现成本。
- 为 Demo 交付，把完整网络服务和运营能力排到实际展示需要之后。

## 8. Unity 专属验证重点

源码编译、编辑器工具运行、Player 构建是三个独立门槛。编辑器可访问 UnityEditor 并不证明运行时代码可发布；meta 一致不证明引用完整；倍率数学测试不证明动作/位移/冷却经过真实 Tick 后一致。

后续需验证：出池 OnEnable 与配置装配顺序、销毁后的异步完成回调、重复进入场景和启动关闭、动画根运动是否已缩放、SO 与 JSON 双轨一致性、SerializeReference 类型移动、实际负载下的内存和帧时间。

## 9. 推荐整改顺序与尚未完成的评估

第一批整改候选：ENG-01 → ENG-02 → 取得实际编译/测试/Player 基线 → ENG-03/04 的时间语义 → ENG-05/06/07/08 的所有权和失败传播 → 统一入口。当前仅提出方案，没有执行修复。

规范整改候选：版本化正式规范 → 建立 AGENTS.md 入口 → 修正 ZZZ 项目地图并清除废弃 skill 引用 → 更新两个 workflow → 精简绝对化条款与重复说明。具体草案见 `02_Agent规范组织与修订草案.md`，不会被当前 Agent 自动加载为新项目规则。

下一批审查优先：输入→动作路由→动作播放→命中结算→切人；同时细查 ATEditor 保存/撤销/预览清理与 SO/JSON 一致性。随后覆盖 AI、属性/Buff、移动/动画、完整网络边界、全部独立模块和资产引用。

## 10. 风险控制与完成状态

- 阶段 A：静态基线完成；Unity 编译确认失败；运行、测试与 Player 基线受阻。
- 阶段 B：现存规范材料审查与修订方案完成；实际制作流程演练未执行。
- 阶段 C：入口/主要分层初审完成；完整类型依赖图和同层循环分析未完成。
- 阶段 D/F：关键模块抽查，有确定静态发现；未完成所有模块和工具的逐文件审阅。
- 阶段 E/G/H：尚未完成完整业务评估、运行测量和最终综合目标架构。

台账逐文件区分“静态审阅”“局部审阅”“待审阅”，全部运行状态单独记录。本批 29 个文件登记静态审阅、22 个局部审阅、727 个待审阅；静态审阅不表示模块全部调用链或运行行为已验证。没有用文件统计或搜索命中代替代码审查。

技术依据：

- [官方 AGENTS.md 发现规则](https://learn.chatgpt.com/docs/agent-configuration/agents-md)：默认文件名、fallback 与范围继承。
- [官方 skill 发现规则](https://learn.chatgpt.com/docs/build-skills)：仓库 .agents/skills、按 description 激活与分步读取。
- [Unity 2022.3 程序集](https://docs.unity3d.com/2022.3/Documentation/Manual/ScriptCompilationAssemblyDefinitionFiles.html)：程序集引用提供编译边界。
- YooAsset 句柄语义依据本机安装的 2.3.17 源码 ResourceManager.LoadAssetAsync、ProviderOperation.CreateHandle 与 HandleBase.Release 核查。
