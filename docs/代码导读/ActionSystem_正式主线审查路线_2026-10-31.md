# ActionSystem 正式主线阅读与审查路线

更新：2026-11-12。原阅读路线保留；新增由Codex完成的[正式主线工程审查报告](D:/Unity/ZZZ/docs/审查/2026-11-12/正式主线工程审查.md)与[覆盖记录](D:/Unity/ZZZ/docs/审查/2026-11-12/覆盖记录.json)。五条主要调用链及400份登记源码的静态审查补核已收尾，续审后55项发现本轮均未修复；不是全项目逐文件审查完成证明。本轮未编译或运行测试。此前正式场景回归3/3通过是独立历史证据，Player构建、跨项目导出、性能及完整编辑器交互未验收。

续审1已补查运行时片段、业务Handler、生成物／Buff、MAnim和时间轴编辑操作；续审2又补预览／撤销、工作台壳与公共存储、输入编辑上下文。续审3补查导入／批量映射、具体Drawer和轨道注册。续审4补查工作区配置管理、过渡采样与绘制关键路径及视觉／相机／VFX面板。续审5补查命中／移动／预警Drawer、输入配置选择器及部分服务契约。续审6补查路由集Inspector、正式资产校验／工作区、轨道复制和服务接口。续审7补齐片段数据、坐标／绘制、样式／语言辅助及部分业务读取缺口。续审8补正式启动、服务、移动／切人及命中运行时，新增ASR-46。续审9补齐输入编辑器、动作Inspector、HitEffect窗口及公共工作区辅助代码，未新增确定问题。续审10补工作区设置／模块与过渡辅助，新增ASR-47／48。续审11补齐过渡工作台主窗口、ATEditor主窗口／状态及工具栏，新增ASR-49。续审12补齐时间轴／轨道列表及7份Drawer，新增ASR-50—52并补充ASR-28。续审13补齐最后8份文件，新增ASR-53—55并补充ASR-28／52。400份登记源码的未截断读取记录全部闭合。本次静态审查收尾；后续按报告A—F分批整改，优先保护资产保存，再修时间与生命周期契约；本阅读路线不授权自动整改或测试。

## 1. 范围与读法

以 [Assets/Scenes/ActionDemo.unity](D:/Unity/ZZZ/Assets/Scenes/ActionDemo.unity) 当前实际装配为起点，覆盖正式业务接入、通用 ActionSystem、ATEditor 自研底层及对应编辑器。原业务的实体、战斗、移动、队伍、AI、表现和基础服务按实际调用补齐，不因为代码较旧就跳过。

排除 `Assets/Test/**`、`Assets/GameClient/Tests/**`、包内 `Test/Tests/Samples/Sample`、Debug 演示入口、样例制作脚本及第三方插件。即使验收测试验证的是正式场景，也不在这次人工读码范围。文件位于 GameClient 并不能证明它是正式主线。

下文路径缩写：

| 缩写 | 实际目录 |
| --- | --- |
| APP | `Assets/GameClient/App` |
| GI | `Assets/GameClient/1_GamePlay/ActionSystemIntegration` |
| GP | `Assets/GameClient/1_GamePlay` |
| AS | `Assets/GameClient/Dependencies/ActionSystem` |
| AT | `Assets/GameClient/Dependencies/ATEditor` |
| FW | `Assets/GameClient/0_Framework` |
| VIEW | `Assets/GameClient/2_Presentation` |
| ED | `Assets/Editor` |

每轮先读“入口文件”，再顺着它调用的实现展开；同一模块的子文件最终仍要覆盖，但不在读启动入口时把所有分支同时打开。声明、调用、配置、运行状态四者一起核对，不能只看类名是否符合模式。

当前动作类型统一来自 `ActionSystem`；Game.GamePlay下的旧ActionController／ActionConfigAsset／ActionRoute已退役。`using AS = global::ActionSystem`及文件内的类型别名只是书写方式，不是兼容壳。注意 `ATEditor.AnimationClip` 时间轴片段数据与 `UnityEngine.AnimationClip` 动画资源仍是不同类型。

