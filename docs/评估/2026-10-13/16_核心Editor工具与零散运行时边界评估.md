# 第十四批评估：核心 Editor 工具与零散运行时边界

日期：2026-10-14。本批收口此前待审阅的 44 个核心自研文件：42 个 Editor 工具、Framework 的 MsgId 和 Presentation 的 CrossFlashTester。重点检查动作配置与过渡工作台、校验窗口、工作台映射、动画/FBX/UI 工具、PropertyDrawer、行为树 Inspector、路径解析和测试表现入口。未修改生产代码或资产；Unity 编译仍受 ENG-01 阻断，本批结论均为静态证据。

## 1. 核心结论

核心自研源码现已全部至少完成静态或边界审阅。Editor 工具已经覆盖角色动作拓扑、路由约束、时间轴窗口、配表映射、双轨绑定、动画预览和批量导入等关键制作需求，功能广度适合作为求职 Demo 的工程展示。多个工具也正确使用 SerializedObject、Undo、PreviewRenderUtility Dispose 和批量导入 finally，说明已有较好的编辑器工程意识。

本批新增八项问题。最重要的是动作过渡工作台把预览交互直接写入资产，却没有 Undo 或取消语义，界面上的“保存”并不是提交边界。其余问题集中在工具宣称与实际行为不一致：CrossFlash 固定进度预览未使用进度值；动作映射的改名失败不会回滚且批量 ID 修改不可撤销；贪心映射并非全局最优，可能把已有资产判成缺失；动画合并不约束项目内路径和冲突；UI 自动绑定可能生成重复或缺失字段；行为树 Inspector 未闭合临时 Editor 生命周期；JSON-only 动作的 SO 推导绕过了统一路径解析器。

## 2. 范围与证据边界

| 范围 | 核实结果 |
| --- | --- |
| Action/Role Inspector | ActionConfig、ActionRouteSet、RoleConfig、ActionRouteDrawer 和通用 PropertyDrawer 完成静态审阅 |
| 动作过渡工具 | WorkbenchWindow、PreviewPlayer、PreviewViewport、TimelineDrawer、MiniSlider、ClipInfoExtractor、WorkspaceService 完成静态审阅 |
| 校验工具 | ActionTimelineWindowValidator 与 RouteWindowValidator 完成静态审阅；前者只读导出报告，后者修复操作已使用 Undo |
| Workbench | 剩余模型、Luban 角色源、映射诊断、主窗口与五个视图完成静态审阅 |
| 通用工具 | FBX 前缀/导入、动画合并、骨骼姿态、UI 自动绑定、ShaderGUI 和 CrossFlash Inspector 完成静态审阅 |
| 零散运行时 | MsgId 与 CrossFlashTester 完成静态审阅；CrossFlashTester 当前挂接于 Test_UI 场景 |
| 当前动作资产 | 未发现“仅 JSON、有 TimelineAsset 但 actionTimelineSO 为空”的 ActionConfig；ENG-137 是扩展路径缺陷，当前资产未触发 |
| 运行验证 | 未执行；ENG-01 仍阻断 Unity 编译、Editor 实际操作和 Test Framework |

本批完成的是源码与序列化引用审阅，没有点击执行会改资产的批量按钮。涉及 Undo、AssetDatabase、重导入、PreviewRenderUtility 和 URP RendererData 的结论仍需在隔离测试资产中验证，不能直接对用户现有资产演练。

