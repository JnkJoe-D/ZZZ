# ActionSystem 正式业务接入第二批：角色受击与外部动作请求

日期：2026-10-21。状态：RE01—RE07 约定范围已完成。用户后续授权逐任务编译并连续执行至本子计划结束；实际 Unity 编译通过，最终定向验证 8/8 通过。正式场景／队伍／怪物迁移不在本批完成范围。

## 1．本批目标

让隔离场景中的新角色能接收原命中管线的受击动作请求，并为支援、回根动作等外部请求建立明确的接入边界。继续采用“独立 ActionSystem＋业务扩展＋原业务模块”，不重建原战斗、属性、移动或队伍框架。

第一停止点是“旧怪物命中新角色，新角色能按配置进入新受击动作”。第二停止点是“已接入新受击出口的攻击者，被招架后也能接收新反震动作”。本批不直接切换正式场景或整队角色，也不宣布怪物 AI 已迁移。

HitEffect 打断力与基础＋Buff 韧性的改造继续延期，见实施状态中的延期待办；本批沿用当前比较、数值和配表来源。

## 2．已核对的实际缺口

| 位置 | 当前情况 | 需要处理 |
|---|---|---|
| RoleHitReactionComponent.OnInterrupted | 将旧 ResolvedHitAction 交给 role.ActionController | 复制适配动作出口，不重算伤害或打断 |
| BusinessSceneRole | 不创建旧 Controller，仍沿用基类的旧受击组件 | 为副本显式安装新受击组件；不能挂两套接收者 |
| Ellen_Config_HitReaction.asset | 当前所有方向动作槽均为空 | 先补副本的真实配置，空引用不能靠映射解决 |
| 副本四个 EllenPilot_Hit 动作 | 使用 990… 临时 ID；不是与旧受击动作自然配对的正式资产 | 核对动画、方向及 ID；保留测试身份，不能自动宣称正式配表已齐 |
| MotionAndActionPipe | 负责原方向选择、转向、领域事件和受击钩子；ResolvedHitAction 是旧资产类型 | 保留算法和类型，迁移期在出口显式映射 |
| 新 RequestAction／SignalEvent | 走路由，Accepted 不等于开始播放；没有请求级起播偏移参数 | 保留裁决，单独补实际需要的通用参数 |
| 旧 ActionController 的胜出执行 | 正数 SystemEventPayload.StartTime／DirectAssetPayload.StartTime 覆盖过渡表起点 | 迁移动态起点时须保留该来源及优先级 |
| ActionAndInvincibleTriggerPipe | 支援起手带 CalculatedStartTime，并写原预警／招架上下文 | 后续队伍接入不能仅把枚举换成 EventDefinition |
| TimelineParryWindowHandler | 目前拒绝已有新 Player 的攻击者，避免原管线误调旧受击组件 | 只有新受击出口及映射就绪后，才逐实例放开 |
| LifecycleComponent.HandleDeath | 只停止旧 ActionPlayer | 新角色须补死亡后的新输入／播放停止交接 |
| MonsterHitReactionComponent | 自带硬直计时、回调、当前旧动作检查；MonsterEntity 固定调用其 OnLogicTick | 不能照搬角色的十几行接线冒充怪物迁移 |
| TreeActionAgent | 按 MonsterHitReactionComponent 具体类型订阅 OnHitTimestampChanged | 怪物受击出口替换前必须连同该消费者制定接点 |

这些是静态核对结果；此前场景用例只证明指定场景链路通过，没有证明普通受击、全部方向或正式切人已经可用。

## 3．稳定部分与变化点

保留：原 HitPipeline、受击类型／方向／转向规则、HitReactionRuntimeData、原属性及 Buff、时钟和队伍策略。原动作资产及旧场景继续可用。

改变：旧动作引用如何找到新动作；外部请求送到哪个播放实例；请求结果、生命周期与起播参数如何传递。新增内容全部优先集中在 ActionSystemIntegration，通用库不认识 CharacterEntity、HitReactionType、支援枚举或 Luban。

## 4．约束和数据边界

- 所有映射以明确资产引用为键。旧资产 A→新资产 B，不在运行时按名称或整数 ID 猜测，也不按 ID 合并不同对象。
- ID 可以用于编辑器提出候选，但必须唯一且经确认后写成引用；重复、缺项和类型错误明确报出。
- 映射按角色配置组合共享，同一角色的不同实例可复用只读资产；运行时请求与会话状态各自独立，不使用全局“当前角色映射”。
- 旧 Ellen 受击配置为空：在隔离副本先补齐实际方向动作及其引用。确无旧动作时，允许在测试目录建立有明确对应关系的迁移描述资产，配对到已存在的新受击动作；它仅供旧选择器读取，绝不交给旧播放器。不得用假的非空默认动作掩盖缺配置。
- 四个临时受击动作及其 ID 必须在清单中标明。没有正式技能条目时，不假定它们已有动作韧性或打断力；不得借本批顺手改造数值体系。正式 ID／配表落地另需确认。
- 新的受击目标可能不是根动作静态可达：初始化时把映射中的外部入口交给 Host.PreloadAsync，再初始化 Player；复用 ATEditor 缓存，不新增加载器，不在命中 Tick 中同步加载。
- 迁移期间保留旧 ResolvedHitAction 字段，存旧选择器得到的引用。新会话保存在桥接实例中，不将新资产塞进旧字段，也不改写共享 SO。