## 2. 先读九个入口，建立全貌

这一遍只看职责、主要字段和关键方法，不逐行钻算法。

| 顺序 | 文件 | 先看什么 |
| --- | --- | --- |
| 1 | [APP/ActionDemoBootstrap.cs](D:/Unity/ZZZ/Assets/GameClient/App/ActionDemoBootstrap.cs) | InitializeSequence、SpawnRoutine、Shutdown：哪些旧业务服务继续复用，Host和队伍动作端口何时安装 |
| 2 | [GI/Role/ActionRoleEntity.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Role/ActionRoleEntity.cs) | 新角色替换了哪些装配钩子；谁持有Player、Bridge、业务服务；谁Tick和关闭 |
| 3 | [AS/Runtime/ActionSystemHost.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/ActionSystemHost.cs) | 一个总控、共享输入源、预加载会话和Player注册表分别负责什么 |
| 4 | [AS/Runtime/ActionSystemPlayer.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/ActionSystemPlayer.cs) | InitializeAsync、InitializeCoreAsync、Tick、Shutdown；Director和Controller怎样自动装配 |
| 5 | [AS/Runtime/ActionController.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/ActionController.cs) | SubmitInput／RequestAction／SignalEvent、Tick、执行与结束分支；它是通用动作运行的组织入口 |
| 6 | [AS/Runtime/Playback/ATEditorPlaybackAdapter.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Playback/ATEditorPlaybackAdapter.cs) | 动作会话如何翻译成时间轴播放请求，怎样接回播放通知 |
| 7 | [AT/Extensions/Unity/Runtime/ActionDirector.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Extensions/Unity/Runtime/ActionDirector.cs) | 准备后的时间轴、默认服务、外部覆盖、播放参数和通知怎样装配 |
| 8 | [AT/Runtime/Playback/Core/ActionRunner.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Runtime/Playback/Core/ActionRunner.cs) | 时间轴如何推进Clip对应的Process，何时完成、打断、Seek和清理 |
| 9 | [GI/Timeline/TimelineServices.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Timeline/TimelineServices.cs) | 哪些服务用ATEditor默认实现，哪些必须通过业务Handler接入 |

初读时把 [GI/ActorActionBridge.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActorActionBridge.cs) 标成第二遍重点：它服务业务的受击／AI等外部请求及回执；正常输入路由不需要每次先绕过这个Bridge。

```mermaid
flowchart TD
    Boot[ActionDemoBootstrap] --> Host[ActionSystemHost]
    Boot --> Team[TeamManager + PartyActionAccess]
    Team --> Role[ActionRoleEntity]
    Role --> Player[ActionSystemPlayer]
    Host -->|共享输入来源 / 资源准备| Player
    Player --> Controller[ActionSystem.ActionController]
    Controller --> Routing[窗口 / 候选 / 裁决 / 提交操作 / 执行目标]
    Controller --> Adapter[ATEditorPlaybackAdapter]
    Adapter --> Director[ActionDirector]
    Director --> Runner[ActionRunner + ProcessContext]
    Runner --> Process[各类 Runtime Process]
    Role --> Services[ActionServices / TimelineServices]
    Services -->|业务服务覆盖| Director
    Process --> Default[ATEditor默认能力]
    Process --> Gameplay[战斗 / 属性 / 移动 / 相机等原业务能力]
    External[受击 / AI / 支援等业务请求] --> Bridge[ActorActionBridge]
    Bridge --> Controller
```

这是职责与主要调用示意；Tick顺序、异步完成时机和释放顺序要在后续各轮读实现，不能由箭头自行推断。

## 3. 运行时按八轮深入

### R01：装配、生命周期、时间与资源准备

**入口：** 上述 Bootstrap、Host、Player、ActionRoleEntity，再读 [GI/Monster/ActionMonsterEntity.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Monster/ActionMonsterEntity.cs)。

**展开：**