## 3. 新增发现

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-130 | P2 / 静态确定，Test_UI 已挂接 | CrossFlashTester.cs:38-40、96-112、145-153；CrossFlashController.cs:70-104、183-190 | `_previewProgress` 只被 GUI 显示，从未写入控制器；常驻预览每帧 `Clear` 全局实例并重新生成一个 Duration=99999 的闪光。因此画面始终接近起点，滑条无效，还会清掉同场景其他系统触发的闪光 | 为测试实例保留专用句柄或槽位，并提供显式 `SetProgress/Evaluate`；只在参数或目标变化时更新，不清全局控制器。验证 0、0.12、0.5、1 四个固定进度以及其他闪光并存 |
| ENG-131 | P1 / 静态写入链确定 | ActionTransitionWorkbenchWindow.cs:348-446、1520-1621、1631-1711 | 滑条、开关和时间字段每次变化都调用 `PersistCurrentTransition`，直接 `SetTransition` 并 SetDirty；整个目录没有 Undo。所谓保存按钮随后才调用 SaveAssets，关闭窗口也不恢复。其他任意 SaveAssets 会把用户以为仍是预览的修改提交，且无法撤销 | 把预览草稿与资产分离；保存时一次 Undo.RecordObject 后提交，关闭/切换动作时提示保存或丢弃。若保留实时写入，至少每次交互建立合并 Undo 组并把按钮改为明确“写入磁盘”。验证修改→撤销、修改→关闭丢弃、修改→保存、切换资产四条路径 |
| ENG-132 | P2 / 静态确定 | ActionMappingDiagnosticService.cs:269-337 | 单项改名先修改 Action 内部 Name 并标脏，再调用 RenameAsset；文件重命名失败时返回 false，却留下内部名称变化。批量同步 ID 直接写字段，没有 Undo，而单项路径有 Undo，批量操作不可撤销且交互契约不一致 | 先验证目标名和冲突，再以一个 Undo 组提交内部字段与文件名；失败时恢复内存字段。批量 ID 同步记录所有目标并 CollapseUndoOperations。用重名冲突、只读资产和批量撤销验收 |
| ENG-133 | P2 / 算法静态确定，当前误配待数据演练 | ActionMappingDiagnosticService.cs:21-92、142-231；WorkbenchActionMappingView.cs:158-181 | 注释声称“全局最优”，实现却按单边得分降序贪心占用。一组局部最高配对可能抢走另一技能的唯一候选，使仍有可行一对一解的技能变成 NoMatch；界面随后允许为 NoMatch 批量生成新 Action，造成重复或串线 | 精确 ID/名称匹配先锁定，再对剩余候选使用最大权匹配或至少检测竞争与歧义，不把有竞争候选的条目归为 NoMatch。以分数矩阵 A-X=100、A-Y=99、B-X=98 验证最终匹配覆盖两项，并要求歧义人工确认 |
| ENG-134 | P2 / 静态确定 | AnimationClipMergeTool.cs:118-132、356-419 | 浏览器允许选择 Assets 外目录，文本框也没有项目路径校验；随后仍把绝对路径交给 AssetDatabase.CreateAsset。输出文件名未清理、未检查同名资产，批量中一次冲突可中断后续项，成功计数也没有基于可重新加载的资产确认 | 输出限定为有效 Assets 目录，使用 AssetDatabase.GenerateUniqueAssetPath 或显式覆盖/跳过策略；逐项记录 Created/Skipped/Failed，并以 LoadAssetAtPath 回读确认。验证外部目录、非法文件名、同批重名和已有文件 |
| ENG-135 | P2 / 静态确定 | UiAutoBindWindow.cs:382-447、474-551 | 每个 GameObject 找到第一个勾选组件后立即 break，多组件节点只生成一项；字段名仅由对象名做少量替换，层级中同名对象会生成重复字段，路径中的引号和反斜杠也没有 C# 转义。复制出的代码可能缺绑定或无法编译 | 用稳定层级路径和组件类型生成唯一字段名，收集所有勾选组件；通过标识符与字符串转义器生成代码，并在复制前显示重复/非法诊断。以同名节点、多组件节点、引号名称和 TMP/UGUI 混合层级验收编译与绑定 |
| ENG-136 | P3 / 静态生命周期确定 | InspectorViewr.cs:13-34；TreeNodeEditor.cs:447、472 | `UpdateSelection` 先 Clear，nodeView 为 null 时直接返回，旧 Editor 在 DestroyImmediate 之前被跳过；VisualElement 也没有 DetachFromPanel 清理。取消选择、删除节点或关闭窗口会让临时 Editor 持有旧节点，直到下次选择或域重载 | 把旧 Editor 销毁放在空值判断之前，并在 DetachFromPanel/Dispose 再清理；重复选择、取消、删除节点和开关窗口后 Editor 实例及目标引用回到基线 |
| ENG-137 | P2 / 静态确定，当前资产未触发 | ActionClipInfoExtractor.cs:84-99；WorkbenchPathResolver.cs:398-453 | JSON-only Action 的 SO 回退通过 `assetPath.Replace(".json", ".asset")` 在 JSON 原目录寻找，而项目双轨 SO 位于另一根目录；项目已有统一的 counterpart resolver，此处没有使用。新增或迁移中的单轨资产会在过渡工作台显示无动画/默认时长 | 使用 WorkbenchPathResolver 的双轨推导，并在多候选或不存在时返回明确诊断；构造 JSON-only、SO-only、双轨和非标准根目录四种资产验证提取结果 |

