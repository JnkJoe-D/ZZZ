# 第九批评估：目录、程序集边界与 MAnimSystem

日期：2026-10-14。本批覆盖 GameClient 源码的物理目录、默认程序集归属、显式命名空间依赖、序列化对程序集名的约束，以及 MAnimSystem 核心运行时代码。未修改生产代码、asmdef、资产或目录。

## 1. 核心诉求与结论

当前 `0_Framework / 1_GamePlay / 2_Presentation / App` 的阅读顺序清楚，Gameplay 没有直接引用 Presentation 具体实现，已有分层具备保留价值。但这些边界只存在于目录、命名空间和约定中：GameClient 没有 asmdef，579 个运行时文件一起编译进 `Assembly-CSharp`。错误方向的引用、编辑器残留和测试脚本进入发布程序集，都无法由编译器阻止。

不能立即给所有目录增加 asmdef。当前 259 个资产有 3994 条 `SerializeReference` 类型记录指向 `Assembly-CSharp`，其中 3392 条属于 ATEditor 类型、602 条属于 Gameplay 类型。先拆 ATEditor 或 Gameplay 会改变程序集限定类型名，必须配套迁移与缺失类型验证。

推荐先把不承载现有 managed-reference 类型的 MAnimSystem 作为程序集试点，同时清理其运行时样例边界和两个确定性 API 问题。待编译、资产反序列化和 Player 基线成立后，再拆 Framework、网络、生成代码、Gameplay、Presentation 和 Editor 工具。

## 2. 现状与证据边界

`evidence/source-boundary-inventory.json` 以路径和显式 `using` 做静态盘点，不是编译器生成的完整依赖图；同命名空间、完全限定名、反射和序列化引用可能不出现在边表中。

| 目录 | 文件 | 运行时默认程序集 | 编辑器默认程序集 | 代码行 |
| --- | ---: | ---: | ---: | ---: |
| 0_Framework | 55 | 54 | 1 | 7144 |
| 1_GamePlay | 245 | 244 | 1 | 23787 |
| 2_Presentation | 58 | 58 | 0 | 8324 |
| App | 2 | 2 | 0 | 418 |
| Dependencies | 286 | 177 | 109 | 38957 |
| Generate | 44 | 44 | 0 | 16431 |
| Tests | 21 | 0 | 21 | 4503 |

Assets 下只有三个 asmdef：PlayMode 测试和 lilToon 两个程序集；GameClient 内没有 asmdef/asmref。路径规则发现 12 个明确的测试/样例脚本、共 2061 行，仍进入运行时默认程序集：Gameplay Debug/Test 6 个、Presentation UI/Test 1 个、MAnimSystem Sample/Test 5 个。`App/Test_Character` 是当前 Demo 入口，不能按名字机械排除；`RoleDebugHuD` 也应由构建配置决定是否保留。

显式依赖进一步证明目录名不能代表可独立包：Framework.Network 引用生成协议；ATEditor Runtime 引用 Framework 的 `SubclassSelector`，AnimationTrack 还引用生成配置；ATEditor Editor 有 Gameplay 预览进程；Presentation 的 HotUpdate 文件保留了未使用的 `Game.App` using。它们需要先整理真实边界，再启用编译约束。