- [GI/ActionCatalog.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActionCatalog.cs)、[AS/Runtime/Config/ActionDependencyCollector.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Config/ActionDependencyCollector.cs)：业务外部动作入口与通用静态动作图收集分工。
- [AT/Runtime/Loading/TimelinePreparationSession.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Runtime/Loading/TimelinePreparationSession.cs)、`CachedAssetLoader.cs`、`ResourcesAssetLoader.cs`；[GP/ATAdapters/ATAssetLoader.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ATAdapters/ATAssetLoader.cs)：准备副本、共享任务、资源加载与项目资源桥。
- [AS/Runtime/ActionPlayerInitializationOptions.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/ActionPlayerInitializationOptions.cs)、`ActionSystemConfig.cs`；[GI/PartyActionAccess.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/PartyActionAccess.cs)中的预加载部分。
- [GP/Entity/CharacterEntity.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Entity/CharacterEntity.cs)、`RoleEntity.cs`、`MonsterEntity.cs`的初始化／Tick／销毁；沿时钟调用读 [GP/Time/TimeManager.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Time/TimeManager.cs)、[FW/Time/FrameworkTimeManager.cs](D:/Unity/ZZZ/Assets/GameClient/0_Framework/Time/FrameworkTimeManager.cs)、`TimeClock.cs`，沿资源桥读 [FW/Resource/ResourceManager.cs](D:/Unity/ZZZ/Assets/GameClient/0_Framework/Resource/ResourceManager.cs)。

**这一轮必须弄明白：** 三个初始化任务各自保证什么；Actor、Player、Controller和播放会话各有多久的生命周期；每个dt属于哪个时间域；一个实例销毁为何不应取消另一个实例的共享预加载；重复进场／回池后哪些状态重新创建。

### R02：配置模型与运行状态

**入口：** [AS/Runtime/Config/ActionConfigAsset.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Config/ActionConfigAsset.cs)、`ActionRoute.cs`、`ActionRouteSetAsset.cs`、`ActionTransitionTable.cs`。

**展开：** 同目录的 `RouteTriggers.cs`、`RouteExecutionTarget.cs`、`IRouteCommitOperation.cs`、`EventDefinition.cs`；[AS/Runtime/Playback/ActionSession.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Playback/ActionSession.cs)、Routing中的请求／结果模型；`GP/Config/Character`中的正式角色、怪物、受击、步态、失衡配置。

**这一轮必须弄明白：** ActionConfigAsset、ATEditor.ActionTimeline、UnityEngine.AnimationClip是三个不同层次；根动作只在何处提供；动作／路由集／源动作过渡表如何关联；共享SO与每实例状态如何隔离；业务配置如何直接引用唯一的ActionSystem动作类型，外部动作入口怎样显式收集。

配合当前正式Ellen的一份待机动作、一份攻击动作、它们引用的RouteSet、过渡表和时间轴阅读。只打开正式资产，不用试点资产解释现状。无需把102个动作配置都先逐项审完。

### R03：真实输入到业务输入视图

**入口：** [AS/Runtime/Input/InputSystem/InputActionAdapter.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Input/InputSystem/InputActionAdapter.cs) → [AS/Runtime/Input/ActionInputRuntime.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Input/ActionInputRuntime.cs) → Controller.SubmitInput。

**展开：**

- [AS/Runtime/Input/InputSystem/InputBindingAsset.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Input/InputSystem/InputBindingAsset.cs)、`InputBindingCapabilities.cs`。
- `AS/Runtime/Input`中的 InputDefinition、InputSignal、InputPhysicalState、InputState、IActionInputSource、输入访问依赖与显示模型。
- Host.SwitchInputBindings；Player.InputEnabled、ConnectInput／DisconnectInput。
- [GI/Input/MovementInput.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Input/MovementInput.cs)、`ActionInputView.cs`、[GI/Conditions/InputConditions.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Conditions/InputConditions.cs)、`MovementConditions.cs`、`InputConditionRequirement.cs`。
- [GI/Generated/InputAccess.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Generated/InputAccess.cs)只核对生成身份与业务使用方式；细节同编辑器生成器一起看。