## 5．方案比较

| 方案 | 收益 | 代价／结论 |
|---|---|---|
| 外部调用处直接按 ID 查新动作 | 接线少 | 重复 ID、临时 ID 和空配置无法可靠区分；不采用 |
| 立即重做受击配置、命中上下文和整队流程 | 可去掉迁移映射 | 同时改变数据选择与执行，难以定位回归；留待完成替换后的清理 |
| 保留原选择器，明确映射后送入新请求入口 | 判定不重写、可逐项回退 | 暂时维护引用映射和少量迁移描述资产；本批推荐 |

受击请求先保持原路由语义：使用新 RequestAction，复制／补齐副本需要的直接动作路由和窗口。找不到路由时明确拒绝；不能失败后偷偷 ForcePlay。若希望“权威打断结果一律强制播放”，作为单独玩法取舍审阅，不在移植时隐式改变。

## 6．职责与依赖

拟新增类型位于 `Assets/GameClient/1_GamePlay/ActionSystemIntegration/`，名称以实际实施为准，不加 ZZZ 前缀：

| 类型 | 单一职责 |
|---|---|
| ActionMigrationMapAsset | 保存旧动作→新动作的显式引用对；只读共享配置 |
| ActorActionBridge | 每实体关联原实体、新 Player 和映射，提交已映射的外部请求，提供就绪／结果信息；不承担伤害、队伍规则、输入采集或资源缓存 |
| ActionRoleHitReactionComponent | 从原 RoleHitReactionComponent 复制其出口逻辑，改交 ActorActionBridge；沿用原 HitReactionComponent 钩子 |
| ActionMigrationMapEditor | 最小的配对、缺项／重复检查；复用现有资产字段显示，不新建整套工作台 |

ActionRoleHitReactionComponent 可继承原 RoleHitReactionComponent 并覆盖 OnInterrupted，保留基类契约。副本制作时先移除旧接收组件，再安装新组件，使 RoleEntity 的既有 GetComponent<RoleHitReactionComponent> 找到唯一的新接收者；不依靠运行时挂载顺序碰运气，不修改原 Prefab。

```mermaid
flowchart LR
    Hit[原 HitPipeline] --> Select[原受击配置与方向选择]
    Select --> Hook[原 HitReactionComponent 钩子]
    Hook --> Copy[复制适配的角色受击组件]
    Copy --> Bridge[ActorActionBridge：本实体]
    Map[显式旧到新映射] --> Bridge
    Bridge --> Request[新 Controller.RequestAction]
    Request --> Route[原有新路由／窗口／过渡表]
    Route --> Session[Player 独立播放会话]
    Bridge -.初始化收集外部入口.-> Host[现有 Host.PreloadAsync]
```

普通程序请求、系统事件和强制控制保持不同语义，不汇成“失败后强播”的万能方法。回根动作使用新 DefaultAction，并保留源动作到根动作的过渡配置；停播不等于释放借用服务。

## 7．接受的代价与避免的扩展

为保留原选择规则，接受短期的旧到新映射和复制接收器；以后旧配置完成迁移再清理，不现在追求一步消除所有旧引用。

ActorActionBridge 是项目边界适配，不是第二个 Controller。不引入 DI 容器、全局实体注册表、统一命令总线、每种请求一个新接口或新的伤害管线。需要的新请求参数只表达通用播放含义，不能把“招架偏移”“切人类型”写进 ActionSystem 核心。

## 8．Unity 生命周期与结果契约

- 映射／服务在接收命中前就绪。初始化失败、销毁或更换 Player 后，旧订阅及迟到结果不能作用到新会话。
- 请求已接收、目标已开始、自然完成、被打断和失败分别处理。关联 RequestId／会话／PlaybackId，不用 Action.ID 或“当前最近播放”代替身份；订阅顺序须覆盖 Immediate 同步执行早于提交函数返回的情况。
- 本批角色接收器保留原来不管理怪物硬直计时的职责。怪物后续迁移才复制其计时和 AI 通知，不能把“新角色受击成功”扩大为“新怪物全部可替换”。
- 原运行状态、转向、物理和事件仍由原模块维护，接收器不再算一次伤害／韧性。
- 死亡使用原业务死亡通知连接新输入关闭、请求清理及停止播放；复活恢复由宿主的控制权与初始化状态决定，不无条件重新启用输入或重播。事件退订只属于本桥接，不清空全局事件中心。
- 缺映射、未预载、缺允许窗口或新受击出口未安装时显式报告具体原因，不回退给同对象的旧 Controller。

## 9．分步任务与停止点

