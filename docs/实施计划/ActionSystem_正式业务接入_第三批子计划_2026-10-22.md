# 第三批子计划：QingYi 接入与双角色队伍验证

日期：2026-10-22。状态：PT01—PT07 开发／资产制作及编译完成；PT08 按用户最新授权改为静态校验并完成，不运行测试。用户已授权本批后续任务自动开发＋编译＋校验直到本子计划结束；该授权不延伸为下一子计划或正式入口替换。

## 1．目标与停止范围

在新的隔离场景中，让 Ellen、QingYi 同时使用新 ActionSystem，通过原队伍规则完成普通切人、已有配置支持的招架／避险支援，并正确交接输入、播放和退场生命周期。

保留“独立 ActionSystem＋业务扩展＋原业务框架”。复用原 TeamManager、SwitchExecutor、SwitchPipeline、队伍成员／放置／相机／预警规则，不复制整套队伍框架；有必要替换的动作相关 Pipe 复制适配。旧模块的固定装配接点允许列明后做小范围修改，默认路径保持原实现。

本批不切正式场景，不迁移 TyrfingInfested 的 AI／动作／受击组件，不新增 FSM、Domain、动作包或通用动作槽系统；不执行延期的 HitEffect／韧性数值改造。第二批 Ellen 单角色场景及其 8/8 证据继续保留。

## 2．实施前静态核对结果

| 位置 | 实施前事实 | 本批处理 |
|---|---|---|
| QingYi 配置目录 | 共 63 份 asset；其中 41 份旧 RoleActionConfigAsset，其余含路由集及角色／受击配置；尚未建立新系统副本 | 用实际类型、引用和 GUID 建清单，转换全部动作及所引用路由／时间轴，不按名称前缀猜测 |
| QingYi_Config_HitReaction | reactionEntries 为空 | 单列内容缺口；可依据实际 FBX 子动画建立测试描述／映射，不假定已有正式受击动作或 ID |
| QingYi 动画 FBX meta | 有轻／重受击前后、Shake、HitFly 及招架动画条目 | 子资源按 GUID＋local fileID 核对；存在名称不等于已确认 Avatar、时长和玩法用途 |
| BusinessSceneRole | 名称属于隔离场景，但装配主体没有写死 Ellen；已有 Player、业务服务和动作桥 | 两个角色先共用此装配，不再各写 Ellen／QingYi 临时运行脚本；只补确需的装配／生命周期接点 |
| TeamManager 构造、SwitchExecutor 构造 | 执行器与默认管线固定创建 | 加一个按队伍实例注入的动作访问接点；未注入保持旧路径 |
| TeamCharacterSpawner、InitializePartyAsync | 原动作预载走 ActionManager；entity.Init 返回不等于新 Player 异步就绪 | 新队伍使用 Host 预载，角色就绪后才激活／开放切人；不重复走旧动作准备 |
| OutgoingHandlingPipe | 使用旧 PlayRootAction／TryTriggerEvent(SwitchOut) | 复制适配动作出口，保留退场策略及队列 |
| ControlAndAuthorityHandoffPipe | SetControlActive 只处理旧角色输入；新副本在下一次实体 Tick 才同步 Player | 复制适配交接步骤，在同一调用内关闭出场 Player、开启有控制权且存活的入场 Player |
| ActionAndInvincibleTriggerPipe | 切入／支援事件走旧 Controller，携带 CalculatedStartTime | 复制适配，保留目标、预警、招架数据和契约；转发到新事件请求及可选起点 |
| IncomingPlacementPipe | 已负责避障、Pending 切回保位、取消退场及计算招架起播偏移 | 复用算法，不另算身位或起点；核对其取消退场调用的新播放出口 |
| SwitchExecutor.Update／取消退场／CompleteSwitchOut | 读取旧 ActionPlayer；根动作恢复也使用旧入口 | 经注入的动作访问接点查询／恢复；新路径关联实际退场 Session，不能只看任意播放是否仍在运行 |
| TeamManager.SetMemberStandby／卸载 | 根动作检查与部分停止路径仍认旧播放器 | 保留显隐、碰撞、相机和队伍归属，只适配输入／播放接点 |
| RoleTeamContext | 未提供输入源时自动添加 LocalPlayerInputProvider；AttachRuntimeParty 还直接订阅旧切人输入事件 | 新队伍不能因此出现第二份原生输入采集；保留相机／目标职责，通过可选装配关闭旧输入后备与直连订阅 |
| RouteEventBindings／EventRouteTarget | 项目执行事件发布目前不传新请求上下文，TargetSlotHint 固定为 -1 | 保留已有注册机制，补足上一位／下一位／指定槽位信息，避免 SwitchPre 退化成默认下一位 |
| TimelineServices → ATEventHandler | 已发布带宿主的 CharacterTimelineEvent | 复用现有时间轴事件链，不重新拼一套退场通知 |