**这一轮必须弄明白：** 哪个数据表示物理按住，哪个表示Hold Interaction触发；谁采集一次并分发；原始向量与平滑／残留向量在哪里分开；禁用／切集怎样清除旧请求；业务扩展为什么不需要直接访问InputAction资产。

### R04：窗口、路由裁决与真正执行

**入口：** Controller的SubmitInput／RequestAction／SignalEvent和Tick。

**展开顺序：** [AS/Runtime/Routing/RouteWindowRouter.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Routing/RouteWindowRouter.cs)、`ActionWindowRouteTable.cs`、`BufferRouteWindowProcesser.cs` → `RouteResolver.cs` → `RouteArbitrator.cs` → `RouteExecutor.cs` → `RouteExecutionTracker.cs`、`ActionRequest.cs`、`RouteContext.cs`。再回看Config下触发策略、目标和提交操作接口。

业务接点读 `GI/Conditions`其余文件、`SkillRequirements.cs`、`SkillCostOperation.cs`、`CombatWarningOperation.cs`、`EventRouteTarget.cs`、`RouteEventReceiver.cs`、`RouteEventBindings.cs`，以及 [GP/Entity/ActionEventInfo.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Entity/ActionEventInfo.cs)、`ActionRouteEvents.cs`。

**这一轮必须弄明白：** 窗口开启时怎样收集路由；即时／延迟请求何时再检查；条件是否只读；胜出后费用何时提交；动作与事件目标怎样按配置排序执行；纯事件路由是否成立；动作启动失败和业务提交失败如何区分；完成回流为什么不是另一个路由重写入口。

这是核心正确性审查，建议独占一轮，不和一大批Inspector一起审。

### R05：播放会话、时间轴和Process

**入口：** [AS/Runtime/Playback/ActionSession.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Runtime/Playback/ActionSession.cs)、`ATEditorPlaybackAdapter.cs` → Director → Runner。

**展开：** [AT/Extensions/Unity/Runtime/TimelinePlaybackRequest.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Extensions/Unity/Runtime/TimelinePlaybackRequest.cs)、`TimelinePlaybackEvent.cs`、`DefaultHandlers/DirectorDefaultServices.cs`；`AT/Runtime/Playback/Core`的ProcessContext、ProcessFactory、ProcessBase、IProcess、ProcessBindingAttribute；`AT/Runtime/Data`的ActionTimeline、TrackBase、ClipBase、ActionAssetReference。

之后将 `AT/Runtime/Playback/Processes` 按“路由窗口→动画／位移→命中／事件→其余表现”分组，与对应Data/Clips、Data/Tracks、Interfaces/Service一起逐文件阅读，避免只审Handler却漏掉Process的进入退出条件。

**这一轮必须弄明白：** RequestId、Session、PlaybackId分别识别什么；过渡／起播时间／时间参数是否传递完整；循环、超帧、Seek、暂停、打断和重播的退出契约；哪些通知属于旧会话；一个共享时间轴为什么不会共享Process实例状态。

### R06：默认动画、运动、视听与业务覆盖

**入口：** DirectorDefaultServices与 [GI/Timeline/TimelineServices.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Timeline/TimelineServices.cs) 的服务选择。

**展开：**

- `AT/Extensions/Unity/Runtime/DefaultHandlers`中的DefaultAnimHandler、DefaultRootMotionHandler、DefaultVisualOffsetController、DefaultTransformHandler、DefaultTargetFinder、AnimatorRootMotionBridge。
- `AT/Extensions/MAnimSystem`的AnimComponent、AnimationGraphClock、StateBase、AnimState、AnimLayer、BlendTree实现；跳过Sample_AnimComponentUsage。
- [AT/Extensions/Unity/Runtime/ActionMotionBinding.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Extensions/Unity/Runtime/ActionMotionBinding.cs)；[AT/Runtime/Playback/Core/MotionWindowProcess.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Runtime/Playback/Core/MotionWindowProcess.cs)及运动／旋转／补偿Process。
- [GI/Timeline/TimelineTransformHandler.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Timeline/TimelineTransformHandler.cs)、`TimelineTargetFinder.cs`；[GP/Movement/MovementComponent.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Movement/MovementComponent.cs)及相关接口；[VIEW/Character/RolePresentationComponent.cs](D:/Unity/ZZZ/Assets/GameClient/2_Presentation/Character/RolePresentationComponent.cs)。
- DefaultVFXHandler、DefaultAudioHandler、ActionObjectPool，与各自Process及当前仍使用的业务音频／特效服务。

