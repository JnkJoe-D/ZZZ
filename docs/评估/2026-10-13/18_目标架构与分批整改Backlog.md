# 第十六批评估：目标架构与分批整改 Backlog

日期：2026-10-14。本批不再新增逐文件缺陷，而是把现有 140 项工程发现合并为根因、主整改包、实施波次、目标架构和 Demo 验收矩阵。每个问题在 `整改Backlog.csv` 中只归属一个主整改包；跨模块影响通过前置依赖表达，避免同一问题被多批重复修补。

本批没有修改生产代码、配置、Prefab、场景或现行 Agent 规则。所有运行验收仍受 ENG-01 编译错误阻断。

## 1. 综合判断

原静态评估将保留主要结构作为初步候选。用户于 2026-10-14 补充要求后，ATEditor、动作系统、玩法与配置流程的保留或重设计均需重新独立论证；本文件的架构图和波次用于当前基线整改，不是后续升级的既定设计。先完成动态验证，再按真实制作效率、运行契约、复杂度与迁移成本比较候选方案。

当前结构之间仍缺少可执行契约：时间倍率可能重复应用，播放/实体/池对象缺少代次，异步流程把完成当成功，编辑器把预览对象直接当持久资产，目录边界没有程序集约束。

因此目标不是再增加一个通用框架，而是完成六类闭环：

1. 编译、测试、Player 与资源包可重复生成。
2. 时间、Tick、动画和预测使用同一套时间域定义。
3. 资源、订阅、协程、线程、池对象和实体生命期有明确所有者与代次。
4. 动作、命中、切人、死亡和 AI 以明确结果提交，不用“事件已发送”代替“行为成功”。
5. 编辑器修改具有草稿、校验、提交、Undo、失败恢复和双轨一致性。
6. 物理目录、程序集和文档反映真实所有权，并保留 Unity 序列化兼容。

网络、热更新和通用运营能力并不是当前离线动作 Demo 的核心展示目标。它们已有 P1 级静态缺陷；如果不进入演示路径，应从启动流程和作品能力说明中明确排除，而不是为了“框架完整”投入与核心战斗相同的整改成本。

## 2. 根因与问题分布

| 主包 | 波次 | 数量 | P0/P1/P2/P3 | 根因与目标 |
| --- | --- | ---: | ---: | --- |
| A 可验证基线与交付链 | W0 | 14 | 1/5/8/0 | 编译、测试、生成、资源收集、Shader、第三方身份和 Player 入口缺少统一基线 |
| B 时间域与 Tick 契约 | W1 | 10 | 0/4/6/0 | 同一倍率在调度、实体、动画、协程和预测中被不同解释 |
| C 基础设施生命周期与异步所有权 | W1 | 46 | 0/17/28/1 | 单例重启、订阅、加载、池租约、网络线程、UI 模块和临时原生对象缺少共同生命周期协议 |
| D 动作时间轴与输入路由事务 | W2 | 16 | 0/9/7/0 | 输入候选、动作播放、片段回调和结束事件没有播放代次与提交边界 |
| E 战斗、队伍、属性与实体一致性 | W2 | 20 | 0/12/6/2 | 伤害、Buff、死亡、切人、怪物复用和生成物没有统一实体身份与权威结算入口 |
| F AI 制作语义与运行校验 | W3 | 6 | 0/1/4/1 | 可制作节点、Inspector 提示和 Translator/运行时语义不一致，图结构缺少闭环校验 |
| G 编辑器数据、资产与事务 | W2 | 25 | 0/13/12/0 | JSON/SO/Luban/Workspace 多源数据缺少权威、原子保存、Undo、歧义与迁移协议 |
| H 程序集、目录与依赖迁移 | W4 | 3 | 0/1/2/0 | 目录分层没有编译约束，ATEditor 所有权失真，SerializeReference 锁定 Assembly-CSharp |

`整改Backlog.csv` 已覆盖 ENG-01～ENG-140，140 行、140 个唯一编号，无遗漏和重复。工作包是管理单元，不是一次提交的大小。例如 C 包必须继续拆成资源、事件、UI、网络、音频/VFX、实体服务等独立改动。

## 3. 目标运行时架构

