# 第七批子计划：业务配置直接引用 ActionSystem 动作

日期：2026-10-29。状态：用户已授权自动执行，NR01—NR07全部完成。正式配置原生化、Unity编译及静态校验通过，定向用例9/9通过；Player构建、性能与人工Editor／观感未验收。

## 1. 核心目标与根因

让受击、招架、支援、怪物步态／失衡和行为树直接配置 `ActionSystem.ActionConfigAsset`。正式角色运行时不再拿旧动作查迁移表，也不反查旧动作来判断当前播放。

保留现有动作／路由／过渡配置和 Editor 布局，复用原数值、伤害、方向选择、支援摆位、AI 战术、FSM 状态和实体时钟。动作 ActionConfigAsset、时间轴 ActionTimeline、动画 AnimationClip 仍是不同对象。

迁移表目前除了旧→新转换，还承担外部入口预加载和怪物当前动作反查。直接移除它，会遗漏路由图之外的受击／支援／AI 动作，也会破坏请求生命周期观察。

## 2. 已核实的现状与影响

- `ActorActionBridge` 接收旧动作，再用 `ActionMigrationMapAsset.TryResolve` 得到新动作。请求 ID、同步／延迟回执、SessionEnded、死亡停止等行为有保留价值。
- `PartyActionAccess`、`ActionMonsterEntity.PreloadActionsAsync` 和 `ActorActionBridge.PrepareAsync` 枚举整张迁移表补充预加载入口。
- `MonsterActionAccess` 维护新→旧反向字典；`IMonsterActionAccess`、`MonsterTacticalContext`、BT任务和FSM仍以旧动作类型传参。
- `HitReactionConfig`、`HitPipelineContext`、`HitReactionRuntimeData`、`ParryPrecomputedData` 及新受击接收者的动作字段仍使用旧类型。只改 RequestReaction 的参数不能闭合链路。
- 支援实际切换主要经事件路由；旧动作引用仍被预警技能要求查询、招架配置和部分编辑器校验读取。
- `RoleConfigAssetEditor` 和 `FormalActionValidation` 目前把“必须存在迁移表”作为新角色有效条件，需要同步改为依据配置格式判断。

静态盘点：Ellen 44、QingYi 41、TyrfingInfested 17条映射，共102条。下列业务配置包含28处**能匹配这些映射**的旧动作引用；此数字不替代执行时的 Unity 全属性扫描。

| 正式目录相对路径 | 已匹配旧引用数 |
| --- | ---: |
| Ellen/Config.asset | 3 |
| Ellen/HitReactions/EllenHitReactionConfig.asset | 4 |
| QingYi/Config.asset | 3 |
| TyrfingInfested/SourceConfigs/TyrfingInfested_BT.asset | 2 |
| TyrfingInfested/SourceConfigs/TyrfingInfested_Config.asset | 1 |
| TyrfingInfested/SourceConfigs/TyrfingInfested_Config_Hit.asset | 5 |
| TyrfingInfested/SourceConfigs/TyrfingInfested_Config_Locomotion.asset | 7 |
| TyrfingInfested/SourceConfigs/TyrfingInfested_Config_Stun.asset | 3 |

## 3. 变化点与工程边界

确定的变化点是业务动作引用及其提交／查询出口，不是重新设计战斗或 AI。

- ActionSystem／ATEditor 保持通用，不增加 CharacterEntity、HitReactionType、配表或队伍依赖。本批主要改 GamePlay 侧的业务配置与集成接点。
- 允许对共享业务代码做必要的动作字段／参数／能力查询调整；不重写伤害计算、韧性、感知、战术选择、状态转换条件、支援摆位和动画播放。
- 只转换 `Resources/Serializations/ScriptableObjects/ActionSystem` 中的正式副本及3个对应正式 Prefab。旧资源、旧入口、隔离场景及其兼容模式保留。
- 不删除旧控制器、旧配置类型、隔离测试或迁移表文件。只有本批正式运行链先解除映射依赖；全局旧系统清理属于下一批。
- 不处理已记录的空受击条目、缺特效、临时技能ID、跨角色动作引用；转换必须保留空值与明确的既有目标。
- 用户已有大量未提交／未追踪工作。执行前登记本批字节基线，不使用整工作树回退；Unity资产制作使用资产API，保留GUID及子资产身份。

