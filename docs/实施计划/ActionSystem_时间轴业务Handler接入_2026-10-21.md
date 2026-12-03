# ActionSystem 时间轴业务 Handler 分步接入计划

日期：2026-10-21。状态：HB01—HB06 约定范围已开发交付；本轮实际编译及旧业务场景副本定向验证通过，非全量验收。证据见 [隔离场景验证说明](../实施证据/ActionSystemBusinessScene/验证说明.md)。BE01—BE04 亦包含在该源码编译与场景接入中，其余分支仍待专项验证。

## 1．目标与范围

让新 ActionSystem 播放真实业务时间轴时，继续使用原实体、运动、属性、Buff、命中管线、相机、生成物和队伍服务。默认动画、VFX、音频继续使用 ATEditor 内置能力；有具体项目差异才覆盖。业务只装配 Player 与集中接入层，不手动创建 Director 或默认动画 Handler。

本计划交付的是时间轴业务服务及必要的播放状态交接，不是正式角色切换。旧 ATAdapters、旧动作及时间轴资产保持原样；需要调整的 Handler 先复制到集成层再局部修改，行为无需调整的类直接实例化复用。Ellen 试点中的独立战斗管线、临时表和角色状态不进入正式接入层。

## 2．当前源码的具体接点

| 已核对位置 | 现状与影响 |
|---|---|
| `ActionPlayerInitializationOptions.TimelineServiceProvider` | 已能按服务覆盖；外部服务的更新／释放由提供者负责，不需要再设计注入框架 |
| `ATEditorPlaybackAdapter.BindRouteWindows` | 新 Controller 的路由窗口优先；其他服务依次查询覆盖、Director 既有提供者，最后由 Director 补默认能力 |
| `ATServiceFactory.ProvideService` | 会返回旧实体 ActionController、读取旧 InputProvider，并使用静态 owner 缓存，不能整体挂到新 Player |
| `DirectorDefaultServices.GetService` | 已提供动画、骨骼、VFX、音频、变换、运动窗口、几何检测、目标归并与观察出口；默认动画会获取／补齐并初始化 AnimComponent |
| `ATTransformHandler`、`ATMotionWindowHandler` | 多数算法可保留，但输入来自 RoleEntity.InputProvider；新链路须改读 BE02 MovementInput |
| `MovementComponent.OnAnimatorMove`、`DefaultRootMotionHandler` | 都有根运动处理能力；新实体接入必须选定唯一位移处理路径 |
| `ATHitHandler` | 已允许注入效果查询、原 HitPipeline 和播放身份；仍通过 ActionResilienceHelper 查询当前动作 |
| `ActionResilienceHelper.GetCurrentActionResilience` | 只读旧 ActionPlayer.CurrentAction，不能认为注入新 Handler 后所有下游自然正确 |
| `ATAttackWarningHandler.CheckPartyCanParry` | 读取旧支援动作资产和 incomingRole.ActionController.SkillCostHandler；应沿用支援规则，替换费用检查入口 |
| `CombatWarningManager` 内的标记／契约查询 | 仍读取攻击者旧 ActionPlayer.IsPlaying／CurrentTime；迁移攻击者时必须处理这些状态交接 |
| `ATParryWindowHandler` | 自身成功事件和攻击者反震指令都发往旧控制器，且支援配置仍是旧动作资产类型 |

以上是相关源码核对，不是运行结论。第一批的类型迁移、服务装配和实际时序仍需在独立测试阶段验证。

## 3．变化点与约束

- 稳定部分：原配表／属性／Buff／HitPipeline／运动和队伍规则；这批不重建它们。
- 必须变化：输入读取、当前动作身份、播放时间、路由触发入口及 Handler 的实例生命周期。
- 资产边界：新旧 ActionConfigAsset 是不同类型。读技能 ID 可以继续用旧配置的 ID；请求新动作必须有明确的资产映射，不能按名称猜测、强制转换或偷偷回旧控制器。
- 所有正式文件／类不加 ZZZ 前缀；保留原 GUID/meta，不移动或覆盖旧资产。新复制脚本使用新 GUID，不修改原序列化类型。
- 不改变外部 Tick、输入采集和逻辑／表现时间分工。只有宿主一条动作驱动链，不用本批重新实现 Update／FixedUpdate 模型。

