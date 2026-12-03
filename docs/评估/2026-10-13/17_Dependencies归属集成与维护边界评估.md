# 第十五批评估：Dependencies 归属、集成与维护边界

日期：2026-10-14。本批审查 `Assets/GameClient/Dependencies` 下的 ATEditor、NPBehave 与 MAnimSystem，确认来源、项目改造程度、编译边界、消费者、反向依赖、示例/测试隔离及后续维护责任。未修改生产代码、资产或现行规则；Unity 编译仍受 ENG-01 阻断，本批运行状态均未验证。

## 1. 核心结论

三个目录不能继续用同一个“Dependencies”概念解释。

| 目录 | 实际性质 | 证据 | 建议归属 |
| --- | --- | --- | --- |
| ATEditor | 项目核心动作时间轴、运行时播放内核与内容制作工具 | 210 个 C#、约 2.86 万物理行；入库后 219 个路径发生追踪变更；项目外部 75 个 C# 消费；自身 8 个文件反向引用 Game.Framework、Game.GamePlay 或 Game.Editor；当前还有 13 个工作树路径变化 | 按项目自研核心子系统管理，不再称可替换第三方依赖 |
| NPBehave | 未在本仓库改动的第三方源码快照 | 64 个 C#、约 6289 行；保留上游 README 与 MIT License；自基线导入后无追踪修改；项目通过自有 Translator、NodeData 和扩展 Task 适配，库内不引用 Game.* | 保持第三方依赖身份，补充精确版本/提交来源和升级策略 |
| MAnimSystem | 项目自研、可独立使用的动画运行时模块 | 12 个 C#、约 3826 行；中文设计文档、项目日志门面和自动化压力脚本；库内不引用 Game.*，项目通过 ATAnimationHandler 消费 | 按自研运行时库管理，可保持低业务耦合，但需独立编译/测试边界 |

因此，目录问题不是简单改名。ATEditor 已承载动作数据模型、运行时进程、战斗服务接口、编辑器预览、双轨保存和角色工作区，是战斗生产链的一部分；把它与未修改的 NPBehave 并列，会掩盖代码所有权、变更审查和发布责任。MAnimSystem 的代码边界相对干净，但仍是项目自己负责正确性和演进的源码模块。

## 2. 范围与证据边界

| 项目 | 结果 |
| --- | --- |
| 源码规模 | ATEditor 210、NPBehave 64、MAnimSystem 12，共 286 个 C# |
| 程序集 | 三个根目录均无 asmdef；运行时代码、样例与普通项目源码进入默认程序集，Editor 特殊目录进入默认 Editor 程序集 |
| 项目消费者 | ATEditor 75 个、NPBehave 39 个、MAnimSystem 9 个项目 C# 文件有名称空间/类型引用；这是文本级集成面，不等于独立类型依赖图 |
| 反向耦合 | ATEditor 8 个文件明确引用 Game.*；NPBehave、MAnimSystem 未找到 Game.* 引用 |
| 版本历史 | NPBehave 和 MAnimSystem 自 2026-09-17 基线导入后无追踪源码修改；ATEditor 在之后七个项目提交持续演进 |
| 许可证 | NPBehave 保留 MIT License，版权为 Nils Kübler；ATEditor、MAnimSystem 被判为项目自研，不需要伪造第三方许可证 |
| 当前工作树 | ATEditor 有 13 个修改/未追踪路径；本批只读，不覆盖、不归因到已提交版本 |
| 运行验证 | 未执行；ENG-01 阻断编译、Test Framework、Player 与性能验证 |