## 4. 方案对比与推荐

| 方案 | 收益 | 代价／取舍 |
| --- | --- | --- |
| 直接把共享旧字段类型改为新动作 | 最少过渡字段 | 旧SO对象引用类型不兼容，旧入口和隔离消费者会同时受影响，不能只靠 FormerlySerializedAs 自动转换 |
| 为新业务复制整套配置、受击、战术、BT任务及FSM | 容易局部隔离 | 数值与算法产生大量平行副本，后续需要维护两套业务实现 |
| **推荐：共享配置增量支持原生字段，正式副本显式转换** | 保留原配置布局与算法，强类型直接引用新动作；逐步切换 | 过渡期暂留旧字段／旧重载，需要显式格式与一致性校验，后续消费者归零再删除 |

推荐第三种。不是给每个动作新造包装资产、字符串键或通用 Object 字段；新字段直接是 `ActionSystem.ActionConfigAsset`。编辑器按格式只显示一组有效字段，用户无需同一动作填写两次。

## 5. 目标设计与契约

### 5.1 配置与 Editor

- 在业务配置侧增加 `ActionReferenceFormat`（暂定名）：Legacy=0、Native=1。默认0保护现有资产；角色／怪物主配置和独立受击、步态、失衡、BT资产明确标注格式，装配时校验一致。格式按配置资产选择，不在每条路由／每个动作槽位重复选择。
- `RoleAssistConfig`、`ParryActionEntry`、受击方向条目、怪物步态／失衡槽位、BT动作节点及连招条目增量增加对应 Native 动作字段；标量参数仍沿用当前唯一字段。
- 根动作仍由正式 Prefab 上原有 `_rootAction` 提供，不再在 CharacterConfig 中增加第二个新根动作字段。怪物主配置中原旧 ActionRoot 转换后清空，由工具核对原映射目标与 Prefab 根动作一致。
- 复用当前 Inspector、BT节点编辑与现有属性绘制。Native格式只展示原位置上的新类型选择框；Legacy仍显示旧字段。迁移状态和不一致错误可见，不重写工作台界面。
- 不把“Native槽位为空”解释为读旧槽位。正式 Native 格式缺项明确按原空配置语义处理，不能偷偷回退查迁移表。

### 5.2 请求与准备

- `ActorActionBridge` 增加直接接受新动作的请求入口和原生装配入口，复用原 Observe／请求ID／回执／会话结束／死亡释放逻辑。`ActorActionRequest.Target` 已是新动作，无需再建另一套播放会话。
- 旧构造与旧请求入口只服务明确的 LegacyMapped 兼容实例。Native实例若收到旧动作请求应明确拒绝；是否采用兼容路径由装配格式决定，不按空值隐式猜测。
- `PrepareAsync` 接收实际业务外部入口。队伍和怪物分别收集根动作、受击、支援、步态、失衡、BT显式动作；再交既有 Host／ActionDependencyCollector 递归路由／RouteSet／完成后续动作。
- 静态收集按新资产对象引用去重、防循环，不按ID合并，不由运行条件裁剪；动态选择且无静态引用的入口仍须显式声明。新的业务节点若声明动作引用，要同时实现收集入口，不能只靠反射猜字段。
- 不复写资源缓存和加载器；原 ATEditor 准备会话、并发去重、取消与释放契约保持。不能再靠“迁移表全部条目”掩盖漏收集。

### 5.3 普通受击与招架