## 4．方案选择

| 方案 | 收益 | 代价与结论 |
|---|---|---|
| 整包调用旧 ATServiceFactory | 接线少 | 会重新带入旧控制器、输入和缓存所有权，不采用 |
| 每个服务和所有业务模块重新实现 | 可以统一外观 | 丢失已验证行为，扩大迁移量，不采用 |
| 按服务覆盖：默认能力保留、稳定业务类复用、差异类复制适配 | 改动可逐项对照，旧业务可继续运行 | 接受少量隔离复制，以及明确列出的旧播放状态接点；采用 |

## 5．目标架构与职责

```mermaid
flowchart TD
    Host[原业务装配点：后续接入] --> Services[ActionServices / MovementInput]
    Host --> TS[TimelineServices：每个 Player 一份]
    Host --> Player[ActionSystemPlayer]
    TS -->|TimelineServiceProvider| Player
    Player --> Controller[新 ActionController]
    Controller --> Director[Player 自动装配的 ActionDirector]
    Director -->|路由窗口| Controller
    Director -->|业务服务覆盖| TS
    Director -->|未覆盖的通用能力| Defaults[ATEditor 默认动画 / VFX / 音频 / 检测]
    TS --> Copies[复制适配：变换 / 运动窗口 / 预警 / 招架]
    TS --> Reuse[复用：Buff / 物理 / 相机 / 事件 / 生成物 / 命中]
    Copies --> Existing[原实体 / 运动 / 战斗 / 队伍服务]
    Reuse --> Existing
```

拟新增文件位于 `Assets/GameClient/1_GamePlay/ActionSystemIntegration/Timeline/`：

| 类型 | 职责与来源 |
|---|---|
| `TimelineServices` | 每 Player 一份，按现有服务类型返回实例；借用 ActionServices、Player、MovementInput。未覆盖服务返回 null，保留默认链；不返回旧 IRouteWindowHandler，不另管资源加载 |
| `TimelineTransformHandler` | 从 ATTransformHandler 复制，保留实体位移／碰撞／朝向算法，仅替换移动输入读取 |
| `TimelineMotionWindowHandler` | 从 ATMotionWindowHandler 复制，保留原运动窗口，起手对齐改读新原始输入 |
| `TimelineTargetFinder` | 将既有实体 TargetFinder 动态接到 IATTargetFinder；不在 Director 存固定目标，不启用另一套默认自动索敌 |
| `TimelineAttackWarningHandler` | 复制原预警注册／解除和黄红光规则，改用共享的只读技能要求检查 |
| `TimelineParryWindowHandler` | 复制原招架窗口／拼刀时序，改接新角色路由事件，保留原管线与顿帧 |
| `PlaybackStateAccess` | 集成层内只读访问新／旧实体的当前动作 ID、播放状态和时间；不缓存第二份会话，不发指令，不驱动播放 |

名称为本批目标名；无需差异的旧类不为“统一名字”再包一层。其他新增辅助类仅在对应任务出现实际复用时引入。

## 6．逐项复用与适配