ENG-131 直接影响策划调参资产，应与既有 ENG-52～54、63～65 一起进入第一阶段编辑器数据安全整改。ENG-132～135 影响批量生产可信度；这些工具在现场演示前至少需要隔离资产上的失败与撤销演练。

## 4. 保留项与非问题

- ActionConfig、RoleConfig 和多数 Drawer 通过 SerializedObject 修改字段，普通 Inspector 编辑具有 Unity 原生 Undo/多对象编辑基础。
- RouteWindowValidator 的单项和批量修复会先记录 Undo，并在修改后 SetDirty；本批未发现它删除或移动资产。
- ActionTimelineWindowValidator 只读取 Action/Timeline 并导出 Markdown，不提供自动修改按钮，风险低于修复型工具。
- ActionTransitionPreviewViewport 在替换 Prefab 和 Dispose 时销毁预览实例、销毁 PlayableGraph 并 Cleanup PreviewRenderUtility，预览资源主生命周期闭合。
- FBXPrefixRenamer 使用 AssetDatabase.RenameAsset，GUID 会随资产移动保留；批处理也在 finally 外正确结束 StartAssetEditing。缺少撤销属于可用性限制，本批不单列高等级缺陷。
- SkeletonPoseCopier 会对全部目标 Transform 记录 Undo；按骨骼名称映射在存在重名骨骼时只取首项，适合作为人工修复工具，但不应当作通用骨架迁移器。
- WorkbenchPathResolver 提供路径穿越检查，配置校验器和 ChangePlanner 已在写入前消费；Resolver 的纯拼接方法本身不执行校验，需要继续保持“解析不等于授权写入”的调用约束。
- MsgId 中只有 Heartbeat、Error、Login、Register、Reconnect 等少量 ID 有当前调用方，其余更像旧网络原型目录。手工同步服务端的演进风险已归入 ENG-16 的网络边界整改，本批不重复编号。

## 5. 变化点与约束

编辑器工具是本 Demo 区别于普通玩法复刻的主要展示点，其标准应高于“按钮能跑”：用户必须知道修改何时进入资产、失败后是否回滚、能否撤销、批量结果是否真实、诊断是否存在歧义。工具直接操作 ScriptableObject、Importer 和 AssetDatabase，错误会长期进入版本库，不能靠重启场景恢复。

动作时间轴存在 JSON/SO 双轨，所有工具必须使用同一套路径解析、权威来源和保存结果。角色/技能映射属于高风险半自动决策：精确关系可以自动提交，模糊或竞争关系应该可解释并交给人确认。

## 6. 方案与取舍

动作过渡工作台最小方案是打开时复制 TransitionTable 为草稿，预览只修改草稿，保存时用一个 Undo 组写回；结构方案是所有编辑器共用可提交的编辑会话，统一处理双轨、Dirty、冲突和关闭提示。现有 ATEditor 已有草稿/保存概念，建议先抽取轻量会话契约供两个工具复用，避免各自再造 Save 按钮。

动作映射无需立刻引入复杂通用优化库。先锁定 ID 全等和规范名称全等，再检测一个 Action 被多个 Skill 竞争的情况；只有剩余规模确实较大时再实现最大权二分匹配。任何低置信度结果都只给建议，不直接进入“缺失并生成”。

代码生成工具可继续复制片段到剪贴板，但必须先生成结构化 Binding 条目并做唯一性/转义校验。动画合并同样应复用 Workbench 的路径与冲突策略，而不是另维护一套无校验输出逻辑。

## 7. 原则与模式评估