## 3. 发现与整改建议

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-107 | P1 / 静态编译与序列化文本证实 | GameClient 全目录；259 个含 managed reference 的资产 | 579 个运行时文件共用 `Assembly-CSharp`，架构依赖没有编译约束；但 3994 条多态类型又把 ATEditor/Gameplay 锁定到该程序集名。直接批量加 asmdef 可能令动作轨道、路由窗口、触发器和条件反序列化为缺失类型 | 保存迁移前类型清单和代表资产快照；先对无 managed-reference 类型的模块做 asmdef 试点。涉及 ATEditor/Gameplay 时使用 Unity 内缺失类型 API、明确的类型/程序集迁移映射和一次性迁移器；逐资产比较类型、managedReferenceId、字段和 JSON/SO 一致性后再提交 |
| ENG-108 | P2 / 静态路径证实 | Gameplay/Debug/Test、Presentation/UI/Test、MAnimSystem/Sample 与 Test | 12 个明确测试/样例脚本共 2061 行进入 Player 编译单元。MAnimSystem 虽有 13 个带断言的场景协程用例，但不是 Test Framework 用例，当前测试发现不会运行它们；样例与产品 API 一起演进，无法作为 CI 门槛 | 把可自动化的 MAnim 场景行为迁入独立 PlayMode 测试程序集；纯示例进入 Samples 或仅 Editor/`UNITY_INCLUDE_TESTS` 的程序集。DemoBootstrap、调试 HUD 和测试组件分别用构建配置表达，干净 Player 的脚本清单不含测试 MonoBehaviour |
| ENG-109 | P2 / 静态确定，当前资产未启用 Mask | AnimLayer.cs:70-78；ProcessContext.cs:128-170 | `Mask` 在空值读取或赋空时创建新的原生 `AvatarMask`，但 AnimLayer 销毁时没有释放。第一次 Push/Pop Mask 会把临时对象变为层状态，反复销毁/重建动画图可能累计对象。当前 184 个时间轴 AnimationClip 的 overrideMask 均为空，因此现 Demo 链路未触发 | 无 Mask 时返回 null，并确认 AnimationLayerMixer 对清除 Mask 的期望语义；若必须创建运行时 Mask，记录所有权并在 Layer.Destroy 释放。用反复启用/禁用 AnimComponent 和 Push/Pop Mask 的 PlayMode 测试检查 AvatarMask 数量回到基线 |
| ENG-110 | P3 / 静态确定，生产调用未发现 | AnimLayer.cs:388-397 | `GetAnimState` 对 `_states[i] as AnimState` 的结果直接访问 `.Clip`。当列表包含 BlendTree 状态时调用会抛 NullReferenceException；当前没有生产调用方，但公开 API 契约不安全 | 改为模式匹配后比较 Clip，或删除与 `GetState` 重复且无人使用的 API。测试先播放 BlendTree 再查询任意 Clip，方法应返回 null/匹配状态而不抛异常 |
| ENG-111 | P3 / 静态确定，当前只在样例/测试使用 | BlendTree2DState.cs:197-252 | 每次参数变更后的 `ApplyWeights` 都创建 `float[count]`。示例按帧更新参数，正式接入移动 BlendTree 后会产生持续托管分配；当前生产玩法未调用 2D BlendTree | 将权重缓冲随 children 数量复用，或在一次循环中采用无数组算法；用 PlayMode/Profiler 连续更新参数 10 秒，稳态 `GC.Alloc` 为 0，并保持权重和为 1、精确点只命中一个子项 |

ENG-107 是对第一批 ENG-16 的量化深化：前者记录具体迁移风险与实施门槛，ENG-16 仍保留“文档分层没有编译边界”的总体结论。

## 4. 变化点与约束

确定会变化的是角色、动作、配置、编辑器扩展和表现模块。基础事件、时间、资源、日志与动画播放核心应相对稳定；生成代码由 schema/生成器变化，不应和手写逻辑混在同一所有权中。

硬约束包括：现有 Prefab/场景脚本通过 GUID 绑定；SerializeReference 保存程序集、命名空间和类名；ATEditor 同时维护 SO/JSON；反射注册和 IL2CPP 剥离需要显式验证；当前工作树未提交且 Unity 编译被 ENG-01 阻塞。拆程序集不能与大规模目录移动、类型重命名和数据迁移放进同一批。

## 5. 目标边界与依赖方向

建议的逻辑目标如下，名称是目标职责，不要求立即移动所有物理目录：

```mermaid
flowchart TD
    App[ZZZ.App<br/>组合根与启动流程] --> Presentation[ZZZ.Presentation]
    App --> Gameplay[ZZZ.Gameplay]
    App --> Network[ZZZ.Network]
    Presentation --> Gameplay
    Presentation --> Foundation[ZZZ.Foundation]
    Gameplay --> Foundation
    Gameplay --> AT[ZZZ.ActionTimeline.Runtime]
    Gameplay --> MAnim[ZZZ.MAnimSystem]
    Gameplay --> AI[NPBehave]
    Gameplay --> Config[ZZZ.Generated.Config]
    Network --> Foundation
    Network --> Protocol[ZZZ.Generated.Protocol]
    AT --> Authoring[ZZZ.Authoring.Contracts]
    Tools[ZZZ.EditorTools] --> App
    Tools --> Presentation
    Tools --> Gameplay
    Tools --> AT
```

- `Foundation`：事件、时间、池、日志、通用配置接口及少量稳定属性；不含具体游戏协议。
- `Network`：TCP/UDP、消息调度、重连和心跳；可以依赖生成协议，避免反向污染 Foundation。
- `Authoring.Contracts`：若 ATEditor 确实需要 `SubclassSelector` 等编辑/序列化契约，将其放在小而稳定的共享层；不要让通用时间轴依赖整个 Framework。
- `Gameplay`：权威战斗、实体、动作路由、AI、队伍；依赖 Timeline/MAnim/配置，不依赖 UI/VFX 具体类。
- `Presentation`：UI、相机、VFX 和角色表现适配；可消费 Gameplay 契约与事件。
- `App`：唯一组合根，选择正式或 Demo 配置并统一初始化/关闭。
- `Generated`、第三方库和自研中间件分别管理；生成代码不手工改，第三方代码不计入自研架构质量覆盖率。