- 从 `HitReactionConfig` 的 Native槽位解析新动作，保留当前方向阈值、高低位、空槽保底、受击类型回退与硬直参数。
- 为避免复制整套算法，可提取现有纯选择逻辑为小型共享内部方法，旧／新资产只提供槽位访问。只提取实际重复，不为每个配置再建接口或新框架。
- `HitPipelineContext`、`HitReactionRuntimeData`、`ParryPrecomputedData` 增加明确的新动作结果字段，Reset／回池必须清除。旧字段只供旧链；不能同时把两种动作当作有效结果。
- 通过现有受击接收能力接入新解析／提交，不在管线里列举 ActionRoleEntity、ActionMonsterEntity 等具体类型。新组件按实际 Session 收束，保留原时间／硬直算法。
- `MotionAndActionPipe`、招架预裁决、反震校验、兜底提交必须读取同一格式的结果。预警技能要求改取有效新动作ID；HitEffect、打断力和韧性规则不变。
- 以当前代码行为为基准。例如 MotionAndActionPipe 当前直接朝受击方向转向；本批不顺便启用尚未消费的 turnaroundPolicy，避免借“字段迁移”改变手感。

### 5.4 怪物 AI 与 FSM

- `IMonsterActionAccess` 增加新动作提交／当前动作查询，`MonsterActionRequest` 和攻击意图携带原生目标；保留请求ID和PlaybackId关联，同一动作重复请求不得串到上一轮。
- `MonsterActionAccess` 原生路径直接使用 Session.Action，不再维护 `_sources` 反向字典。旧隔离模式的旧重载暂留，不能让正式原生请求反查旧动作。
- `MonsterTacticalContext`、TreeActionAgent、MonsterStateBase及攻击／步态／失衡状态仅调整动作传递和比较接点；保留决策、射程、冷却、连招索引、状态转换和dt语义。
- BT节点保留已有脚本／子资产GUID和连线；转换新槽位，不按节点名称、列表顺序或动作名称匹配。SELF修复保持，不恢复旧BOTH。

```mermaid
flowchart LR
    Config[正式业务配置：Native强类型槽位] --> Select[原受击／支援／AI规则]
    Select --> Bridge[ActorActionBridge：提交与观察]
    Bridge --> Controller[现有ActionController]
    Controller --> Director[现有Director／默认Handler]
    Config --> Collect[业务外部入口收集]
    Collect --> Host[现有Host递归准备]
    Host --> AT[现有ATEditor缓存加载]
    Controller --> Receipt[RequestId／PlaybackId／Session结果]
    Receipt --> Select
    Legacy[旧入口／隔离配置] --> Compatibility[原兼容重载与迁移表]
```

正式路径没有“旧动作→MigrationMap→新动作”步骤；兼容路径只留给未转换入口。

## 6. 主要改动位置

| 位置 | 必要变化 |
| --- | --- |
| Config/Character 下 Character／Role／HitReaction／MonsterLocomotion／MonsterStun 配置 | 格式、新槽位、原生动作枚举；保留原参数与旧序列化字段 |
| AI/BehaviorTree 的 BehaviorTreeAsset、动作节点、连招条目及现有Editor | 新槽位及依赖声明；保留节点拓扑和绘制风格 |
| ActionSystemIntegration/ActorActionBridge、PartyActionAccess、Role／Monster装配 | 原生提交／准备入口、外部动作收集、正式模式解除映射必填 |
| ActionSystemIntegration 的受击接收者、TimelineParryWindowHandler、TimelineAttackWarningHandler | 原生受击／反震／技能要求查询，旧兼容模式显式保留 |
| Combat/Pipeline 的上下文及 MotionAndActionPipe、ParryPreArbitrator、HitReactionRuntimeData | 新结果接点及清理，原规则不重写 |
| Entity/Monster/IMonsterActionAccess、AI/MonsterTacticalContext、TreeActionAgent、FSMStates/MonsterStates | 原生动作意图／请求／当前播放比较，不复制整套AI |
| Assets/Editor/ActionConfig/RoleConfigAssetEditor 及相关现有配置／节点绘制 | 沿原布局显示有效格式，取消正式链映射必填；错误明确显示 |
| ActionSystemIntegration/Editor 的迁移制作与校验入口 | GUID＋localFileID转换、差异清单、正式零旧引用与无映射启动校验 |