以上是当前源码与序列化文件的静态结果，不是青衣或双角色运行验收。原文件名中同时存在 QingYi／QingYI，迁移不能通过统一拼写批量替换引用。

## 3．保留的职责边界

```mermaid
flowchart TD
    Host[一个 ActionSystemHost／共享输入源] --> EP[Ellen Player]
    Host --> QP[QingYi Player]
    EP --> Routes[各自路由与项目执行目标]
    QP --> Routes
    Routes --> Intent[切人意图：角色／方向或槽位／预警]
    Intent --> Team[原 TeamManager／SwitchExecutor]
    Team --> Rules[原准入／预警升级／位置／相机规则]
    Rules --> Access[队伍实例的动作访问适配]
    Access --> EP
    Access --> QP
    EP --> Timeline[ATEditor 默认播放与项目 Handler]
    QP --> Timeline
    Timeline --> Events[原 CharacterTimelineEvent]
    Events --> Team
```

通用 ActionSystem 不引入 RoleEntity、TeamManager、支援枚举或 Luban。新队伍接入仍在业务 ActionSystemIntegration，根动作／映射由角色副本装配提供，不往正式 RoleConfig 塞 Move、LostMove 等系统级输入引用。

新旧实例不混用动作出口：已明确安装新接入但尚未就绪时拒绝请求，不能静默退回旧 Controller。对象归属和映射是显式装配信息，不按 ID、名称或“碰巧挂了 Player”猜测。

## 4．推荐实现与改动位置

选择“按队伍注入动作访问能力＋复制动作 Pipe”，不选择复制 TeamManager／SwitchExecutor，也不在每个旧调用点堆 GetComponent 和类型判断。

拟定接点如下，名称可在实施时按现有 API 小幅调整，职责不扩张：

| 类型／位置 | 改动职责 |
|---|---|
| Team 下新增 IPartyActionAccess | 只描述队伍实际需要的就绪、输入开关、事件请求、根动作恢复及播放身份／结果查询；不暴露原生 InputAction，不承担切人决策 |
| Integration 下新增 PartyActionAccess | 由组合根提供“角色→本实例 ActorActionBridge／Player”的解析；使用生成 InputAccess 查事件定义，按请求和会话报告结果；无全局当前角色表、资源缓存或第二个 Controller |
| TeamManager.ConfigureActionAccess | 仅在空队伍时安装／撤销实例依赖；向既有执行器传递；未配置保留旧装配。覆盖就绪等待、待机／卸载和输入后备的少量固定接点 |
| SwitchExecutor／SwitchPipeline 装配 | 允许空队伍时安装包含复制动作 Pipe 的管线；退场队列继续由原执行器持有。原准入、放置和相机 Pipe 保留 |
| ActionOutgoingHandlingPipe | 从原 OutgoingHandlingPipe 复制，只改新输入关闭、SwitchOut 请求及回根出口 |
| ActionAuthorityHandoffPipe | 从原 ControlAndAuthorityHandoffPipe 复制，保留队伍身份／相机交接，同步新 Player 输入开关 |
| ActionIncomingTriggerPipe | 从原 ActionAndInvincibleTriggerPipe 复制，事件转发保持原种类、上下文和动态起点 |
| RouteEventBindings／Receiver／项目 EventRouteTarget | 必要时保留请求执行上下文后再发布既有队伍事件；采用注册分发，不新增集中硬编码事件判断链 |
| BusinessSceneRole | 两名角色共用现有实体子类。必要调整只涉及装配就绪、关闭和输入同步，不创建旧 Domain／Controller，不重写角色属性／移动／表现 |