**这一轮必须弄明白：** 谁采样Animator，谁提交根运动；过滤与视觉补偿各改哪个Transform；重力、贴地为什么仍在业务Movement；倍速如何作用且不重复；默认服务与外部服务的所有权；停止后如何恢复模型姿态、音效与特效生命周期。

正式TimelineServices不再有useBuiltinMotion双轨开关。业务TimelineTransformHandler提供根运动采样与对齐方向，过滤／补偿由ATEditor默认实现负责；旧运动Handler回退已经移除。

### R07：命中、受击、招架与其他业务Handler

**入口：** 命中相关Runtime Process → [GP/ATAdapters/Service/ATHitHandler.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ATAdapters/Service/ATHitHandler.cs) → [GP/Combat/Pipeline/HitPipeline.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Combat/Pipeline/HitPipeline.cs) → 新受击组件 → [GI/ActorActionBridge.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActorActionBridge.cs) → Controller。

**展开：**

- 命中检测／目标解析接口和默认实现；[GP/ATAdapters/Service/ATAttackObservationHandler.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ATAdapters/Service/ATAttackObservationHandler.cs)中的目标解析；HitPipelineContext、MultiHitDriver及全部实际参与的Pipe。
- [GP/Config/Character/HitReactionConfig.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Config/Character/HitReactionConfig.cs)、原HitReactionComponent／RoleHitReactionComponent／MonsterHitReactionComponent；[GI/ActionRoleHitReactionComponent.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActionRoleHitReactionComponent.cs)、[GI/Monster/ActionMonsterHitReactionComponent.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Monster/ActionMonsterHitReactionComponent.cs)、`IActionHitReactionReceiver.cs`。
- [GP/Combat/ParryPreArbitrator.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Combat/ParryPreArbitrator.cs)、CombatWarningManager、AttackThreatSession；[GI/Timeline/TimelineParryWindowHandler.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Timeline/TimelineParryWindowHandler.cs)、TimelineAttackWarningHandler。
- `GI/Timeline`中的Buff／Spawn／Camera／Event Handler、PlaybackStateAccess；继续跟实际Buff容器、SpawnObjectManager与生成物、相机、十字闪光等消费者。

**这一轮必须弄明白：** 检测结果到配表效果在哪里绑定；伤害、打断力与基础＋Buff韧性怎样裁决；受击方向如何选动作；“接受请求”与“动作已开始”是否混淆；招架双方如何识别同一次攻击；片段结束／会话结束是否正确释放本次拥有的内容。

正式仍复用ATHitHandler、ATPhysicsHandler、ATCrossFlashHandler和ATAssetLoader，这些不能因路径里有ATAdapters就跳过；也不要把它们全部再重写进新模块。

### R08：队伍、AI及剩余正式业务消费者

**队伍线：** [GI/PartyActionAccess.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/PartyActionAccess.cs)、`GI/Party`全部文件 → [GP/Team/IPartyActionAccess.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Team/IPartyActionAccess.cs)、TeamManager、SwitchExecutor、RoleTeamContext、实际SwitchPipeline的其余Pipe、角色生成与摆位服务。

**怪物线：** [GI/Monster/ActionMonsterEntity.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Monster/ActionMonsterEntity.cs)、`MonsterActionAccess.cs` → [GP/Entity/Monster/IMonsterActionAccess.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/Entity/Monster/IMonsterActionAccess.cs) → MonsterManager → BehaviorTreeAsset／BTRunner／BehaviorTreeTranslator／TreeActionAgent → MonsterAttackTask／MonsterAttackSequenceTask、MonsterTacticalContext → 实际怪物FSMStates。