新建类型以必要的业务格式枚举、共享内部选择辅助、收集／转换工具为限；名称不加ZZZ前缀。不新增通用动作核心或另一套战斗／AI框架。

## 7. 逐步任务与停止点

| 任务 | 本步交付 | 停止点 |
| --- | --- | --- |
| NR01：原生请求入口 | Bridge强类型新动作提交与原生准备入口，保留原观察和兼容重载；正式装配仍保持现状 | 无资产切换，提交／回执代码可单独审阅 |
| NR02：配置与Editor支持 | 格式标记、Native槽位、依赖枚举及沿用原布局的绘制；实际资产仍Legacy | 原旧资产表现不变，原生配置可编辑，尚未启用正式链 |
| NR03：受击／支援接点 | 原生解析→管线／预裁决→接收者→Bridge闭合；外部入口收集接上 | 普通受击与招架使用一致的新结果，Legacy仍可用 |
| NR04：怪物意图与执行接点 | BT→战术意图→FSM→新请求→Session回执完整传递，步态／失衡同步 | 原生路径无反向映射；不修改AI规则或树拓扑 |
| NR05：正式副本转换与装配 | 用现有映射一次性转换已核对引用，清空正式旧槽位、校验格式一致；先Ellen，再QingYi，最后怪物；取消正式Prefab映射依赖 | 三个正式对象使用Native配置；转换工具输出逐字段清单，兼容入口保留 |
| NR06：编译与静态校验 | Unity实际编译；资产序列化、旧引用、外部入口预载、组件唯一性和GUID核对 | 报告实际编译／静态结果，不自动运行玩法用例 |
| NR07：定向运行验证 | 正式Prefab不挂迁移表时完成原受击／招架／支援／AI及MR06相关回归 | 报告通过或明确失败；本批结束，不自动删除旧系统 |

NR01—NR05为开发；NR06为编译／静态校验；NR07为测试。用户后续明确授权“自动执行所有任务”，本批已连续完成；下列停止点仍作为任务边界，不授权下一批全局清理。

## 8. 原则、模式与代价

复用现有请求适配与生命周期，不新增事件总线、DI容器或全局动作注册表。通用库继续保持依赖方向；业务接点直接使用新动作类型。

为了保护旧入口和逐步交付，接受过渡期旧槽位／旧重载仍在源码中。正式新配置只维护Native槽位，迁移表从运行数据退为离线转换依据。后续旧消费者归零后再删除旧字段、格式分支与兼容代码，不能把过渡结构宣称为最终已清理架构。

## 9. Unity／迁移与回退

- `FormerlySerializedAs`只解决字段名称兼容，不能把旧SO类型自动变为新SO类型；必须由Unity资产API逐字段转换。
- 转换先完整预检：每个旧对象的GUID＋localFileID在现有映射中唯一可解析，目标类型／时间轴有效，缺项不写入成功结果。检查通过后按角色输出；失败保留原文件／记录差异，不清空无法识别的引用。
- 已有空字段保留为空；故意跨角色目标按现有映射精确保留。不得按显示名／ID／同名资产补猜。
- 不重新生成102个动作、49个路由集、98个时间轴，不改InputDefinition身份、不重建Avatar或模型。正式动作／路由／过渡保持原值。
- 预加载只枚举静态配置，播放期不通过AssetDatabase、反射扫描项目或偷做同步加载。回池、死亡、取消和迟到初始化语义保持。
- 按任务记录原文件字节、GUID、转换字段和新文件，Git／本轮快照可按批回退；不使用reset或批量restore。

## 10. 定向验收与本批完成条件

静态要求：正式配置内旧动作槽位为空，格式一致，Unity序列化无新增丢失引用；三个正式Prefab没有映射必填；依赖收集覆盖所有实际配置入口及动作图，空／重复／循环引用按既有语义处理。迁移表允许作为历史／工具资产留在工程，但正式运行依赖图不再包含它或旧动作描述资产。