依赖按队伍实例保存，Party 释放时解除；只有切出角色受影响，不停止共享 Host。旧入口不因新场景初始化而永久改成新实现，关闭／重建队伍后不能残留新解析器或重复事件订阅。

这会涉及少量旧模块接点修改，是现有 private／readonly 固定装配的实际约束。实施时先列出确切 diff；不能声称完全不动旧代码却通过复制整个队伍绕开边界。

## 5．资产与隔离组织

新建 `Assets/Test/ActionSystemPartyScene/`，保留已有 BusinessScene 场景／资产不变；共用角色装配脚本的必要接点见本批实施结果：

```text
ActionSystemPartyScene/
  PartyScene.unity
  TeamConfig.asset / SystemConfig.asset
  Ellen/    Config、Prefab、Actions、RouteSets、Timelines、MigrationMap
  QingYi/   Config、Prefab、Actions、RouteSets、Timelines、MigrationMap
  Editor/   副本制作与转换、差异清单、验收用例
  Runtime/  仅场景启动组合；角色装配复用已有实现
```

- 两套副本均使用新 GUID。动作、路由集、完成后续动作、过渡表及角色专属时间轴的内部引用全部映射到副本；模型／动画等只读资源可以继续借用原引用。
- 青衣以全部 41 份旧动作及真实引用闭包为起点，而非只迁 Idle／普攻。按实际脚本类型识别路由集；不依赖同名类型的 AssetDatabase 短名搜索。
- 按字段转换优先级、目标列表与顺序、配额、继承、触发策略、输入阶段、输入修饰、额外条件、AND／OR／反转、提交操作、窗口和过渡参数。已有正式业务扩展能够表达的直接复用，不重新简化设计。
- 提交操作需沿用已有 Skill 需求／费用逻辑；不因新条件类型拆分而丢掉原来“通过时消耗”的行为。
- 转换使用 Unity 序列化／资产 API，不手拼 SerializeReference YAML，不用纯文本替换类名假装完成类型迁移。重复引用、无法转换的类型和外部动作引用分别输出差异；未处理项阻止宣称“完整迁移”。
- 两角色复用正式 PlayerInputBindings 和生成访问器；不另建原生输入资产副本，不手工拼按键监听。原始／平滑／残留移动仍由现有业务扩展提供。
- 角色空受击配置不作为映射成功处理。若补受击测试动作，先核对 FBX 子资源及用途，明确临时 ID／缺表；不补造正式 Parried／击飞内容。支持不到的受击类型保留可见缺口。
- 映射表覆盖已迁移的旧动作→新动作引用；青衣可先记录这 41 组真实配对，不依赖空受击配置凑出一条假映射来启动。需要新增受击描述时再追加其明确配对。Ellen 副本同样保留已有受击描述，并补齐本批实际需要的外部动作配对。
- 根动作之外的支援／外部动作明确加入既有 Host 预载入口；不在切人 Tick 内同步加载，也不新增缓存。

## 6．关键时序与失败语义

**初始化：** 配置总控 → 预载两角色根动作及外部入口 → 使用原生成／上下文装配 → 等待两名新 Player 和桥就绪 → 备用角色待机并关闭输入 → 激活初始角色。不能把 entity.Init 返回或 IsRuntimeInitialized 当成 Player 已就绪。

**输入交接：** 同一次切人调用先断开出场 Player 的接收并清除其旧输入请求，再按原步骤交接；只有入场角色就绪、存活且获控制权时启用其输入。备用角色继续播放／Tick，不禁用组件或共享输入源。开启响应不重放之前的 Started／Held；按现有输入基线约定处理持续按住。