用户后续授权连续完成本批并逐任务编译。当前 RE01—RE07 均已交付：RE01 映射／描述资产；RE02 外部动作桥与预载；RE03 唯一受击接收者和副本路由／窗口；RE04 单次请求 startTime 覆盖；RE05 有明确出口的新攻击者反震；RE06 死亡与显式回根；RE07 最终 8/8 定向验证。详见 [验证说明](../实施证据/ActionSystemRE02-07/验证说明.md)。以下保留原任务交付／停止边界。

| 任务 | 交付 | 停止点 |
|---|---|---|
| RE01：映射与受击资产清单 | 明确 Ellen 受击方向／动画／临时 ID、旧空槽及新目标；实现引用映射与最小校验，在隔离目录补齐已确定的描述配置 | 不改原配置；无对应动画或正式 ID 决策的项目列缺口，不造默认值；不接角色运行 |
| RE02：外部动作桥 | 每实体连接映射与 Player，沿用 RequestAction，正确报告接收与执行结果；映射入口加入已有预载流程 | 不替换角色／队伍；不新增缓存，不以 ForcePlay 掩盖拒绝 |
| RE03：角色受击出口 | 复制适配 RoleHitReactionComponent，在 BusinessSceneRole／复制 Prefab 安装唯一接收者；补副本直接动作路由与允许窗口 | 仅旧怪物→新角色；不改 HitPipeline／原实体／原配置，不接怪物 AI |
| RE04：请求级起播参数 | 核对通用请求数据到 RouteExecutor 的完整链路，补可选起点覆盖；旧调用正数偏移覆盖过渡起点，未提供时保留原过渡表 | 不只在事件名称转换处丢弃偏移，不改所有过渡表；无业务字段进入核心，不在此接完整队伍 |
| RE05：新攻击者招架反震出口 | 为已安装新受击接收者且映射就绪的实体放开 TimelineParryWindowHandler；管线和兜底都改走其明确出口，旧攻击者保持原路径 | 不按“挂了 Player”直接放行；未就绪者继续明确拒绝，不宣称旧怪物已切新 |
| RE06：死亡与根动作控制接点 | 在桥接／副本宿主接原死亡通知，停止新动作和输入；回根动作走新 DefaultAction 及原过渡配置，清理本实例订阅 | 不重写生命周期、属性、队伍控制权或复活规则，不自动切正式角色 |
| RE07：独立定向验证 | 单独验证受击、缺项拒绝、窗口、重复命中／替换、起播偏移、关闭／死亡和已就绪的新攻击者反震；保留一次真实场景验证 | 不将定向管线注入当作完整 AI／碰撞／视听验收，不自动进入正式替换 |

RE04 的参数形态优先最小的请求级起点覆盖，而非复制整套复合参数默认值，以免覆盖不相关的速度／结束点。RE04 已采用 RequestAction／SignalEvent 的 float? startTime：null 沿用表，非负值仅覆盖本次起点；旧引用桥仅将原业务正数起点传入。该形态在实施前已说明，随后按连续授权落实。需要更多通用参数时按实际调用需求增补。它是本批的局部审阅点，不是授权重构整个 Controller。

### 队伍与怪物的后续边界

队伍接入须沿用原 SwitchPipeline／SwitchExecutor 的策略与状态，不重新发明整套切人：先复制 OutgoingHandlingPipe／ActionAndInvincibleTriggerPipe，仅改动作出口；核对 SwitchExecutor 的固定管线创建接点及 TeamManager 的待机恢复。若固定装配不能注入副本，列出最小旧装配接点再实施，不能把整套队伍复制一遍冒充解耦。

还须迁移退场完成的播放查询、控制权变化到 Player.InputEnabled 的同步，以及时间轴领域事件；仅替换触发器枚举不足以完成队伍接入。这批完成后再制定多角色副本任务，不直接启用原整队资产。

怪物切到新 Player 时，另列 MonsterHitReactionComponent 的硬直／完成中断回调、MonsterEntity 的 Tick 与组件选择、TreeActionAgent 的具体类型订阅，以及 AI 动作请求和重置。不能只解除 HB06 的保护就声称新怪物受击可用。

## 10．验收与回退

后续测试必须区分“数值判定为打断”“路由接受”“受击动作真正开始”。至少包括：

- 在允许窗口内，旧怪物命中新角色后实际进入映射的新受击动作；没有旧 Controller 或双重接收。
- 无映射、未预载、空配置与窗口不允许分别报告，不偷偷加载／强播／伪造 InHitReaction。
- 双实例共用同一配置，命中及回调只影响对应 Player；重复播放同一动作使用不同 PlaybackId，旧回调不清新状态。
- 动态起点随单次事件传递，未提供偏移保持过渡表起点；纯事件路由仍可执行，不能要求必须有动作目标。
- 已就绪的新攻击者可被招架反震；缺少新受击出口的仍拒绝。旧怪物正常受击和反震不回归。
- 死亡、关闭与重新初始化后无迟到动作／输入；根动作恢复尊重当前控制权。

全部验证先使用 `Assets/Test/ActionSystemBusinessScene` 的副本，保留原 GUID／资产。回退只撤销本批明确的新文件及副本变更，不 reset 或恢复用户未提交工作。正式场景切换、完整玩法验收、性能和本次延后的数值改造仍不在本计划自动执行范围内。