| 服务／旧实现 | 新链路处理 | 保留／替换内容 |
|---|---|---|
| IAnimationHandler / ATAnimationHandler | 使用默认，不注入旧包装 | 默认 MAnim 后端；不重新手动构建动画服务或图 |
| IBoneGetter | 默认 | 保留实际模型／Animator／Avatar 层级；不按常见骨骼名称重建模型 |
| IVFXHandler、IAudioHandler | 默认 | 不因为旧项目有 Manager 就强制覆盖。确有项目混音／池要求时单列覆盖，不能出现双重回收 |
| IRouteWindowHandler | 新 Controller 内置 | 集成层不提供旧控制器 |
| ITransformHandler、IMotionWindowHandler | 复制适配 | 保留原 MovementComponent 规则，替换旧输入读取；两者一起接，避免叠加默认根运动 |
| IATTargetFinder | 小型动态适配 | 使用原 GetEffectiveTarget 语义；查询无目标返回 null 是业务结果，不等于服务缺失，不触发默认索敌 |
| IPhysicsHandler / ATPhysicsHandler | 直接复用独立实例 | 原重力、碰撞排除、抗推和垂直速度能力，不改运动模块 |
| IBuffHandler / ATBuffHandler | HB03 复制局部适配 | 原 StatusModule.Buffs；补重复退出、实例匹配和本播放清理，不重写 Buff 容器 |
| IEventHandler / ATEventHandler | 直接复用 | 原 CharacterTimelineEvent／ATGlobalEvent；不要和路由 EventDefinition、ExecuteEvent 混为一个输入通道 |
| ICameraHandler / ATCameraHandler | HB03 复制局部适配 | 复用原相机控制器；补本播放创建实例的清理，不把输入／相机字段加进 Director |
| ISpawnHandler / ATSpawnHandler | HB03 复制局部适配 | 原管理器已初始化；用生成句柄消除时间轴重复初始化。生成物类型与原大盘不变 |
| ICrossFlashHandler / ATCrossFlashHandler | 直接复用 | 原领域事件和表现消费者 |
| IHitHandler / ATHitHandler | 优先直接复用并注入播放身份 | 原效果表、目标去重和 HitPipeline；先补下游当前动作读取，再宣称正式可用 |
| IAttackDetectionHandler | 默认几何采样 | 不重写检测／采样预算与目标去重 |
| IAttackTargetResolver / ATAttackTargetResolver | 复用项目归并 | Collider 归并到 CharacterEntity，保持检测结果与业务目标身份一致 |
| IAttackObservationHandler | 仅在使用中性 AttackClip 的内容中注入 | 已有 ATAttackObservationHandler 可复用，但必须有明确效果映射。缺映射不能称为已有伤害链路 |
| IAttackWarningHandler、IParryWindowHandler | 复制适配 | 保留预警／招架算法和原服务，替换已识别的旧动作接点 |

旧 HitClip 自带 DetectConfig，先保持原配置链路；不为了统一而全量改为中性 AttackClip。后者如实际使用，沿用观察的动作、片段、采样标识建立显式业务映射；不要从示例硬编码或重新猜测配表 ID。本批不额外新建一套命中编辑器。

## 7．设计原则与取舍

- 使用现成的服务覆盖契约隔离通用库与业务，不增加 DI 容器、通用服务总线或新的 Handler 继承树。
- 为保留原算法，接受差异类的小范围复制；无需变化的实现直接复用。新规则只维护在新接入层，旧副本保持原有角色链路。
- 为复用原 HitPipeline／预警管理器，接受极少数旧代码读取接点的适配。仅复制外层 Handler 无法替换这些内部查询；复制整套管线又会违反复用目标。
- 下表列出的旧文件修改是计划候选，尚未实施；对应任务执行时检查本次差异，不顺带整改其他旧架构。

| 必要旧接点候选 | 允许改变的范围 | 保持原样 |
|---|---|---|
| ActionResilienceHelper.GetCurrentActionResilience | 当前动作 ID 改经 PlaybackStateAccess 读取；旧实体仍返回原动作 | 韧性表查询、比较规则、HitPipeline |
| CombatWarningManager 及其标记／契约中的旧播放查询 | 改经同一只读入口取得是否播放／时间；明确新 Player 接管后不回退到闲置旧播放器 | 标记列表、锁定优先、覆盖判断、契约与预裁决规则 |

HB04 已明确实际所有权判据：同对象挂载 ActionSystemPlayer 即选择新播放链，初始化中、停止、禁用与 Shutdown 后都不回读旧动作；显式移除组件才恢复旧读取。宿主负责停止旧驱动，避免双系统同时推进。不按 IsPlaying／IsInitialized 选择后端，不增加 Player 接口或全局影子状态。