运行要求：Ellen、QingYi和怪物没有迁移表也能初始化与预载；移动／停步／攻击不回归；定向普通受击、招架预裁决与反震一致；队伍切换和支援偏移保持；怪物AI实际提交原生攻击和步态／失衡请求；同动作重复请求、打断、死亡／回池和重进按本次回执与Session收束。

旧MR06会主动停怪物行为树，只能复用为运动／池化回归；不能用它代替“AI原生出刀”的新验收。新增检查围绕本次引用身份与回执变化，不为每个字段建立镜像测试。Player构建、性能、全面内容补齐和全局旧系统删除另列后续任务。

**完成判据**：正式配置和执行链直接消费新动作，外部入口准备完整，运行不查迁移表；原规则及旧入口可保留。仅增加重载、仅改Inspector或仅删掉Prefab映射字段均不算本批完成。

## 11. 实际交付（2026-10-29）

| 任务 | 结果 |
| --- | --- |
| NR01 | Bridge原生构造、直接新动作提交／可请求检查、显式外部入口准备完成；复用原请求ID及回执观察，旧请求在原生实例明确拒绝 |
| NR02 | ActionReferenceFormat默认Legacy；原槽位通过ActionSlotDrawer按格式重定向到强类型Native字段；标量参数不复制，原根字段在Native隐藏，BT新节点继承树格式 |
| NR03 | 受击选择逻辑共享原规则，新旧结果字段分离；普通命中、预裁决、反震、支援技能要求及会话清理接通 |
| NR04 | BT→Native攻击意图→FSM→RequestNative→Session回执闭合；步态／失衡只换动作接点，原决策不重写；新实例不建立反向来源映射 |
| NR05 | Unity API完成28处旧引用转换（27处填入新槽位，1处旧根清空并核对Prefab根）；20个配置／节点对象Native，3个正式Prefab移除迁移表引用；空青衣受击配置复制至正式目录，原件不写入 |
| NR06 | 实际编译／制作退出0；最终delivery-validation.log退出0；静态零旧槽位、零场景迁移表／旧动作依赖，实际配置及路由可达96动作 |
| NR07 | 9/9通过，Unity退出0：2个真实PlayerLoop场景用例＋7个旧映射／受击回执兼容用例 |

实际仍保留102个动作、49路由集、98时间轴；96是当前配置与动作图的可达集，不按迁移表预载全部条目，也不删除未引用动作。1827个资产基线文件中仅11个正式业务配置／Prefab改变，既有meta／GUID、动作／路由／时间轴、场景及基线旧Prefab／隔离资产不变。新增1份青衣空受击配置及其目录meta／资产meta。

NR07原生用例保持真实感知／BT／FSM直到实际出刀，再验证同动作重复请求独立ID、普通受击、预裁决与反震一致、真实招架支援起手和正数起播偏移、死亡与显式复活回根。受击步骤为定向真实管线注入，不冒充攻击几何或全面交战验收。另复跑原MR06两轮移动／停步／转向／攻击／切人／下落／回池／重进及7个旧映射兼容用例。

玩法测试后只补充Inspector显示与本轮新集成测试的项目目录归位，保留测试GUID及逻辑；最终重新编译／静态校验通过，不重复无关玩法回归。首次导入曾出现新增脚本漏扫、移动旧路径的缓存编译诊断，Unity刷新后完成重编译，最终执行入口与退出码为通过；原日志保留。

证据：`docs/实施证据/ActionNativeIntegration/交付说明.md`、summary.json、conversion.json、static-validation.json、NR07-results.xml／NR07.log、delivery-validation.log及file-validation.json。修改前快照与本批清单在Library/ActionNativeIntegration/20261029-192553，不可整工作树回退覆盖用户工作。

本批结束。迁移表和旧描述资产仍保留作为离线历史及旧入口兼容；正式运行不查表，不等于它们已从发布资源中剔除。下一批再清点零消费者并清理旧系统／临时内容，Player构建、独立复用验证另行安排。