**横向补齐：** 正式实体的RuntimeData、属性解析／Buff、生成物、目标查询；[VIEW/UI/Modules/SkillKey/SkillBtnModule.cs](D:/Unity/ZZZ/Assets/GameClient/2_Presentation/UI/Modules/SkillKey/SkillBtnModule.cs)、KeyBindingDisplayConfigAsset、TeamCameraPresenter及实际角色表现消费者。沿调用补齐FW的时间、事件、资源、池与初始化关闭职责。

**这一轮必须弄明白：** 切人谁交接输入权，后台角色是否继续Tick；支援起播偏移和退场请求怎样绑定当前播放；AI意图与动作回执如何接轨；死亡／回池／复活后谁明确恢复根动作；UI、相机与FootIK等是否还依赖旧Domain／旧Controller。

这里核对的是现有旧业务与新系统的接点，不要求为动作系统重写属性、队伍、AI、UI或相机框架。共享模块发现独立问题时单列，不借读码自动扩成重构任务。

## 4. 编辑器分四轮，跟资产制作流程走

### E01：输入制作与代码生成

[AS/Editor/Input/ActionInputEditorWindow.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Editor/Input/ActionInputEditorWindow.cs) → ActionInputEditorSettings → InputBindingAssetEditor／InputDefinitionCatalog／InputAssetNamePopup → InputBindingValidation／InputAccessDependencyValidation → InputAccessCodeGenerator → InputEditorContext／InputRouteFieldDrawers。

审查重点：设置保存、共享SystemConfig、默认来源与单资产覆盖；Definition身份与生成成员身份；改名和删除后的访问行为；Tap/Held能力与阶段选项；新增／纳入资产目录；缓存失效与刷新。排除NativeInputSampleAssets。

### E02：动作、路由、过渡配置

[AS/Editor/ActionConfigAssetEditor.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Editor/ActionConfigAssetEditor.cs)、ActionRouteSetAssetEditor、ActionRouteDrawer → RouteImplementationDrawer／SelectionPopup／RouteWindowReferenceDrawer／RouteShowIfDrawer → ActionEditorSources → `AS/Editor/ActionTransitionWorkbench`全部正式工具代码。

审查重点：序列化多态类型与条件分类；类型选择面板；路由窗口来自当前时间轴；刷新时机；Undo／删除／复制；源动作过渡表与目标引用；预览与保存是否写入同一份配置。ActionSerializeReferenceSanitizer也必须审，不能把它当无关修复工具忽略。

### E03：工作区、数据源与资产工作台

[AS/Editor/Workbench/Core/WorkbenchWindow.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ActionSystem/Editor/Workbench/Core/WorkbenchWindow.cs) → WorkbenchContracts／WorkspaceDefinition／WorkspaceStore／WorkspaceSettingsPage → ActionWorkbenchModule／ActionWorkbenchSettings → ActionContentSource／ActionContentCatalog／JsonActionContentSourceAsset／ActionContentMapping → WorkbenchActionWorkspaceSource。

再读 [GI/Editor/FormalWorkspaces.cs](D:/Unity/ZZZ/Assets/GameClient/1_GamePlay/ActionSystemIntegration/Editor/FormalWorkspaces.cs)、FormalActionPaths、FormalActionValidation及数量／已知缺失基线；[ED/ActionConfig/RoleConfigAssetEditor.cs](D:/Unity/ZZZ/Assets/Editor/ActionConfig/RoleConfigAssetEditor.cs)的业务配置显示。

审查重点：通用壳与动作功能是否分离；工作区身份与Preview参数是否分开；数据源如何接入、按角色建立索引；ID／Name／文件名映射；批量修改前的计划、保存失败、Undo与刷新；正式项目路径是否被通用包写死。

旧业务Workbench、旧动作Inspector和旧过渡工作台已退役。`ED/Workspace`与 [ED/ActionTagOptions.cs](D:/Unity/ZZZ/Assets/Editor/ActionTagOptions.cs)仍被ATEditor实际使用，是保留的通用工作区／标签配置支持，应顺着ATEditor调用一起审查；不是旧动作播放回退。

