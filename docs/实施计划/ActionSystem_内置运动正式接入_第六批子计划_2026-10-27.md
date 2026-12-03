# 第六批子计划：内置运动过滤与视觉补偿正式接入

日期：2026-10-27。状态：MR01—MR06 已完成。AI-MR06-01 单项配置修复后，正式场景严格定向用例1/1通过、Unity退出0；人工观感、Player构建和性能未验收。本批承接 M04 的17/17定向验证；这些结果只证明默认链可用，不证明当前正式角色已经使用它。

## 1. 交付目标与边界

让正式 Ellen、QingYi、TyrfingInfested 使用 ATEditor 内置的位移过滤、旋转限制、视觉补偿及恢复，正式链不再执行同一套旧算法。

保留原 MovementComponent 的胶囊配置、CharacterController.Move、重力／贴地、垂直速度、转向与相机方向转换，以及 ATPhysicsHandler 的既有参数入口。保留输入派生、战斗、AI、队伍、动作路由和动画播放默认链。

通用代码不依赖 CharacterEntity、Clock、Move 输入名称或配表。旧场景、原角色 Prefab、原动作资产和 GUID 不迁移；新的正式资产只在既有 ActionSystem 目录内调整。工作台、HitEffect Editor、默认物理系统、旧动作引用原生化和全局旧系统删除不纳入本批。

## 2. 已核实的关键接点

- TimelineServices 目前显式提供 TimelineMotionWindowHandler；因此正式角色仍未使用内置运动窗口实现。
- MovementComponent.OnAnimatorMove 同时读取 Animator 根运动、计算实体时钟下的重力／贴地，并调用旧过滤、碰撞预检测和根旋转处理。直接禁用／删除会连重力一起移除；只停止读取动画而同时增加默认桥又可能重复提交位移。
- TimelineTransformHandler 已提供移动、碰撞体几何、目标与方向查询，可继续作为薄运动端口，不需要重写角色控制器。
- 现有 GetInputDirection 使用平滑向量；旧视觉旋转进入对齐和旋转过滤退出对齐读取原始输入。不能为了新补偿全局把它改成原始向量，否则会改变其他转向片段的语义。
- CharacterVisualOffsetComponent 会在退出时把模型节点归零；内置实现按绑定原始姿态恢复。正式链需要停用旧组件对同一节点的写入，不能同时保留两个补偿写入者。

## 3. 目标链路

```mermaid
flowchart TD
    Animator[原 Animator / MAnim 自驱动] --> Source[MovementComponent 唯一采样入口]
    Clock[原实体时钟] --> Source
    Source --> Gravity[原重力与贴地计算]
    Gravity --> Builtin[DefaultRootMotionHandler]
    Clips[现有运动窗口片段] --> Builtin
    Builtin --> Port[TimelineTransformHandler]
    Port --> Move[原 MovementComponent.Move / CharacterController]
    Builtin --> Visual[内置视觉补偿 / ActionMotionBinding]
```

普通独立使用者仍走默认 AnimatorRootMotionBridge；本项目提供采样源时，不再创建该默认桥。每个 Animator 只有一个采样入口，角色的动画位移与重力合并后只提交一次运动。

## 4. 接入方案

### 4.1 可选运动采样源

在 ATEditor 新增窄接口 IRootMotionSource，供宿主连接运动增量消费者。绑定返回可释放连接；接口不定义实体、重力算法或输入。

建议契约为 `Bind(Action<Vector3, Quaternion> consume, Func<bool> allowAnimationRootMotion)`。前一个参数消费已经完成时间缩放的世界位移／局部根旋转；后一个参数只控制动画根运动是否参加当前采样。

TimelineTransformHandler 同时提供该端口，转接 MovementComponent 的显式外部消费入口。MovementComponent 保留原 OnAnimatorMove 中的重力与贴地计算；进入外部模式后，把结果送给内置 Handler，跳过旧 ApplyRootMotion／ApplyRootRotation。旧入口未接入时保持原行为。

明确以下语义，避免实现时再猜测：

- 时间步长继续由业务采样端沿用原 `Time.deltaTime × entity.Clock.EffectiveScale`，只用于原重力计算；内置 Handler 不再乘实体倍率，也不更改动画图驱动。
- 根运动关闭时，动画位移和根旋转归零，但重力仍按原实体时钟计算。动作播放暂停与实体时间暂停不混为同一个开关：前者抑制动画根运动，后者使重力步长也归零。
- 内置 Handler 的外部源入口要区分“源已处理动画开关的增量”与默认 Animator 样本，不能因 Director.Pause／ApplyRootMotion=false 丢弃合并后的重力。
- 停止／失败／关闭导致消费者断开后，已采用外部模式的新角色只保留原重力处理，不隐式恢复旧过滤管线或继续推进残留动画位移；旧角色从未进入此模式，路径不变。
- 连接按所属对象释放，旧播放的释放不能断开新播放。只释放绑定，不擅自 Dispose 借用的业务采样源。

