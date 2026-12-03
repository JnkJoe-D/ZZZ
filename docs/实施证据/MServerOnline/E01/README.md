# E01 联机动作资产与能力清点

2026-12-02 · 静态清点完成。E02 使用本目录的发布候选；实际 Unity 导出、两端装配与玩法验收由 E02 记录。

## 决策

- 艾莲保留 D04 的 12 个已发布动作和 74 条路由作为回归基线。正式单机资产中另有 32 个动作，作为未来能力覆盖的证据。
- 青衣发布五个走停动作与首段普攻。第二段原资产具备动画、检测与路由，纳入同批的前提是共用动画采样边界处理通过。正式资产及正式路由保持原 GUID。
- TyrfingInfested 的两个攻击入口来自正式行为树。E03 可先采用使用扇形单采样的 200050；200040 的前移盒体和多命中时点、真实怪物行为及结算能力单列。

[青衣发布候选与待解约束](E02发布候选.md)

## 基线与入口

客户端清点时基于工作树，Git HEAD 为 c722e5e3ef2594771a09d4954e794b0d552cec18。服务端 MServer 当时的 HEAD 为 7dd1a6f03934173ad1f8a637618f40a9d858964f。D04 正式发布数据存在于工作树，单独按文件内容核验 SHA-256。D04 采用 schema 2、导出器 2.4.1、60 Hz、fullyWeightedSource 混合采样，摘要为 58993e51c1f4fdfcc40900d8524c7afad7520643f727371f94a5b271c0b07637。清单值与 JSON 原始字节一致，12 个条目逐一核对其正式 Action GUID、动作 ID 与 Timeline GUID。[D04 清单](../../../../Assets/Configs/Online/Combat/world-combat-manifest.json) · [D04 动作数据](../../../../Assets/Configs/Online/Combat/world-actions-v2.json) · [已发布条目](D04已发布动作.csv)

| 正式角色 | 业务配置 ID | 逻辑 Prefab 的根动作 | 业务入口证据 |
| --- | --- | --- | --- |
| Ellen | 1003 | 140000 Idle | Config 的三条招架动作与 HitReactionConfig 的四个受击方向入口 |
| QingYi | 1004 | 141000 Idle | Config 的三条招架动作；配置引用的 QingYi_Config_HitReaction 当前 reactionEntries 为空 |
| TyrfingInfested | 2001 | 200010 Idle | MonsterConfig 引用受击、移动、失衡及行为树；独立死亡生命周期停止 AI、ActionPlayer，禁用碰撞并由 MonsterManager 回收，正式动作组中没有独立死亡动作资产 |

角色配置、逻辑 Prefab、业务入口的源行与 GUID 可逐项回查。[入口清单](入口清单.csv) · [ActionCatalog](../../../../Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActionCatalog.cs) · [怪物外部动作来源](../../../../Assets/GameClient/1_GamePlay/Config/Character/MonsterConfigAsset.cs) · [怪物死亡生命周期](../../../../Assets/GameClient/1_GamePlay/Entity/Lifecycle/MonsterLifecycleComponent.cs) · [停止动作的死亡回调](../../../../Assets/GameClient/1_GamePlay/ActionSystemIntegration/ActorActionBridge.cs)

## 资产与流转总量

| 角色 | 正式动作 | 已知业务入口资产 | 由静态动作边达到 | 仅在目录中发现 | 展开后路由 | 已序列化片段 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ellen | 44 | 8 | 33 | 3 | 731 | 485 |
| QingYi | 41 | 4 | 34 | 3 | 603 | 411 |
| TyrfingInfested | 17 | 15 | 2 | 0 | 161 | 88 |

展开后路由按每个消费动作计数，同一路由集可能出现多次。静态可达性包含显式路由和完成边、已定位的正式配置入口，以及目标空时由宿主提供的根动作。运行时还要满足启用窗口、输入阶段、条件与触发时机。自定义扩展可通过代码另发请求；目录中未发现静态入口的动作不据此判为废弃。片段 CSV 分列组、轨道和片段的启用状态、直接动画引用和资源名、窗口、命中配置等。[动作清单](动作清单.csv) · [路由清单](路由清单.csv) · [片段清单](片段清单.csv) · [原生依赖收集器](../../../../Assets/GameClient/Dependencies/ActionSystem/Runtime/Config/ActionDependencyCollector.cs)

Ellen 有 74 条展开路由、QingYi 有 44 条展开路由通过业务事件执行目标工作，其中 ActionRouteTarget 明确为空。清单保留了事件与执行顺序。这些分支不能作为坏引用一并清除。当前时间轴未声明同类同名启用窗口的记录也保留在台账中，其中包含面向不同动作共用的路由集。青衣确认两处不同于零值占位的 Action 指针，仅序列化非零 fileID、缺少外部资产 GUID，分别位于 AssultAid 和 Attack_05_02。它们与所在资产顶层对象的 fileID 相同，须用 Unity 对象值确认是否为本地自引用。AssultAid 的另一条输入路由指向艾莲 140200，其是否有意需要由角色作者确认。均不在 E02 玩法闭环内。[AssultAid 路由](../../../../Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem/QingYi/Actions/QingYi_Action_Attack_AssultAid.asset) · [Attack_05_02 路由](../../../../Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem/QingYi/Actions/QingYi_Action_Attack_05_02.asset)

## 三端能力边界