### E04：ATEditor时间轴编辑与预览

[AT/Editor/ATEditorWindow.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Editor/ATEditorWindow.cs) → Core的ATEditorState／ATEditorEvents／TrackRegistry → Views → Drawers/Base → 按正式Clip类型逐组读Drawers/Impl与Cards；再读 [AT/Editor/Playback/ATEditorWindow.Preview.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Editor/Playback/ATEditorWindow.Preview.cs)、编辑预览Processes、Workspace及保存／导入调用到的 [AT/Runtime/Serialization/SerializationUtility.cs](D:/Unity/ZZZ/Assets/GameClient/Dependencies/ATEditor/Runtime/Serialization/SerializationUtility.cs)。

审查重点：编辑状态与运行时资产的隔离；修改、复制、撤销、保存和重开；SerializeReference恢复；预览服务与正式服务差异；关闭、切工作区、停止预览后的清理；骨架／Avatar／预览目标绑定；预览不擅自写回运行状态。

每种正式片段按“数据→Drawer→预览Process→运行Process→Handler”对照。先审动画、路由窗口、位移、命中四条代表链，再补齐其余片段；不需要四处跳着把所有Drawer先读一遍。

## 5. 清理后仍保留哪些内容

| 类别 | 本次读法 |
| --- | --- |
| 原实体／受击业务基类／移动／战斗／AI／队伍／属性／事件协议 | 继续提供实际业务功能；原来的旧动作默认装配和旧请求回退已撤除 |
| ATEditor共用工作区、标签配置、业务数值比较枚举和全局事件 | 是被当前调用方使用的共用能力，不能因文件较旧就省略 |
| MovedFrom／FormerlySerializedAs | Unity序列化迁移元数据，用于保存既有资产类型与字段身份；不代表仍有第二套播放、路由或输入系统 |
| 新AS／AT中的默认实现 | 按当前服务选择细读；被业务覆盖的能力同时核对覆盖点 |
| 生成代码与配表 | 审契约、源字段和消费者，不逐行手审重复生成产物；不手改生成文件 |

旧Action／Domain目录、迁移表类型、双份动作槽位、ActionReferenceFormat、旧指令／输入采集、旧启动器与对应旧测试已经退役。当前不再按Native／Legacy分两条阅读路线。

## 6. 每轮如何收尾，避免再次积累成大包

每轮只需要留四项：已读文件／分支、该链的简图或简述、发现的问题及具体证据、尚未确认的点。记录问题时区分正确性、结构职责、配置效率和纯命名偏好；没有运行证据的风险不写成已经复现的Bug。

读码、Review、修改、编译测试继续分开。发现问题先列出来，用户确定改动范围后再修；不要边读边大改，导致后面审的代码又变了。原F07通过只说明已实现的静态检查通过，不证明职责划分、扩展性或交互设计已经优秀。

建议实际开始方式：先完成九个入口的全貌导读，再按R01→R08、E01→E04推进；某轮文件多，就沿一条具体行为拆小。最先需要审清的是“正式角色装配”“一次按键触发动作”“一个动作正常结束／被打断”三条链，再看复杂招架和切人。

2026-11-12补充：这些路线已经用于Codex主链工程审查，具体问题和实际读取范围以新报告／覆盖记录为准；不能再把所有主链标为“尚未开始”，也不能把索引文件全部标为已审。原路线中的全部子文件逐行覆盖仍未完成。审查不自动授权修改或玩法测试。

## 7. HitEffect新增制作与消费链

按 HitEffectWindow／HitEffectAssetEditor → HitEffectEditorSource → WorkspaceStore与HitEffectCatalog → ConfigManager → ATHitHandler／命中管线阅读。所属工作区由公共管理入口取得，ShowIf控制效果参数显示。旧Excel／JSON保留但正式结算改读SO。

本轮重点问题：ASR-10的概率／多段策略与受击反馈作用范围；保存安全还需连同ASR-04检查。编辑器实际交互仍待验证。修改建议以报告为准，不恢复旧表回退。