### 4.2 方向与模型绑定

沿用 ITransformHandler 的现有目标、平滑输入和相机方向语义。为需要瞬时原始方向的对齐提供可选窄查询接口（建议 IMotionAlignmentDirectionSource），由同一个 TimelineTransformHandler 实现，读取 MovementInput.Raw 并复用 CalculateWorldDirection。没有提供该能力的独立使用者继续采用现有 GetInputDirection 回退。

ActionMotionBinding 明确绑定三种正式模型的补偿节点，Animator 仍复用 AnimComponent 的原绑定。不得重建 Avatar、猜测骨骼名称或修改骨架。先在隔离实例检查实际层级，再通过 Unity 资产 API 写入新正式 Prefab；不手改复杂 Prefab YAML。

### 4.3 服务与生命周期

TimelineServices 增加显式的内置运动接入选项；默认保持原行为，以保护旧隔离场景。选项开启时提供 ITransformHandler／采样源／原始对齐方向，IMotionWindowHandler 返回 null 交给默认服务创建。ActionRoleEntity 与 ActionMonsterEntity 在正式接入步骤明确选择该模式，业务不手工 new 默认运动 Handler。

Player 退出顺序保持先停止播放、再释放服务。回池、重复初始化和失败清理必须断开旧连接；新连接重用原 MovementComponent，不建立第二份垂直速度或时钟状态。

## 5. 修改清单

| 位置 | 必要修改 |
| --- | --- |
| ATEditor/Runtime/Playback/Interfaces/Service | 新增可选采样源和原始对齐方向契约；现有接口保持兼容 |
| ATEditor/Extensions/Unity/Runtime/DefaultHandlers/DirectorDefaultServices、DefaultRootMotionHandler | 默认桥／外部源二选一；连接归属、动画开关与业务重力边界；对齐方向优先可选查询 |
| 1_GamePlay/Movement/MovementComponent | 原算法原地复用，增加外部消费出口；外部模式跳过旧过滤／补偿，断开消费者后只保留重力；旧入口默认不变 |
| ActionSystemIntegration/Timeline/TimelineTransformHandler、TimelineServices | 同一薄适配提供必要端口，显式选择内置运动；不重写移动、目标或输入算法 |
| ActionSystemIntegration/Role/ActionRoleEntity、Monster/ActionMonsterEntity | 正式选择内置模式，沿用现有初始化／关闭顺序 |
| Resources/Prefab/Role/ActionSystem、Monster/ActionSystem | 仅调整 Ellen、QingYi、TyrfingInfested 新正式 Prefab 的模型绑定及旧视觉组件；保留其 GUID |
| ATEditor 测试与现有业务隔离测试 | 验证外部源、重力和生命周期，再验证正式角色；不伪造动画 Handler |

TimelineMotionWindowHandler、旧视觉组件和 MovementComponent 的旧分支仍有旧场景／试点消费者，本批先使正式链不再使用它们。删除源码必须等消费者归零，不能为局部接入破坏旧入口。

## 6. 分步任务与停止点

| 任务 | 阶段 | 交付与停止点 |
| --- | --- | --- |
| MR01：采样交接端口 | 开发 | 可选源接口、MovementComponent 外部模式、默认桥与外部源互斥；正式角色不启用 |
| MR02：方向与服务装配 | 开发 | 原始对齐方向端口、TimelineTransformHandler 与 TimelineServices 接入选项；保持其他方向语义 |
| MR03：隔离接线 | 开发 | 在现有隔离测试／实例中装配真实 MovementComponent、默认 Handler 和模型节点；不新造另一套临时角色控制器 |
| MR04：端口定向验证 | 测试 | 单一采样／单次运动、零动画位移下的重力、关闭根运动、动作暂停与实体顿帧、源释放与重新绑定；复核 M04 |
| MR05：正式切换 | 开发 | 两种正式实体启用，三种新正式 Prefab 绑定模型节点，停用重复视觉写入；不改原旧角色和动作数据 |
| MR06：正式回归 | 测试 | ActionDemo 中移动／停步／转身／攻击／受击／切人、悬空下落／贴地、怪物回池及退出再进；登记结果 |

本次只制定子计划，不实施 MR01，不编译或启动测试。后续“继续”推进当前明确的一个任务；开发阶段只检查本次差异，不自动进入测试。若用户明确要求组合阶段，再按授权连续执行。