```mermaid
flowchart TD
    App[Game.App\n组合根 / 启动与退出] --> Gameplay[Game.Gameplay\nAction / Combat / Team / AI / Entity]
    App --> Presentation[Game.Presentation\nUI / Camera / VFX]
    App --> Platform[Game.Platform\nResource / Scene / Audio / Network]

    Gameplay --> Foundation[Game.Foundation\nEvent / Time / Pool / Result / Lifetime]
    Presentation --> Foundation
    Platform --> Foundation

    Gameplay --> AT[ActionTimeline.Runtime\nData / Runner / Process / Service Contracts]
    Gameplay --> MAnim[MAnimSystem.Runtime]
    Gameplay --> NP[ThirdParty.NPBehave]
    Gameplay --> Config[Game.Config.Generated]

    Presentation --> Contracts[Gameplay.PresentationContracts\n只读状态 / 事实事件 / 用户意图]
    Gameplay --> Contracts

    NetGame[Game.Networking\n协议注册 / 会话语义] --> Transport[Game.Platform.Transport]
    NetGame --> Protocol[Game.Protocol.Generated]
    App --> NetGame

    ATEditor[ActionTimeline.Editor] --> AT
    ATIntegration[ActionTimeline.GameIntegration.Editor] --> ATEditor
    ATIntegration --> Gameplay
    GameEditor[Game.Editor / Workbench] --> Gameplay
    GameEditor --> ATIntegration
```

### 3.1 边界说明

- `Game.Foundation` 只包含可复用的运行时契约与实现，不引用具体协议、角色、动作、UI 或 Editor 类型。
- YooAsset、Socket、Unity Scene、AudioSource 等引擎/平台能力放在 Platform/Adapter 层；玩法依赖接口或明确结果，不直接拥有第三方句柄细节。
- `ActionTimeline.Runtime` 保留数据、Runner、Process 和服务接口。GamePlay 通过 ATAdapters 实现这些接口；项目专用 Editor Drawer、Workspace 和相机预览放到 GameIntegration。
- MAnimSystem 保持不依赖 Game.*；速度、播放和图生命周期由适配器接入动作系统。
- NPBehave 保持上游源码不改；项目 NodeData、Translator 和自定义 Task 留在 Game.AI。
- 网络传输不引用游戏生成协议。消息注册、Token 恢复和业务会话位于 Networking 层，传输层只处理连接、字节包、取消和错误结果。
- Presentation 可以读取表现契约和发出用户意图；伤害、死亡、Buff、切人成功等权威结果由 Gameplay 决定。

### 3.2 不建议引入的结构

- 不引入全局 DI 容器替换现有组合根；明确的构造/初始化顺序和轻量工厂已足够。
- 不把每个类都拆成接口或独立程序集；程序集按稳定所有权和编译方向划分。
- 不为了未来不确定玩法预建任务、装备、联网同步或完整 ECS 框架。
- 不在行为基线缺失时整体重写 ActionRunner、UIManager 或资源系统。

## 4. 目标程序集与迁移顺序

建议的长期程序集边界：

```text
Game.Foundation
Game.Platform
ThirdParty.NPBehave
MAnimSystem.Runtime
ActionTimeline.Runtime
Game.Config.Generated
Game.Protocol.Generated
Game.Gameplay
Game.Presentation
Game.Networking
Game.App

Game.Editor.Core
ActionTimeline.Editor
ActionTimeline.GameIntegration.Editor
Game.Editor.Workbench

Game.Tests.EditMode
Game.Tests.PlayMode
ActionTimeline.Tests
MAnimSystem.Tests
```

不能直接一次创建这些 asmdef。当前 259 个资产含 managed reference，约 3994 条多态类型保存了 `Assembly-CSharp`，直接迁移会产生缺失类型。迁移顺序应为：

1. 在原目录先恢复编译与测试，不同时搬文件。
2. 先试点不承载 SerializeReference 资产类型的 NPBehave、MAnimSystem 和测试程序集。
3. 为 ATEditor/Gameplay 建立类型迁移映射、`MovedFrom` 可行性验证和资产往返测试。
4. 在复制的资产集上创建 asmdef，打开、保存、重载并比较 YAML/JSON。
5. 全量扫描缺失 managed reference 后再迁移正式资产。
6. 编译边界稳定后才移动物理目录，并通过 Unity/版本控制保留 meta/GUID。

每一步只改变一个维度。程序集、命名空间、物理目录和序列化字段不能在同一批同时大改。

## 5. 分批实施路线

### W0：恢复可验证基线

目标是得到“同一提交、同一 Unity、同一入口可以重复编译、测试和构建”的证据。

1. 隔离并记录当前未提交工作，单独修复 ENG-01；每次只处理 Unity 返回的下一组真实编译错误。
2. 隔离 ENG-02 的 Runtime/Editor API，并在 Player 编译中验证。
3. 在运行现有测试前先隔离 ENG-120，避免测试删除正式动作资产。
4. 修正 Build Settings 和 Demo 启动入口，建立最小 Windows Player 构建命令。
5. 核对 YooAsset 收集、Resources 重叠、当前角色资源和 CrossFlash Shader 的 Player 可达性。
6. 修复生成脚本的工作目录/失败保留行为，记录 NPBehave 精确来源，隔离样例和手工测试编译面。
7. 保存编译、EditMode、PlayMode、Player 启动和资源加载结果；失败也必须有机器可读报告。