## 8．生命周期与时间规则

1. 原业务服务先就绪；创建 MovementInput、ActionServices、TimelineServices，再把 Provide 委托传给 Player 初始化。Director 仍由 Player 管理。
2. TimelineServices 持有本实例的 Handler，禁止沿用旧工厂的静态 owner 缓存。Stop 时 Process 负责片段退出；宿主 Shutdown Player 后再释放本实例服务，不能在回调仍执行时先销毁依赖。
3. 自己创建的标记、窗口、订阅和片段管理状态要能清理；借用的运动／Buff／队伍／配置服务不由接入层 Dispose。原服务已有生命周期的，沿用其契约。
4. 业务实体继续由原 MovementComponent 应用根运动；覆盖 IMotionWindowHandler，避免同时构造默认运动窗口桥。不能只设置 Director.ApplyRootMotion=false 就认为处理完毕：当前核对只见其声明／属性，未见本文件内的消费链路。
5. 动画采用默认自驱动／速度同步，不新增 Tick 动画后端；旋转使用现有实体时钟语义，采样位移不再次无条件乘倍率。默认表现时钟与实体慢动作如何同步，在运动任务中核对实际入口，不混用两个驱动。
6. 原模型／Avatar 层级保留；由后续场景验证确认姿态和根运动。不能把 T-Pose 修复成手动拼一个偏离正式链路的动画 Handler。

## 9．分步任务与停止点

每次只实施一个任务；开发交付后检查差异、更新状态并停下。HB01—HB06 约定范围已开发交付，后续经用户授权完成源码编译和旧业务场景副本定向验证；详细范围见本计划开头的证据链接。

| 任务 | 具体交付 | 停止点与依赖 |
|---|---|---|
| **HB01：服务组合与所有权** | 新建 TimelineServices，接现有 TimelineServiceProvider；明确本实例缓存／关闭，默认能力留空，新路由窗口不覆盖。只提供已可直接复用的基础业务服务 | 不接正式角色、不手动创建 Director、不调用旧工厂；不宣称全部 Handler 已可用 |
| **HB02：运动、目标与输入** | 复制 Transform／MotionWindow，改读 MovementInput；新增动态 TargetFinder 适配，接原物理服务，明确唯一根运动路径和时间同步接点 | 不改原运动算法／旧 InputProvider；不把示例的 DefaultTransform 替身搬入正式层 |
| **HB03：生命周期服务补齐** | 复用 Buff／事件／相机／生成物／十字闪光；核对片段退出与实例关闭清理，缺口只在集成层必要适配 | 不重写原模块；默认动画／VFX／音频不替换，不新增统一业务事件枚举 |
| **HB04：真实命中与播放状态** | 明确 Player 播放所有权判据，提供只读 PlaybackStateAccess；接原 ATHitHandler 与效果表、注入新播放身份；必要时修改 ActionResilienceHelper 的单一读取接点 | 不复制 HitPipeline／属性／受击框架。旧 HitClip 先可用；中性 AttackClip 有实际资产时再接已有观察桥和显式映射，不做假配置 |
| **HB05：预警与支援要求** | 复制预警 Handler；将现有技能要求只读逻辑在集成层复用给费用／预警，不借旧 Controller 检查费用；按清单适配管理器旧播放查询 | 旧支援配置先只用明确动作 ID 查询要求，未迁移资产不伪装为新动作引用；不改黄红光、预裁决算法 |
| **HB06：招架与指令交接** | 复制招架 Handler，自身成功事件通过生成 InputAccess／新 Controller；保留拼刀、原效果／顿帧与原实体状态；明确攻击者指令目标 | 首轮新角色对旧怪物，旧攻击者仍走原真实受击入口；新攻击者的动作请求依赖下一批明确资产映射。不得把旧资产强转成新资产、也不以空回调标为全量完成 |