## 7. 验收标准

- 新正式角色不再提供 TimelineMotionWindowHandler，同一 Animator 不会同时被默认桥与业务采样消费；动画位移只应用一次。
- 原始方向用于物理瞬时对齐，平滑方向仍服务原有转向行为；不读取原生 InputAction 或新增每角色 Move 资产引用。
- 运动窗口、视觉补偿由同一套内置算法负责；模型原始姿态、Avatar、骨架和已有动作配置保持。
- 重力、贴地、垂直速度、GravityScale、重置垂直速度等原入口有效；暂停／顿帧和重新绑定不重复累计重力。
- 停止、销毁、回池、重新进入后无旧消费者残留，不隐式切回旧过滤算法；旧场景保持旧路径可运行。
- 编译、定向自动验证与人工观感验收分别记录，不能把 M04 的17/17沿用为 MR06 的通过证据。

## 8. 本轮实施结果（2026-10-27）

| 任务 | 实际结果 |
| --- | --- |
| MR01 | 完成：IRootMotionSource、Movement 外部消费模式、默认桥互斥、独立连接释放；断开后只保留原重力 |
| MR02 | 完成：IMotionAlignmentDirectionSource 读取原始方向，现有平滑查询不改；TimelineServices 显式开关默认 false |
| MR03 | 完成：真实 Movement／实体时钟／默认动画和运动 Handler 的隔离用例，不另造控制器 |
| MR04 | 通过：原相关 M04 17/17；采样源重跑3/3，Unity 退出0。首轮冻结用例用了错误的 UnityUpdate 驱动，修为 External 后通过 |
| MR05 | 完成：正式 ActionRoleEntity／ActionMonsterEntity 开启内置模式，Unity API 为3个正式 Prefab 添加模型绑定，编译／制作退出0 |
| MR06 | 完成：正式怪物 HasTarget 改为 SELF 后，真实场景两轮移动、停步、转向、攻击、切人、落地、定向受击、回池复用及场景重进严格用例1/1通过，Unity退出0 |

正式模型分别绑定原有 Avatar_Female_Size02_Ellen、Avatar_Female_Size01_QingYi、Monster_TyrfingInfested 父节点。未移动骨架、重建 Avatar 或改动作数据。RolePresentationComponent 识别显式 ActionMotionBinding 后不再补挂旧视觉补偿。旧 Prefab／旧隔离入口保留原路径。

MR05 初次因怪物没有 CharacterVisual／Visual 命名约定而停止；Unity 只读层级检查确认已有独立模型父节点后完成绑定。1372个基线资产中只有指定3个正式 Prefab 改变，meta／GUID、场景、动作、时间轴、行为树均未变。

MR06 首轮直接移动 Transform 再清零速度，CharacterController.isGrounded 仍是旧 Move 结果。测试在放置后用 SyncTransforms＋Move(0) 刷新悬空状态，随后原重力／贴地通过；未修改生产重力算法。

**原阻断项 AI-MR06-01（后续已修复，见下节）**：`NTBtrStops is only valid when attached to a parent composite`。修复前 TyrfingInfested_BT 的根结构是 Root → Service → HasTarget 条件（BOTH）→ Selector；条件上方没有 Composite，却配置了需父 Composite 的低优先级中断。严格测试没有忽略该异常，每轮各一次，最终 Unity 退出2。该行为树资产与本轮基线哈希相同；本批不修改 AI／第三方代码。需单独确定条件语义或结构，修正后复核 MR06。用户人工观感、Player 构建及性能测量未执行。

证据见 `docs/实施证据/ActionMotionIntegration/验证说明.md` 和 `progress.json`；当前正式接入已启用，不应误以为仍在旧 Handler。工作树修改前副本仍在 `Library/ActionMotionIntegration/20261027-174738`，不可整体恢复覆盖其他工作。

### AI-MR06-01 后续修复（2026-10-27）

用户授权继续下一任务后，正式怪物行为树根部 HasTarget 条件已从 BOTH 改为 SELF。该节点没有父 Composite，低优先级停止无有效对象；SELF 保留失去目标时的自身中断，获取目标由既有 Root 重试。仅改第51行标量，不改节点／旧资产／第三方代码或 GUID。见 AI-MR06-01.diff／AI-MR06-01-change.json。

用户关闭编辑器后，仅复跑 FormalMotionAcceptanceTests，最终1/1通过、Unity退出0，用例内连续两轮真实场景及重进均完成，原断言未再出现。最新证据 MR06-AI-fixed-results.xml／MR06-AI-fixed.log；旧失败证据保留。MR01—MR06 至此完成，不自动开始配置原生化或旧系统清理。