**切人来源：** 物理切人经新绑定集→当前角色路由→项目执行事件进入原队伍管线。旧 InputProvider 的 SwitchNext／SwitchPre 直连在新队伍中禁用；不能让同一次按键同时走两条切人链。相机仍需要的旧输入接口只作为新封装数据的业务适配，不读原 InputAction、不启动旧采集。

**支援：** IncomingPlacementPipe 继续产生 CalculatedStartTime；正数传给新 SignalEvent 的 startTime，0 传 null 保留旧规则和过渡表。目标、预警、轻重招架、契约及 Pending 切回例外不丢失。原字段 InvincibleDuration 存在不等于已执行无敌：核对实际消费者，不能因 Pipe 名称含 Invincible 就宣布效果已迁移；无现存实现时记录，不借迁移偷偷新增玩法。

**退场：** 保留 Pending／PlayingExit／Completed／Cancelled 及 ActivationVersion。绑定实际退场请求与 Session／PlaybackId；完成回根动作后仍在播放 Idle，不应被误判为退场动作还没结束。重复切回使旧任务失效，旧会话回调不能隐藏新主控。原有时间轴通知继续生效；若需要区分迟到通知，在业务事件附加可选会话身份，不能改通用 ATEditor 为队伍专用。

**异常：** 准入先检查新角色就绪、必要事件绑定与准备状态，再执行身份／显隐改变。请求 Accepted 和指定动作 Started 分别报告；执行期拒绝不回退旧 Controller、不自动 ForcePlay、不伪造退场或支援成功。身份已交接后不引入整队自动回滚；保持明确的当前控制者，报告失败并按实际任务结果收束退场，具体分支在 PT05 的局部实现中核对。

**死亡与关闭：** 复用前批死亡出口。后台死亡不能恢复输入，过期退场不能重播死亡角色根动作；复活不自动接管控制。卸载先终止本队伍请求／监听及角色 Player，再按原所有权释放对象／上下文；重新初始化不重复订阅。

## 7．分步任务与交付点

| 任务 | 交付 | 停止边界 |
|---|---|---|
| PT01：青衣迁移清单与副本资产 | 41 份源动作及引用闭包、类型对应、缺项清单；创建双角色隔离目录，完整转换动作／路由／时间轴／过渡 | 不修改原资产；未知类型不静默删去，不运行队伍 |
| PT02：双角色装配与就绪 | 两个 Prefab 复用现有新角色装配，分别提供根动作／映射；预载与就绪等待；必要的受击测试副本 | 不各写临时角色逻辑，不开放未就绪切人；不补造正式受击内容 |
| PT03：队伍动作访问接点 | IPartyActionAccess、项目适配及 TeamManager／SwitchExecutor 最小可选装配；旧默认路径保留 | 不复制 Manager／执行器；不同时接两份队伍或旧／新输入源 |
| PT04：切人意图与输入交接 | 保留请求上下文／方向或槽位；复制适配出场与控制交接 Pipe，立即同步 InputEnabled | 不等下一 Tick 才关旧角色；下一位／上一位不可丢成同一路默认事件 |
| PT05：退场生命周期 | 绑定实际退场会话、自然完成／打断／切回取消、待机回根及关闭清理；复用队列与显隐算法 | 不按任意 IsPlaying 判断完成，不依赖旧播放器，不误隐藏重新激活的成员 |
| PT06：切入与支援 | 复制适配入场事件 Pipe；保留放置计算、动态起点、预警和契约；已有资产支持的支援接线 | 不只换事件名称；缺支援／受击资产明确拒绝，不偷偷强播或重做招架算法 |
| PT07：双角色场景交付 | 新 PartyScene／启动组合，单总控双 Player，一名主控；旧怪物作为敌人，旧单角色场景保留 | 不切正式入口，不迁移怪物 AI，不开放尚未支持的完整旧 UI |
| PT08：编译与静态校验（本轮调整） | 已保存资产／引用／映射／场景接线、源文件哈希与最终编译校验；原运行测试和真实 PlayerLoop 按用户要求不执行 | 不把静态校验写成运行通过；不自动进入正式替换 |