W0 不要求完成所有玩法缺陷，但要求测试和构建入口可信。ENG-104 的 Resources 整理可以先量化并制定迁移清单，若当前 Player 能构建，不应在本波次直接搬动 685 MiB 资产。

### W1：统一时间和生命周期基础

先写清四种量：真实时间、Gameplay 逻辑时间、实体有效时间、表现采样速度。Tick 输入处只应用一次祖先倍率，模块不得再次猜测其时间域。用 1、0.5、0.1、0 倍速贯穿 Action、Movement、MultiHit、Buff、AI、动画、预警和 VFX 等待。

生命周期统一使用以下最小协议：

- 服务：`Initialize` 幂等、`Shutdown` 幂等，可再次初始化并恢复订阅。
- 异步流程：请求代次或取消令牌；完成回调先校验代次与宿主存活。
- 池对象/实体：每次借用有 generation，延迟回调和多段命中必须校验 generation。
- 资源：句柄由租约拥有，失败和取消同样释放；完成与成功是不同状态。
- 事件：分发期的订阅、退订和 Clear 使用同一延迟修改规则。
- 原生对象：Material、AvatarMask、PlayableGraph、Editor 和线程都有显式释放终点。

本波次优先处理资源/场景/UI 初始化、实体与服务重启、池代次和 ATServiceFactory 泄漏。网络若不进入 Demo，则只做到启动路径隔离和安全 Shutdown；不要先扩展重连功能。

### W2：核心玩法与内容事务

动作系统先引入播放代次和明确的 `TryPlay` 结果，再修路由提交、费用、窗口、Seek、短片段穿越、完成事件和 Process cleanup。动作请求成功后才提交费用、历史和一次性条件；同资产重播也必须有不同实例代次。

战斗侧使用实体 generation、动作 generation 和统一伤害结果。所有致死来源进入同一死亡入口；Buff 以实例/来源租约管理；切人先完成准入和目标动作承诺，再交接控制权。属性区分派生最终值与可消耗当前值。

编辑器侧建立轻量编辑会话：打开时复制草稿，预览只改草稿，保存前统一校验，使用一个 Undo 组提交 SO/JSON/Workspace，失败保持旧数据和可恢复临时文件。自动匹配必须显式返回 Exact、Candidate、Ambiguous、Missing，不能把贪心结果直接当缺失并生成。

玩法和 Editor 可以并行实施，但共用的 Action 数据迁移必须由一个批次负责，避免运行时和工具同时改变序列化结构。

### W3：AI 制作闭环

在动作、死亡和实体复用语义稳定后，修正行为树环/单父/子节点数量校验，禁止制作无运行语义的节点，统一 Float tolerance、Wait 数据和实际眩晕黑板状态。用“发现目标→逼近→攻击→失去目标→停止移动→受击/失衡→死亡→复用”作为 PlayMode 回归。

### W4：程序集和目录迁移

最后建立 asmdef 与目标目录。先迁移 NPBehave、MAnimSystem、Tests 等低序列化风险区域，再处理 ActionTimeline。每次迁移验证脚本 GUID、managed reference、反射注册、Editor Drawer、Prefab/Scene、SO/JSON 往返和 Player 构建。目录整洁是结果，不是本阶段优先目标。

## 6. Demo 必须项、条件项和延后项

### 演示前必须完成

- W0 的编译、当前 Demo 场景、Windows Player、资源包和 Shader 可达性。
- 时间倍率、动作播放代次、短片段事件、多段命中、实体复用、伤害/死亡和切人失败回滚。
- 当前青衣/艾莲动作 ID、VFX 丢失引用和当前可达资产一致性。
- ATEditor 草稿/保存/取消/Undo、双轨一致性、工作区失败恢复和正式资产安全测试。
- UI/场景/实体重复启动关闭，确保订阅、池、静态缓存和异步回调不串入下一轮。

### 进入展示范围时才必须完成

- 登录、注册、热更新、心跳和断线恢复：如果面试演示包含联网入口，则 ENG-81～89、112、116 全部进入发布门禁；否则从 Demo 启动入口移除并在说明中标记未展示。
- 1D/2D BlendTree：当前正式玩法未使用 2D 路径；接入移动混合前处理 ENG-109～111 并测 GC。
- 历史 HitTrack 资产：不进入当前角色引用闭包时可先只读备份，迁移工具验证后再批量保存。

### 可延后

- 大规模目录美化、全项目 asmdef、完整热更新/后端能力。
- 无生产调用的旧网络消息、调试节点和通用化扩展。
- 未被代表场景实测证明有收益的缓存、对象池或接口抽象。

## 7. 求职 Demo 验收矩阵