- “保存”必须是可观察的提交边界。预览状态、内存脏状态和磁盘持久化不能用同一个对象隐式混合。
- Undo 是 Editor 工具的事务入口；批量修改应作为一个可撤销组，而不是因为性能优化绕过历史记录。
- 自动匹配应优先保证确定性和可解释性。算法名称不能超出实际保证，歧义要成为一等结果。
- 生成代码前需要先验证标识符唯一性、字符串转义和目标 API；字符串拼接不能代替代码模型。
- 路径解析、冲突策略和结果报告是跨工具基础能力，多个窗口各自实现会产生不同失败语义。
- 临时 UnityEngine.Object 也需要明确释放；EditorWindow 关闭和选择清空都是生命周期终点。

## 8. Unity 专属验证

恢复编译后，应在隔离测试目录复制少量 Action、Timeline、FBX、AnimationClip 和 Prefab，再执行工具操作。每项都验证 Undo、关闭窗口、重载域、SaveAssets、资产冲突、只读/失败路径和 GUID 保持；禁止直接用正式角色资产作为破坏性演练目标。

CrossFlashTester 应在 Test_UI 中同时触发业务闪光与固定预览，观察活跃槽位和材质数组。动作过渡工作台需要在一次会话中修改多个目标、撤销、丢弃、保存并重开核对。UI 绑定生成的片段至少要放进临时脚本编译一次。动画合并结果需核对曲线、事件、WrapMode、资产重载和同名策略。

## 9. 整改顺序

1. 先处理 ENG-131，并与 ENG-52～54、63～65 合并成“编辑会话与双轨提交”整改批次。
2. 处理 ENG-132、133，确保半自动映射不会误判缺失且单项/批量操作可撤销、失败可回滚。
3. 处理 ENG-134、135，形成统一路径/冲突/代码生成校验，再做一次代表性动画与 UI 内容生产演练。
4. ENG-130 在 CrossFlash 演示场景启用前修复；ENG-136、137 可随行为树与动作工具维护批次处理。
5. 工具静态修复完成后执行隔离 Editor 演练，再把稳定步骤写入项目 skill/workflow。

## 10. 覆盖与剩余进度

本批将此前待审阅的 44 个核心自研文件登记为静态审阅：Editor 42、Framework Network 1、Presentation VFX 1。累计新增 ENG-130～137，共 137 项工程发现。

当前 778 个源码文件中，438 个静态审阅、115 个局部/边界审阅、225 个待审阅，原始触达率为 71.1%。排除 Dependencies 与 Generate 后，448 个核心自研文件中 400 个静态审阅、48 个局部/边界审阅、0 个待审阅：核心自研触达率 100%，其中完整静态审阅占 89.3%。剩余 225 个待审阅文件全部位于 Dependencies：ATEditor 164、NPBehave 56、MAnimSystem 5。

| 阶段 | 当前估算 | 剩余关键工作 |
| --- | ---: | --- |
| A 基线与范围 | 75% | 编译恢复后的测试发现、Player 与运行基线 |
| B Agent 规范 | 80% | 以真实新增动作/角色/UI 任务演练修订草案 |
| C 目录与架构 | 86% | Dependencies 集成边界和最终依赖迁移图 |
| D 基础框架 | 90% | 重入、失败和压力运行验证 |
| E 业务与独立模块 | 92% | 运行串联和关键修复后的行为验证 |
| F 配置/资源/工具 | 78% | ATEditor/NPBehave 内部扩展点抽查与真实内容生产演练 |
| G 测试/性能/交付 | 25% | EditMode、PlayMode、PC 构建、Profiler 与长时间残留仍未执行 |
| H 综合方案 | 45% | 根因合并、目标架构、整改 Backlog、Demo 展示与验收矩阵 |

按完成条件综合估算，完整评估约完成 80%～84%，剩余约 16%～20%。下一批不需要机械逐行审查所有第三方源码，而是按项目实际修改面和集成入口深审 ATEditor、NPBehave、MAnimSystem 的所有权、扩展点、版本归属与可替换边界，并把 137 项发现合并为根因与分批整改 Backlog。运行证据仍必须先处理 ENG-01；在用户当前仅授权评估的范围内，本批没有修改该编译错误。