PT01 已交付：QingYi 41 动作／20 路由集／38 时间轴，Ellen 44 动作／25 路由集／43 时间轴；含受击描述和两份迁移映射，共 218 份资产。资产位于 `Assets/Test/ActionSystemPartyScene`，仅为制作完成 Unity 编译与导入，未运行队伍或测试。566 份输入源文件及 meta 哈希变化 0。逐项来源／副本 GUID、类型转换与差异见 [PT01 制作清单](../实施证据/ActionSystemPartyPT01/映射与差异清单.md) 和 [转换规则](../实施证据/ActionSystemPartyPT01/转换规则.md)。

用户确认副本保留旧配置现状并标注：AssultAid 的跨角色目标映射到本批 Ellen 副本，正确目标后续单独确定；两处无 GUID 的动作引用实际为文件内自身引用，未丢失。两处混合 OR 条件、共享执行目标引用与配额字段保留；新旧配额计数范围、点击时间域差异在 PT08 核对。青衣空受击条目不补造，切人方向留待 PT04。

PT02—PT07 已连续完成开发与 Unity 编译，输出双角色 Prefab／配置及 `PartyScene.unity`。原队伍新增可选动作访问接点，三个动作相关 Pipe 复制适配；未复制 Manager／执行器／空间算法。上一位输入由原请求和生成访问器识别，副本复制 2 条对应路由。退场绑定独立请求／播放身份，支援沿用目标、预警、契约及动态起点。

PT08 已按用户最新要求完成静态校验：222 份 SO，85 动作、45 路由集、81 时间轴及 85 组显式迁移映射可加载，保存的场景没有重复预放角色；566 份源资产及 meta 哈希变化 0；最终编译／校验退出码 0。未执行 Test Runner、真实 PlayerLoop、三槽方向、玩法或姿态检查。完整证据与确切修改范围见 [本批交付说明](../实施证据/ActionSystemPartyPT02-08/交付说明.md)。

本子计划按调整后的范围完成并停止。下节原验收清单继续作为未来运行验收内容，不表示本轮已经逐项通过。

## 8．验收内容

- 两个角色各自配置可加载，旧路由／目标顺序／过渡未丢失，所有内部引用为副本；未知转换项有明确处置。
- Ellen／QingYi 的模型、Avatar 和动画走默认 Handler；原有属性、费用、移动、命中、Buff 等正式扩展复用，无第二套 Controller／Director 驱动。
- 一次物理切人只产生一次请求；上一位、下一位及槽位提示正确。双人上一位／下一位结果可能相同，需用三槽隔离夹具额外验证方向，不能用双人结果掩盖信息丢失。
- 同一调用内交接输入；后台不响应，连续持键切人及快速切回不留下旧请求或伪造输入，后台动作仍正常推进。
- Pending 切回保位，PlayingExit 切回恢复碰撞与指定动作；退场自然完成后即使 Idle 持续播放也能正确隐藏，旧回调不隐藏新主控。
- 原黄光招架／红光避险选择、窗口、动态起播偏移、目标和契约保持；不支持的支援或动作明确拒绝。
- 未就绪、缺事件／缺预载／窗口不允许分别可定位；不伪造切招成功，不发生无人受控或双人同时响应。
- 主控／后台死亡、队伍关闭及重建后没有迟到播放／隐藏、重复订阅或共享输入误停。
- 原正式资产与源码改动清单分别核对：资产不变；必要旧代码仅为列明的可选装配／访问接点。旧默认路径和前批 8 个定向用例按受影响范围回归。

人工姿态／视听、完整 AI 几何交战、Player 构建和性能另列结果，不并入上述自动测试通过率。

## 9．回退与后续

不自动提交／推送。实施前记录当前工作树及本批确切文件副本，备份与编译证据放在不会随 Unity 启动清理的目录；不能再把项目 Temp 当持久回退点。回退只撤销本批文件／接点，不 reset 或恢复其他 Agent 的修改，已有 GUID 不变。

本批完成后再制定 TyrfingInfested 的动作、受击计时／AI 通知与请求出口迁移计划，然后才讨论正式场景替换。先前讨论的可选 FSM／动作包不纳入本批；HitEffect 打断力及移除动作韧性继续遵守延期条件。