HB01—HB06 约定范围已开发交付。HB04 已调整 ActionResilienceHelper 的单一读取接点；HB05 已适配 CombatWarningManager 的旧播放查询；HB06 支持新角色对旧攻击者，明确拒绝尚无受击映射的新攻击者反制。旧业务场景副本的首轮定向验证已通过，完整人工交战及其他分支仍待验证；正式实体／队伍消费者、受击／支援资产迁移和切换仍另列下一批。

## 10．独立验证与完成判据

开发阶段不自动编译、运行测试、Computer Use 或独立 Review。进入测试阶段后按实际已交付任务验证：

- 默认链：自动 Director／AnimComponent，真实模型姿态，基础 VFX／音频；没有手动动画替身。
- 运动链：新输入的原始／平滑／残留向量与动态目标，移动／停步／转身，根运动只应用一次，慢动作／暂停语义一致。
- 生命周期链：根动作进入、切换、打断、关闭和重建后，Buff／相机／标记／生成物没有本实例残留；其他实体不受误清理。
- 战斗链：效果来自原表、属性由原管线修改；当前动作韧性取新会话；原多段取消使用新播放身份；预警匹配／提交／领域事件传递正确。
- 招架链：新角色对旧怪物的成功事件、顿帧和攻击者受击保持原时序；未迁移的攻击者路径明确记录，不作为新旧全量迁移完成证明。
- 兼容链：未迁移角色仍按旧链路；第一批 MovedFrom 与新配置实际导入没有丢引用。既有 T08 结果不覆盖 BE／HB 的后续改动。

实际角色回归需要下一批实体装配的隔离入口：先停用该实例旧动作／输入驱动，再启用新 Player。不能一边保留旧角色完整自动初始化，一边挂新 Player 做“双系统同时运行”的验收。测试用例和场景另行制定，不在本计划偷偷改角色初始化。

HB06 代码完成也只表示这批约定范围开发齐备，最终正式替换还需要后续消费者／资产迁移及实际验收。

## HB01 开发交付（2026-10-21）

- 新增 Timeline/TimelineServices，与同对象 Player／ActionServices 组合，直接提供 TimelineServiceProvider。按实例懒缓存原时间轴事件和十字闪光 Handler；不手动装配默认动画／VFX／音频，不注入旧路由窗口或旧工厂。
- 当前两个 Handler 无订阅／外部资源所有权；Dispose 仅清自身缓存，可重复关闭，关闭后不允许继续 Provide。宿主先 Shutdown Player，再释放组合和 MovementInput，不由组合接管原业务生命周期。
- 本轮先修复用户报告的 CS1061：CombatWarningOperation.Requirement 原本解析到父命名空间旧条件，现用明确别名引用新条件的 FindMatch；源脚本 meta／GUID 保留，无已配置该新提交操作的资产引用需要迁移。
- README 更新初始化与关闭示例、当前覆盖范围。仅直接差异／类型引用／UTF-8／meta 核对；未编译／测试／启动 Unity，未接正式角色或修改旧业务／原资产／通用库。

下一任务 HB02：复制适配运动与目标查询，接 MovementInput 和原物理服务，明确根运动唯一处理路径；HB03 仍负责其余生命周期服务接入及已接事件／闪光的生命周期核对。

## HB02 开发交付（2026-10-21）

- 复制新增 TimelineTransformHandler／TimelineMotionWindowHandler，局部替换旧 InputProvider 为 MovementInput；目标统一经 TimelineTargetFinder 动态读取原有效目标，原物理 Handler 每实例复用。TimelineServices 同时覆盖变换／运动窗口／目标／物理，默认动画／视听与新路由窗口不变。
- 额外核对出 MovementComponent.ApplyExitAlignment 的旧输入接点。在新运动窗口副本内克隆 SnapToInputDirection 片段，屏蔽副本的旧退出读取，再用新 Raw 按原规则完成退出对齐；源片段不改，其他过滤／相对对齐／碰撞算法不变，无原运动模块修改。
- 唯一根运动路径仍是原 MovementComponent.OnAnimatorMove，不构建默认根运动桥。时间接点沿用 Player.Tick(scaledDeltaTime, EffectiveScale)，后者只同步表现倍率；保留原旋转 Clock.DeltaTime，不改旧时钟树、不新增自动更新链。
- 组合关闭丢弃本实例缓存；运动窗口退出由现有 Process.Stop／Exit 执行，不全局重置原模块。README 已记录实际覆盖范围、复制差异和后续实体调用约定。
- 仅直接差异／原文件未变／接口与编码／meta 核对；未编译／测试／操作 Unity，未改旧角色、旧运动源码、资产、试点或通用库。实际根运动／慢动作／碰撞／模型层级仍需独立场景验收。