## 6. 方案比较

方案 A 是立即在六个顶层目录各放一个 asmdef。它改动少，却会形成错误边界：Framework 仍依赖协议，ATEditor 仍依赖 Framework/配置，Presentation 还残留 App 引用；更严重的是会一次改变 3994 条 managed reference 的程序集身份。不采用。

方案 B 是分阶段试点。先恢复编译和资产基线；第一步只隔离 MAnimSystem，第二步拆生成协议/配置与 Network/Foundation，第三步整理 Editor/Tests，最后才迁移承载多态数据的 ATEditor 和 Gameplay。每一步都能单独编译、反序列化和回滚。推荐该方案。

方案 C 是保持默认程序集，只用架构测试约束 namespace。它可以作为迁移期保护，但无法减少编译影响、隔离 Editor/Runtime 或阻止完全限定名/反射越界，不能作为最终状态。

## 7. 原则与模式取舍

- 用程序集落实依赖倒置和模块所有权，收益是错误引用在编译期暴露；代价是显式引用、反射保留和序列化迁移成本。
- MAnimSystem 适合作为试点，因为核心 API 自包含，玩法通过 ATAnimationHandler 适配；这符合 Adapter 的真实使用场景。
- ATEditor 不是当前意义上的独立第三方依赖，它包含 ZZZ 特有路由、配置和编辑器预览连接。先承认并命名这层耦合，再决定抽取通用 Timeline Core 与 ZZZ 扩展；不要为了“通用”复制一套抽象。
- 测试程序集按行为边界建立，不为每个类创建独立程序集。目标是隔离发布内容和缩小回归范围。

## 8. Unity 专属风险

Unity 用 asmdef 的显式引用定义程序集依赖，并建议按 Runtime、Editor、Tests 分开组织：[Unity 2022.3 程序集定义与包](https://docs.unity3d.com/cn/2022.3/Manual/cus-asmdef.html)、[Assembly Definition 属性](https://docs.unity3d.com/ja/2022.3/Manual/class-AssemblyDefinitionImporter.html)。项目应使用 GUID 引用 asmdef，降低后续程序集改名对引用文件的影响。

`SerializeReference` 用于多态托管对象；类型不可用时 Unity 会把实例置空但保留序列化信息，并提供缺失类型检测 API：[Unity 2022.3 SerializeReference](https://docs.unity3d.com/kr/2022.3/ScriptReference/SerializeReference.html)。这正是 ATEditor/Gameplay 拆分必须先做迁移演练的原因。

MonoBehaviour/ScriptableObject 的脚本 GUID 稳定不代表 managed reference 也自动安全。加入 asmdef、移动公开 API 和重命名程序集都属于需要验证的兼容性变化；Unity 也把移动公开 API、程序集改名视为破坏性变化：[Unity 程序集版本兼容说明](https://docs.unity3d.com/cn/2022.3/Manual/upm-semver.html)。

## 9. 推荐实施顺序

1. 修复 ENG-01，建立 Unity 编译、EditMode、PlayMode 和代表资产反序列化基线。
2. 新增只读校验：列出缺失 managed reference、类型/程序集分布、反射注册结果和 Player 脚本清单。
3. 清理 MAnimSystem 的 ENG-109/110/111，把 13 个行为场景中关键用例转为 PlayMode 测试，再试点 `ZZZ.MAnimSystem` asmdef。
4. 将明确测试/样例移出运行时发布程序集；保留 DemoBootstrap，但通过构建配置选择入口。
5. 拆 `Generated.Config`、`Generated.Protocol` 和 `Network`，随后形成不依赖游戏协议的 Foundation。
6. 建立 EditorTools 与 Tests 程序集；处理 HotUpdate 中未使用的 App 引用及编辑器预览依赖。
7. 最后迁移 ATEditor Runtime 与 Gameplay。先做代表资产，再批量迁移 259 个资产；迁移完成前不删除旧映射或备份。

## 10. 验收与完成状态

本批已静态覆盖 MAnimSystem 七个核心文件，并建立 711 个 GameClient 文件的编译边界清单。尚未把 `using` 统计当成完整依赖图，也没有创建 asmdef、移动目录或重写 serialized asset。

每个程序集迁移批次至少要求：Unity 无编译错误；当前 Test_Player 所有 Prefab/场景脚本有效；缺失 managed-reference 数量不增加且最终为零；代表动作 SO/JSON 打开、保存、播放一致；Editor 工具可用；Windows Player 构建并运行；反射注册在 IL2CPP/剥离设置下仍能发现必要类型。只有这些证据成立，才能把目录约定升级为可靠的工业化模块边界。