| 展示能力 | 场景与操作 | 必须记录的结果 |
| --- | --- | --- |
| 干净启动 | 新克隆/清缓存后生成配置、构建 Windows Player、启动到战斗 | Unity/包版本、命令、构建日志、首场景、资源模式、失败出口 |
| 核心战斗 | 普攻、特殊技、多段命中、受击、失衡、死亡 | 动作代次、伤害结果、事件次数、死亡一次性、无空引用 |
| 招架与切人 | 黄光可招架、红光拒绝、普通切人、切入动作失败 | 准入结果、控制权交接、无敌/招架状态、失败回滚 |
| 时间系统 | 1x、0.5x、0.1x、暂停、恢复与局部顿帧 | Action/Movement/Animation/Hit/Buff/AI 的实际推进量一致 |
| 怪物复用 | 连续生成、攻击、死亡、回池、再生成至少 20 轮 | generation 变化；冷却、时钟、AI、Buff、碰撞和订阅恢复基线 |
| 场景与 UI 生命周期 | 进入/退出战斗、开关面板、加载中关闭、再次进入 | 无旧异步回调重开 UI；订阅、根节点、材质和缓存数量回到基线 |
| 动作制作 | 复制测试角色动作、添加轨道/片段、预览、Undo、取消、保存、重开 | SO/JSON 一致；取消不改正式资产；失败保留旧版本；运行时可播放 |
| 批量工具 | 映射冲突、同名资产、只读/失败路径、批量撤销 | Exact/Ambiguous/Missing 可解释；逐项结果真实；失败可恢复 |
| AI | 目标进入/离开、攻击中断、失衡、死亡和复用 | 树停止语义、移动停止、动作结果和黑板事实一致 |
| 性能 | 代表性战斗负载的 Development Player | 硬件、分辨率、目标帧率、CPU/GPU 帧、GC、内存峰值、加载峰值 |

用户尚未确定目标硬件和帧率。建议求职 Demo 先以 **1080p、60 FPS、明确的一台中端 PC** 作为候选基线，但这只是待确认目标，当前不能据此宣布性能达标。最终报告应保留 Profiler 原始采样和场景负载说明，不只放平均 FPS 截图。

## 8. Agent 规范如何支撑整改

最终项目规范只需要稳定约束：真实项目地图、所有权、验证入口、序列化迁移要求和专题 skill 索引。每个整改批次应输出：涉及问题编号、行为不变量、影响资产、改动、测试、Player 结论和回退点。

专题 skill 应服务高频任务：动作制作、ATEditor 扩展、UI 模块、架构 Review。不得把当前实现偶然细节写成永恒规则，也不得用行数决定是否询问。规范落地应在 W0 编译恢复后，用新增动作、角色配置和 UI 三个代表任务实际演练再定稿。

## 9. 风险控制

- 当前工作树已有大量用户修改；进入实施前必须创建隔离工作区或明确基线，不能把评估期间看到的差异归并成一次重构。
- 先修行为再搬目录。任何跨程序集/类型迁移前先备份和扫描 managed reference。
- 编辑器测试使用临时复制资产，不在正式角色目录创建或删除固定文件名。
- 资源清理先建立引用闭包和 Player 构建对比，不按目录大小直接删除。
- 每批只改变一个公共契约，保留旧适配到消费者迁移完成，再删除旧入口。
- P1 表示触发后的影响，不代表所有问题都位于当前 Demo 可达路径；实施排序同时考虑可达性和展示目标。

## 10. 当前完成度与下一步

静态范围台账、主要业务链、工具链、资产基础扫描、Dependencies 归属和目标架构已经形成闭环；140 项问题全部进入可追溯 Backlog。阶段 H 的根因合并、目标结构和实施波次已经完成主体。

| 阶段 | 当前估算 | 剩余关键工作 |
| --- | ---: | --- |
| A 基线与范围 | 78% | 修复编译后取得真实测试、Player 与运行基线 |
| B Agent 规范 | 82% | 用三个代表任务演练并形成正式规则文件 |
| C 目录与架构 | 96% | 结合实际编译结果确认最终 asmdef 引用与 ADR |
| D 基础框架 | 92% | 修复后的重启、重入、失败和压力验证 |
| E 业务与独立模块 | 94% | 关键链路 PlayMode/场景串联 |
| F 配置/资源/工具 | 88% | 隔离资产上的真实制作、Undo、双轨和迁移演练 |
| G 测试/性能/交付 | 25% | EditMode、PlayMode、Player、Profiler 和持续运行 |
| H 综合方案 | 88% | 最终严重度/可达性复核、发布门禁和综合结论 |

按完整完成条件估算，评估约完成 **87%～89%**，剩余约 **11%～13%**。下一批应形成“剩余验证协议与最终评估门禁”，明确修复 ENG-01 后要依次运行的命令、场景、采样与通过标准，并完成最终问题处置矩阵。若继续保持只评估、不修改生产代码，能够完成静态最终报告，但不能把运行、Player 或性能项写成通过。