下一任务 HB03：接原 Buff、相机、生成物等生命周期服务，核对停止／打断／关闭清理；不提前接命中、预警或招架。

## HB03 开发交付（2026-10-21）

- 接入 Buff／角色相机／生成物。检查实际 Process 后确认不能直接照用三份 Handler：旧 Buff 未登记退出会按 ID 删除；相机自然结束只 OnExit、不会触发销毁；生成物已由管理器初始化，Process 还会再初始化并清空实体时钟。三者均复制到集成层局部修正，原源码保留。
- Buff／相机改为本次播放的服务，由 ProcessContext 缓存和现有清理回调释放；不增加 Controller 事件监听或新的生命周期总线。原 AddBuff／相机转发算法复用，退出配置保留，不全局清容器／解锁相机。
- 生成物仍由原 SpawnObjectManager 初始化／登记／托管；返回的 ISpawnObject 句柄对第二次 Initialize 不再执行，其他生命周期调用转发真实对象。没有第二套池／大盘，不统一回收独立存活对象。
- Buff 清理只处理登记且仍匹配的实例，重复退出不按 ID 删除新实例；同一播放重叠登记最后退出才清理。原容器同 ID 共享行为仍在，跨来源独立撤销不在本批设计。
- 原事件无待回收状态，十字闪光按表现层时长继续播放；运动窗口沿用 Process.Stop／Exit。README 已记录具体清理边界，未把退出回调的存在当作运行验收。
- 只做直接复制差异／原文件未变／接口／UTF-8／meta 核对；未编译／测试／启动 Unity。未改原业务容器／相机控制器／生成物管理器、核心库、旧资产、试点或正式角色。

下一任务 HB04：真实命中、播放身份与 ActionResilienceHelper 当前动作读取接点；HB04—HB06 未实施。

## HB04 开发交付（2026-10-21）

- 新增 PlaybackStateAccess，以同对象 Player 组件的存在明确播放归属；初始化、空闲、禁用、失败和 Shutdown 后不读旧播放器。未挂组件的旧实体仍读原 ActionPlayer；移除组件及恢复旧驱动由宿主负责，不新增全局注册表或通用库接口。
- 直接读取 Director 当前 Runner.Context 的 ActionSession 元数据及 PlaybackId。源码核对发现 Started 通知在驱动结束后派发，晚于零时刻 OnEnter，故不以 Controller.CurrentSession／IsInitialized 判断首次命中，避免读空或误读上一动作。
- TimelineServices 直接实例化原 ATHitHandler，沿用 ConfigManager.TbHitEffect、HitPipeline.Default，注入新上下文身份。原 MultiHitDriver 比较同次 PlaybackId，暂停保留，结束／打断／失败／Shutdown 后返回 0；不复制多段协程或命中管线。
- 必要旧改动仅 ActionResilienceHelper.GetCurrentActionResilience 的动作 ID 读取；保留原技能韧性表和计算公式。其他旧 Handler、属性／受击模块、角色装配、原资产和试点不改。
- 中性 AttackClip 保留默认几何检测并复用 ATAttackTargetResolver；当前试点攻击时间轴使用旧 HitClip，本步不创建无实际资产需求的效果映射。生成物继续通过 SpawnData 使用所注入命中服务，不重建生成物大盘。
- README 与实施状态已更新。仅检查本次差异、实际成员／接口引用、UTF-8／换行与 meta；未编译／测试／启动 Unity。真实伤害、首帧、多段取消和新旧混用行为待独立验证，未宣称新受击动作／支援指令已完成迁移。