| 机制 | 资产和当前发布契约 | 对后续的约束 |
| --- | --- | --- |
| 输入与路由 | Unity 原生可使用 IntentCommandTrigger、SystemEventTrigger、AutoTransitionTrigger、DirectAssetTrigger，并保留目标和操作顺序。D04 只发布可识别的移动、停止、闪避、普攻输入及受限自动路由；由服务端规则读取窗口、顺位和输入状态。 | 青衣使用同一个正式 PlayerInputBindings。对共享路由窗口按具体时间轴核对。切人、支援、复杂操作、多目标事件及通用敌人 DirectAssetTrigger 留在后续。 |
| 条件与费用 | 导出器将已支持的输入和条件编译为权威字段。青衣短停附带单一 ShortMoveInputCondition 的全满足条件组，两种普通攻击的 Skill 表费用为空。 | 沿用工作台配置语义，只支持可明确转换且等价的条件。需要角色资源提交、非等价条件或通用运行时扩展时显式新增权威契约。 |
| 时间轴与过渡 | 移动与普攻分别要求一个及两个可播主动画槽位；导出匹配原动画、层和混合时间，使用 60 Hz 根运动样本。客户端从原 SO 复制并保留可播表现；服务器读取已发布路由、动作和根运动，不装配 Unity Animator。 | 校对非循环根动作、完成回落、短停、期间输入和采样精度。不能以服务端位置覆盖本地动画相位来验证过渡。 |
| 根运动与转向 | 艾莲 D04 的平地运动有正式发布基线。青衣起步、步行循环与两次普通攻击使用 StopAtObstacle；首两段攻击还声明从零开始的即时转向。 | 在联机平地样例验证过滤后根位移；若测试加入障碍，另行验证与客户端相同的碰撞语义。 |
| 命中与数据 | D04 v2 仅导出主节点单次扇形检测和确定性的受击者伤害倍率；客户端反馈由权威命中消息触发。VFX、音效等表现资产留给本地，原 HitEffect 还有额外效果与表现参数。 | 青衣 1050000 和 1050010 满足固定靶伤害所需的配置形态。玩家资源增益、失衡、打断、真实受击和敌人其它判定并入对应权威系统。 |
| 资源与身份 | Unity 逻辑 Prefab 用于根动作和采样，纯美术 Prefab 用于联机呈现。角色包 GUID、动作 ID、YooAsset 唯一地址与动画 FBX 子资源是不同的键。D04 的客户端按单角色全路由闭包匹配动作 ID。 | 青衣 141030 对应两个正式资产。发布和客户端绑定须选择同一精确资产。把整份动作闭包按 ID 无条件装配会失败。 |

[移动导出器](../../../../Assets/Editor/Online/WorldActionExporter.cs) · [战斗导出器](../../../../Assets/Editor/Online/WorldCombatActionExporter.cs) · [客户端时间轴绑定](../../../../Assets/GameClient/1_GamePlay/Online/OnlineAuthorityActions.cs) · [YooAsset Collector](../../../../Assets/Editor/Content/AssetsCollector.asset)。服务端对应依据为 MServer 的 Online/World/Actions/WorldActionCatalog.cs、WorldActionActor.cs、WorldActionMotor.cs、WorldCombatTargetState.cs。

## E03 敌人入口

| 候选 | 触发来源 | 权威交付需求 |
| --- | --- | --- |
| 200010 Idle | 正式怪物逻辑 Prefab 的根动作，2.016667 s 循环 | 怪物实体选择自身目录，服务端掌管激活、脱战和回落 |
| 200050 Attack_02 | 行为树 attack-seq-0006 的第二项，攻击距离 3 | 3.516667 s 单动画，0.70000005 s 使用 HitEffect 9000010。逻辑根节点居中扇形可作为首个真怪物命中候选；需支持敌人攻击玩家、受击和移动端观测 |
| 200040 Attack_01 | 同一行为树节点的第一项，攻击距离 5 | 3.8833334 s 单动画，1.0333333／1.2333329／1.8833323 s 三次前移盒体采样，应用 9000000。需要盒形范围及分次结算，预警和客户端反馈按需传递 |

行为树该节点的 attackInterval 为 2.5 秒，怪物 SensorConfig 另有 2 秒参数。依当前 AI 运行路径理解各自职责，接入时不要合并成同一常量。两段正式攻击正常完成后走默认根动作；怪物还有直接 AI 请求、定向移动、受击与三段失衡，具体 ID 与引用见入口表。现有 v2 玩家普攻要求两段动画，敌人分支不能原样套用。[怪物行为树](../../../../Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem/TyrfingInfested/SourceConfigs/TyrfingInfested_BT.asset) · [怪物配置](../../../../Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem/TyrfingInfested/SourceConfigs/TyrfingInfested_Config.asset) · [怪物 Prefab](../../../../Assets/Content/Unity/Prefab/Monster/ActionSystem/TyrfingInfested.prefab)

## 复核

在 Unity 工程根目录执行下面命令，重新读取正式文本资产及 D04 发布数据并生成五张 CSV。直接查看表中 GUID 与源路径可回查原始 YAML。FBX 子动画的 Unity 导入匹配、资源地址可实际加载、动画根运动采样和两端可玩性均须由后续发布阶段验证。E01 未写入 Unity 资产，也未重导出 D04 发布数据。

~~~powershell
python docs/实施证据/MServerOnline/E01/audit_assets.py
~~~