证据：`evidence/batch15-dependency-ownership.json`、Git 历史和当前工作树；NPBehave 来源由仓库内 README 指向[上游项目](https://github.com/meniku/NPBehave)，并与本地 MIT 文本交叉核对。本批没有声称本地快照等于上游当前 `master`，因为仓库没有保存可核对的提交 SHA 或 tag。

本批对 NPBehave 的库内算法采用集成边界审阅，不把未改第三方实现逐行重审当作项目质量证明；对 ATEditor 的入口、目录、项目耦合和改动面进行了结构审阅，前序批次已经静态深审其运行核心、序列化、预览、工作区和关键 Drawer。其余界面绘制、数据声明与测试辅助文件登记为边界审阅。MAnimSystem 剩余样例与手工测试脚本完成静态审阅。

## 3. 新增发现

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-138 | P2 / 静态与历史证据确定 | Dependencies/ATEditor 全目录；ActionTagConfig.cs:2；RouteWindowClip.cs:2；ActionInspectorBase.cs:5；EditorCameraTargetProcess.cs:1 | ATEditor 被放在 Dependencies 并被文档描述为中间件，但它拥有项目动作/战斗语义、被 75 个项目文件消费，并反向引用 Framework、GamePlay 和 Editor。没有 asmdef、版本或公共边界，无法独立编译、替换或区分核心维护者；目录名会误导新增功能继续跨层写入 | 把 ATEditor 定义为项目自研 ActionTimeline 子系统，先形成 Runtime API、Editor 扩展点和 Game 适配层依赖图，再试点 Runtime/Editor/Test asmdef。若迁移目录，使用 Unity/版本控制移动并保留 meta/GUID。验收为 Runtime 不引用 Game.Editor/UnityEditor，项目业务经适配层接入，三类程序集可独立编译 |
| ENG-139 | P2 / 静态确定 | Dependencies/NPBehave/README.md、LICENSE.txt；仓库历史 | 本地保留来源与 MIT 许可证，且入库后未改，但没有记录上游 tag/commit、获取日期、源码哈希或本地补丁策略。未来无法可靠判断安全修复、Unity 兼容变更和本地快照与上游的差异，求职 Demo 分发也缺少统一第三方清单 | 增加第三方清单，记录名称、用途、来源 URL、许可证、精确 commit/tag、导入日期和本地修改；给当前快照生成源码清单/哈希并确认对应上游提交。升级时在隔离分支比较 API 与 AI 行为测试。验收为新克隆可复现同一来源，NOTICE/分发材料包含 MIT 归属 |
| ENG-140 | P2 / 静态编译边界确定 | MAnimSystem/Sample_AnimComponentUsage.cs；MAnimSystem/Test/*.cs；NPBehave/Examples/Scripts/*.cs；Dependencies 下无 asmdef | MAnimSystem 的 1 个样例和 4 个手工/协程测试共约 1414 行，以及 NPBehave 的 10 个 Example 脚本，均位于普通 Assets 且没有测试/样例程序集隔离，会进入默认运行时编译面。`Test_Auto` 默认 `runOnStart=true`，一旦误挂到发布场景会执行高频压力流程；这些脚本也增加 Player 编译与维护噪声 | MAnim 自动回归改成 Test Framework 的独立测试程序集或受 `UNITY_INCLUDE_TESTS` 约束的测试 asmdef；交互样例放入独立 sample asmdef/可选样例目录并从 Player 引用闭包排除。NPBehave 上游 Examples 同样隔离。验收为 Player 编译中不存在这些样例/测试类型，EditMode/PlayMode 仍可显式运行对应回归 |

ENG-138 是现有 ENG-16“缺少程序集边界”的具体所有权根因，不要求立刻搬目录；应先恢复编译并画出实际引用，再迁移。ENG-139 不表示 NPBehave 许可证缺失，本地 MIT 文本是明确保留项。ENG-140 也不把样例本身判为无价值，问题是它们和发布代码共享默认编译边界。

## 4. 集成边界评估

### 4.1 ATEditor

值得保留的设计是 Runtime 通过 `IAnimationHandler`、`IHitHandler`、`IRouteWindowHandler` 等服务接口调用游戏能力，GamePlay 中的 ATAdapters 负责落地，多数运行进程没有直接引用具体实体。这是可继续收敛的适配层基础。

边界破口主要出现在数据属性和 Editor 扩展：Runtime 的 ActionTagConfig、RouteWindowClip 直接使用 Game.Framework 属性；Editor 的 Inspector、相机预览和 Workspace 直接引用 Game.Editor 或 Game.GamePlay。编辑器对项目业务有集成需求并非错误，但应放在 `ATEditor.GameIntegration.Editor` 一类明确适配程序集，而不是让“独立 Runtime/Editor”声明与源码依赖相冲突。既有 ENG-02 的 Runtime UnityEditor 泄漏仍是 Player 构建前置阻断项。

ATEditor 已发生广泛领域化：入库后的变更覆盖招架、命中、路由、生成物、镜头、闪光、旋转过滤、工作区和双轨保存。继续把它当可随时替换的工具会低估迁移成本。目标应是稳定公共契约和隔离业务适配，不是追求虚假的零耦合。

### 4.2 NPBehave

项目没有直接修改库源码，而是在 `1_GamePlay/AI/BehaviorTree` 中维护配置数据、Translator、Runner 和自定义 Task。这一结构正确：第三方树节点保留上游形态，项目规则留在业务层。39 个消费者集中于 AI 模块，替换影响面可定位。

需要补的是供应链记录与测试基线。README 只证明项目名称和上游地址，不能说明本地是哪一次提交；“当前没有本地修改”也不能证明以后升级安全。最终第三方清单应同时记录许可证和精确代码身份，并以行为树停止、Clock/Blackboard 观察者清理、暂停/恢复及自定义 Task 终止语义作为升级回归。

### 4.3 MAnimSystem

MAnimSystem 内部没有 Game.* 引用，使用自身日志门面，由 `ATAnimationHandler` 适配到时间轴接口；这一方向值得保留。它拥有 PlayableGraph 和 AnimLayer 生命周期，业务只负责播放意图与速度同步，职责总体清晰。

当前“自动化测试”实际是一个 674 行 MonoBehaviour 协程套件，通过场景挂载运行，并非 Test Framework 可发现用例。设计文档仍写旧路径 `Assets/GameClient/MAnimSystem`，也会让维护者找错入口。短期无需重写动画库，但应把最有价值的高频切换、池复用、暂停/倍速和图销毁断言迁入可报告的 PlayMode 测试；手工热键样例继续保留为可选演示内容。

## 5. 所有权与目标目录建议

建议先用逻辑归属修正文档，再决定是否物理搬迁：

```text
GameClient/
  Modules/
    ActionTimeline/
      Runtime/          # 数据、Runner、Process、服务契约
      Editor/           # 通用时间轴编辑与预览
      GameIntegration/  # Game.Framework/GamePlay/Editor 适配
      Tests/
    MAnimSystem/
      Runtime/
      Tests/
      Samples/
  ThirdParty/
    NPBehave/
      upstream source
      LICENSE.txt
      SOURCE.md         # URL、commit/tag、导入日期、修改说明
```

这只是目标职责图，不建议在编译失败和大量未提交修改存在时立即移动 500 余个资产文件。先补 asmdef 试点与引用验证，保持所有 meta，再分批移动；否则 SerializeReference 类型名、反射发现、Editor 菜单、测试引用和 Prefab 脚本 GUID 会同时进入风险面。

## 6. 初步根因合并

本批开始把 140 项发现从逐点问题合并为整改主题。当前至少存在七个稳定根因：

1. **执行边界缺失**：目录分层没有 asmdef、Runtime/Editor/Test 边界，导致文档依赖方向与编译事实不一致。
2. **生命周期与所有权不闭合**：资源句柄、池对象、订阅、异步操作、预览对象和静态服务缺少统一终点。
3. **时间域语义不唯一**：真实时间、玩法时间、实体时间、动画速度和固定 Tick 多处重复应用或各自解释倍率。
4. **错误结果不传播**：加载、初始化、保存和场景流程把“完成”当成“成功”，失败后仍推进状态。
5. **配置权威与事务不清**：JSON/SO/Luban/工作区多源并存，保存、Undo、回滚、冲突和迁移没有统一提交协议。
6. **自动化声明强于实际证据**：手工 MonoBehaviour 套件、静态规则和未执行测试被文档称为自动化或完成能力。
7. **交付基线缺失**：Build Settings、依赖身份、标准入口、Player 构建和性能场景尚未形成可重复链路。

后续 Backlog 会按这些根因合并重复问题，避免对同一生命周期或事务缺陷做十余个互相冲突的局部修补。

## 7. 整改顺序

1. 先处理 ENG-01、ENG-02，取得真实编译与 Player 边界证据。
2. 建立第三方清单并为 NPBehave 锚定精确来源；这是低成本、可独立完成的文档工作。
3. 隔离 MAnimSystem/NPBehave 的测试与样例编译面，把 MAnim 关键压力场景迁入可报告测试。
4. 把 ATEditor 在架构文档中重新定性为核心自研子系统，画出 Runtime、Editor、GameIntegration 依赖图。
5. 在编译恢复且序列化影响清单完成后，小范围试点 ATEditor Runtime/Editor/Test asmdef；通过后再决定物理目录迁移。

## 8. 覆盖与剩余进度

本批把 MAnimSystem 剩余 5 个样例/测试文件登记为静态审阅；ATEditor 剩余 164 个、NPBehave 剩余 56 个文件登记为边界审阅，明确表示完成所有权、结构与集成面扫描，并不表示逐行验证内部行为。至此 778 个源码文件均有明确审阅状态：443 个静态审阅、335 个局部/边界审阅、0 个待审阅。源码台账“无漏项”已经完成，但运行证据和综合方案仍未完成。

累计新增 ENG-138～140，共 140 项工程发现。

| 阶段 | 当前估算 | 剩余关键工作 |
| --- | ---: | --- |
| A 基线与范围 | 78% | 编译恢复后的测试发现、Player 与运行基线 |
| B Agent 规范 | 80% | 用真实新增动作/角色/UI 任务演练修订草案 |
| C 目录与架构 | 92% | 最终目标依赖图、程序集迁移顺序与 ADR |
| D 基础框架 | 90% | 重入、失败、压力和重启运行验证 |
| E 业务与独立模块 | 92% | 关键链路运行串联和修复后行为验证 |
| F 配置/资源/工具 | 84% | ATEditor 实际制作演练、Undo/双轨/预览运行验证 |
| G 测试/性能/交付 | 25% | EditMode、PlayMode、PC Player、Profiler 与持续运行 |
| H 综合方案 | 58% | 根因映射、优先级 Backlog、目标架构、Demo 展示与验收矩阵 |

按完成条件综合估算，完整评估约完成 84%～87%，剩余约 13%～16%。下一批进入综合收敛：把 140 项发现按根因、前置依赖和展示价值合并成可执行 Backlog，给出目标架构与分批迁移方案。静态评估能够继续完成；测试、Player 和性能部分仍需先修复 ENG-01，而当前授权仅为评估，因此不会擅自修改生产代码。
