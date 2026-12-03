# ActionSystem 项目业务扩展

更新：2026-10-31。C01—C06已完成旧动作退役。当前只保留一条正式动作链，入口为 `Assets/Scenes/ActionDemo.unity`。

本批源码编译与F07静态校验通过，Unity退出0；102动作、49路由集、98时间轴、20配置对象、96可达动作。保留10处既有特效引用缺失。未运行玩法测试、Player构建或性能验证；之前9/9是旧版本历史结果。

## 职责与入口

| 文件／目录 | 当前职责 |
| --- | --- |
| App/ActionDemoBootstrap | 初始化原业务服务和唯一Host，安装队伍动作端口，生成正式角色／怪物，按所有权关闭 |
| Role/ActionRoleEntity | 在RoleEntity业务基础上装配Player、移动派生、业务服务、Bridge；由实体时钟External Tick |
| Monster/ActionMonsterEntity | 在MonsterEntity业务基础上装配Player／Bridge／AI动作端口，资源就绪后启动原BT／FSM |
| ActorActionBridge | 直接提交ActionSystem动作，按RequestId和Session观察执行与结束；处理死亡和关闭 |
| ActionCatalog | 收集根动作及受击、支援、步态、失衡、BT等业务外部入口；递归动作图与预加载仍交Host |
| ActionServices | 借用已有属性解析、EntityDataModule和技能表查询，向条件与提交操作提供业务服务 |
| Conditions、SkillCostOperation、CombatWarningOperation | 条件只读，胜出后才提交消耗或一次性业务状态 |
| RouteEventReceiver／RouteEventBindings／EventRouteTarget | 使用现有业务事件协议与当前输入访问器，不引入通用库对EventCenter的依赖 |
| Input/MovementInput、ActionInputView | 原始输入来自Player.InputRuntime；平滑／残留向量由业务派生，只读视图供运动和相机读取 |
| Timeline/TimelineServices | 注入必要业务Handler；动画、音效、VFX和运动过滤／补偿使用ATEditor默认能力 |
| ActionRoleHitReactionComponent／Monster/ActionMonsterHitReactionComponent | 保留原命中与硬直规则，动作请求及会话观察直接使用Bridge |
| PartyActionAccess、Party | 原队伍规则与新Player／路由／播放身份之间的动作接点 |
| Monster/MonsterActionAccess | BT／FSM持有本次动作请求回执，不用动作名／ID猜测当前播放 |
| Generated/InputAccess | 输入编辑器生成的业务访问入口；由输入配置维护身份，不手写原生InputAction读取 |

原实体、属性、Buff、命中管线、移动重力／贴地、队伍和AI继续承担业务职责；没有为了接入新动作系统重写这些规则。

## 配置只有一套

- 业务动作槽位统一引用 `ActionSystem.ActionConfigAsset`。受击frontAction、支援ParryStartAction／ParryLight.Action／ParryHeavy.Action、怪物Run／Walk／Stun和BT动作直接配置新资产。
- 根动作由正式Prefab上的动作实体提供；不在角色配置保存另一份ActionRoot。
- 不再有ActionReferenceFormat、Native／Legacy双轨、迁移表类型、双份动作槽位或旧动作请求重载。
- `CharacterConfigAsset.GetExternalActionConfigs()`和`IActionDependencySource.GetActionDependencies()`显式声明外部动作入口，不在运行时反射扫描所有字段。
- 独立语义输入、当前绑定集、真实设备输入和生成访问器由ActionSystem维护；业务不需要逐角色拖入Move／LostMove等引用。

## 初始化与关闭顺序

正式实体先建立原属性、运行数据、受击和移动能力，再创建业务服务与Bridge；Bridge把ActionCatalog收集的入口交Host准备，随后Player初始化、连接回执并绑定受击接收者。业务不自行创建默认动画Handler或推进Director。

关闭时先令Player退出和Process清理，再释放Bridge、TimelineServices和MovementInput。共享资源加载、缓存与并发去重仍归ATEditor，业务层没有第二份资源缓存。

TimelineServices不再有旧运动Handler回退开关。TimelineTransformHandler提供原实体的根运动采样端和即时对齐方向；ATEditor默认实现负责过滤与模型视觉补偿，Movement仍负责实体位移提交、重力与贴地。

## 编辑器与静态校验

- 输入：`Tools/ActionSystem/输入配置`；Settings引用正式ActionSystemConfig，保存后维护生成访问器。
- 内容：`Tools/ActionSystem/配置与资产工作台`；复用通用壳与JSON数据源，正式工作区由FormalWorkspaces接入。
- 校验：`Tools/ActionSystem/正式接入/F07 静态校验正式 Demo`，入口为FormalActionValidation.Validate；数量与已知缺失基线为Editor/Configuration/FormalValidationBaseline.json。
- FormalActionPaths保存正式内容路径；旧复制、迁移和演练制作入口已退役。
- 旧动作Inspector／旧Luban工作台／旧过渡工作台已移除。Assets/Editor/Workspace与ActionTagOptions仍被ATEditor实际使用，继续保留。

序列化的MovedFrom／FormerlySerializedAs标记用于保护既有资产类型／字段身份，不是第二套运行逻辑。

## 当前状态与证据

C05归位保留测试／夹具、退役五个历史试点目录；C06移除旧Action／Domain／指令／输入采集、旧启动入口、迁移映射及对应旧测试。Test_ATEditor只移除两个试点实例，其余场景块保留；ActionDemo及正式动作／路由／时间轴未改。

本批证据：docs/实施证据/ActionRetirement。修改前逐文件快照：Library/ActionRetirement/20261031；仅用于本批差异恢复，不得覆盖其他未提交工作。未提交或推送。

阅读路线：docs/代码导读/ActionSystem_正式主线审查路线_2026-10-31.md。源码可编译与静态检查通过，不等于玩法、性能或架构Review已经完成。