下一任务 HB05：复制预警 Handler、复用技能要求检查、适配 CombatWarningManager 的旧播放查询；HB05—HB06 未实施。

## HB05 开发交付（2026-10-21）

- TimelineAttackWarningHandler 复制原预警 Handler，保留下一位队友、支援类型／轻重动作选择、黄红光规则、标记及时间字段，仅把旧 Controller 费用检查改为原技能表 ID 的只读检查。
- SkillRequirements 提取 SkillCostOperation 的原比较与费用支持检查，两处共用；费用提交流程、空动作跳过、Condition 释放要求及非零非固定费用拒绝规则不变。预警只检查不扣费；缺表或属性明确不满足，不沿用旧 Handler 的缺表放行。
- TimelineServices 按 ProcessContext 创建预警副本，并注册 Dispose 解除自己登记的标记；不 Clear 全局预警，不提前释放原管理器保留的威胁会话。单标记／片段退出／停止行为沿用原设计。
- CombatWarningManager 中 5 处旧读取接点改用 PlaybackStateAccess（契约处含来源判断和时间读取），增加只读 HasPlaybackSource 以保留旧实体无播放器时的行为。新 Player 为空闲或关闭时仍不回读旧状态；覆盖域、感应、锁定优先、预裁决与队伍模块不改。
- 旧支援配置仅用于取已明确的技能 ID，未迁移资产不视为新动作引用，不在本步请求支援播放。原 Handler、原费用实现、配置／时间轴／角色与试点保持原样。
- 已检查本次差异、复制源未变、引用成员、UTF-8／换行及新 meta；未编译／测试／操作 Unity。真实黄红光、契约时间、停止清理及新旧混用待独立验证。

下一任务 HB06：招架与指令交接；本批代码开发进度 5/6，尚不等于正式角色迁移或运行验收完成。

## HB06 开发交付（2026-10-21）

- 复制 TimelineParryWindowHandler，复用原招架窗口／拼刀契约、ParryRuntimeData、轻重招架参数、TimeManager 及 HitPipeline。TimelineServices 每 Player 缓存一次，正常片段退出清窗口／契约，宿主关闭后释放自身登记；原 Handler／管线／预裁决／受击组件保持原样。
- 自身成功改用当前连接的生成 InputAccess.ParryAid → 新 Controller.SignalEvent，不读 InputAction，不给新 Controller 传旧枚举。声明生成成员依赖；缺失时警告并不启用窗口，切换输入集后动态重新查询，不依赖物理输入开关。路由拒绝明确记录，不把 Accepted 等同实际播放。
- 成功事件仍按配置裁决，需要先进入格挡姿态再顿帧时使用 Immediate。未强制推进动作或修改路由资产。保留成功切招后顿帧完成再反制；回调绑定当前 Controller，Shutdown／重建／释放或实体失活后失效，不取消原时间服务的时钟恢复。
- 旧攻击者仍由原命中管线触发旧受击组件；未生效时沿原预裁决资产创建真实旧指令，缺旧控制器时警告，不伪造受击状态。管线上下文补 try/finally 归还。
- 原管线内部会调用旧 HitReactionComponent，故攻击者已挂新 Player 时在管线前明确警告、拒绝反制伤害及动作，不能仅屏蔽外层兜底指令。原 ParryPipe 调用前的招架标记和免伤短路不改；该组合不算完整支持。新攻击者正式反震仍依赖下一批明确受击资产和消费者映射。
- Dispose 仅在运行数据仍指向自身时清理 ClashHandler／IsParrying 和契约，不重置整个实体。未改旧源码、原资产、角色装配、试点或通用库。
- 已检查本次复制差异、源文件未变、实际 API／接口、UTF-8／换行和 meta；未编译／测试／操作 Unity。代码开发 6/6 不等于运行验收或正式替换完成。

后续：独立验证 BE／HB 当前交付，再单独规划正式实体装配、受击／支援资产与队伍消费者迁移；本轮不自动进入测试或下一批开发。
