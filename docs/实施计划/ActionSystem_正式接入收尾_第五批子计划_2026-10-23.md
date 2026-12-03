# 第五批子计划：正式接入收尾

日期：2026-10-23。状态：F01—F07 已按用户授权完成开发、逐项编译和静态校验；未运行测试、Play Mode 或 Player 构建。最终静态结果为 PassedWithInheritedContentIssues：迁移检查无新增错误，保留10处来源已有的特效引用缺失，不代表全部资源完整或玩法验收通过。

## 1. 目标与完成标准

用户反馈第四批场景运行“正常”，作为继续收尾的依据，不扩写成所有死亡／回池／并发场景均已验收。

本批目标：把已跑通的 Ellen、QingYi、TyrfingInfested 接线整理成正式 Demo 使用的装配、资产与入口。形成“通用 ActionSystem＋正式业务扩展＋原业务其他模块”，正常制作和启动不再依赖测试目录。

完成标准：

- 正式角色由 ActionRoleEntity 装配，怪物复用现有 ActionMonsterEntity；业务不手动创建 Director 或默认动画 Handler。
- 正式角色、怪物、队伍、系统配置及运行依赖均不引用 Assets/Test 下的配置、脚本或临时战斗数据。
- 一份总控管理当前输入集，Player 输入开关和单一实体时钟驱动维持现状；默认资源加载和并发准备继续归 ATEditor／Host。
- 正式 Demo 场景使用原队伍、AI、属性、命中、移动、相机与 UI 机制，只调整与新动作系统交互的接点。
- 可明确恢复到旧正式入口；旧场景、原资产、迁移映射和旧实现继续保留。

本批“完成”分开记录：代码／资产交付、编译／静态校验、人工玩法验收。未执行的阶段不计为通过。

## 2. 核对到的现状与本批选择

| 现状 | 本批处理 |
| --- | --- |
| BusinessSceneRole 仍在 Assets/Test/ActionSystemBusinessScene/Runtime，第三、四批实际复用它 | 复制为正式 ActionRoleEntity，局部调整，保留原试点类与场景 |
| ActionMonsterEntity、ActorActionBridge、TimelineServices、PartyActionAccess 已在正式业务目录 | 直接复用，只补本批必要接线，不另写一套 |
| 输入配置、InputDefinition／事件资产和生成 InputAccess 已在 ActionSystemIntegration/Configuration、Generated | 保持原 GUID 与引用；复用现有 Configuration/ActionSystemConfig.asset，不再造系统配置 |
| 动作／时间轴／角色配置／Prefab 仍有测试目录来源，青衣存在指向 Ellen 动作的已确认引用 | 一次复制整个已使用引用闭包，再跨角色统一重映射，不逐角色孤立复制或删除跨角色目标 |
| 受击、支援、怪物移动／失衡／行为树等配置仍引用旧业务动作 | 本批保留显式旧→新映射，旧引用只作请求身份；后续原生配置迁移另列任务 |
| SkillBtnModule 创建 new PlayerControl，用原生 InputAction 查询键位文本／图标 | 改读 ActionSystem 提供的只读展示查询，外部不再持有原生输入资产或另一套输入实例 |
| StatusPanelModule／SkillKeyModel 主要消费队伍事件与属性 | 保留原逻辑，不因为迁移重写 UI Model／View |
| RoleConfigAssetEditor 的根动作与拓扑检查只认识旧 ActionRoot／Domain | 对安装新角色的 Prefab 显示新根动作入口并按新图检查；旧配置原分支保留 |
| Test_Character／GameRoot 尚未装配新 Host 和新队伍动作管线 | 新增明确的 ActionDemoBootstrap 接正式 Demo；不同时重构两个旧启动入口 |
| Build Settings 只有两个禁用且路径已失效的登记项 | 本批将新 ActionDemo 场景登记为启用入口，保留旧登记项；不把登记成功说成 Player 构建通过 |

选择“复制已验证装配、保留兼容桥、切换独立正式入口”。收益是减少重写、保留可运行回退；代价是短期继续维护迁移映射与旧动作身份。直接更改所有旧配置字段类型并删除旧实现会扩大序列化、行为树和 Editor 迁移范围，本批不采用。

## 3. 目录、类与依赖边界

拟定目录如下；实施时若已有同名内容，先核对并复用，不覆盖：

```text
Assets/GameClient/1_GamePlay/ActionSystemIntegration/
  Role/ActionRoleEntity.cs                    新增：由 BusinessSceneRole 复制整理
  Monster/                                   复用：ActionMonsterEntity 等
  Configuration/ActionSystemConfig.asset      复用：已有正式系统配置
  Configuration/PlayerInputBindings/          复用：输入／事件资产，GUID 不变
  Generated/InputAccess.cs                    复用：输入编辑器负责生成，不手改
  Editor/                                    新增：本批资产归档／接线校验工具
Assets/GameClient/App/ActionDemoBootstrap.cs   新增：由第四批启动组合复制整理
Assets/Resources/Serializations/ScriptableObjects/ActionSystem/
  Ellen/、QingYi/、TyrfingInfested/             新副本：动作／路由／时间轴／配置／映射
  TeamConfig.asset                           新副本：正式队伍配置
Assets/Resources/Prefab/Role/ActionSystem/     新副本：Ellen、QingYi
Assets/Resources/Prefab/Monster/ActionSystem/  新副本：TyrfingInfested
Assets/Scenes/ActionDemo.unity                新副本：正式 Demo 入口
```

模型、动画、音频等已有真实资源继续引用，不复制大文件。复制出来的配置／Prefab／场景取得新 GUID；原文件不移动、不覆写。已有正式扩展不批量改名、移动或更换程序集。

```mermaid
flowchart TD
    Boot[App：ActionDemoBootstrap] --> Host[ActionSystemHost＋正式系统配置]
    Boot --> Team[原 TeamManager＋现有 PartyActionAccess / ActionPartyPipeline]
    Boot --> Monsters[原 MonsterManager]
    Team --> Role[正式 ActionRoleEntity]
    Monsters --> Monster[现有 ActionMonsterEntity]
    Role --> Bridge[现有 ActorActionBridge＋显式映射]
    Monster --> Bridge
    Role --> Player[ActionSystemPlayer / Controller]
    Monster --> Player
    Bridge --> Player
    Player --> Director[ATEditor Director＋默认能力]
    Player --> Services[现有 ActionServices / TimelineServices]
    UI[原 UI＋新输入展示接点] --> Query[ActionSystem 只读输入展示查询]
    Query --> Host
```

动作条件、配表技能消耗、支援事件、业务向量与战斗 Handler 留在业务扩展。通用包只增加实际缺少的中性展示能力，不引入 Ellen／Attack／RoleEntity 等项目类型或固定按键。

## 4. 分步任务

| 任务 | 具体改动与交付 | 校验与停止点 |
| --- | --- | --- |
| F01：正式角色装配 | 新增 Role/ActionRoleEntity，复制 BusinessSceneRole 的属性／索敌／MovementInput／Player／动作桥装配；保留 IActionPartyMember 契约。使用 GetComponent 或受控添加，处理初始化失败、释放和失效代次，避免重复 Player／订阅 | 新类不依赖 Samples／Assets/Test；不创建旧 Controller／Domain／InputAdapter；外部单 Tick，默认动画不重写。本步不替换任何原 Prefab |
| F02：正式资产闭包 | 由第三批队伍＋第四批怪物副本一次收集全部使用资产，建立统一源→目标映射，复制到第3节目录；角色 Prefab 仅换为正式 ActionRoleEntity，怪物复用 ActionMonsterEntity；复制队伍配置并重接成员／Prefab／根动作／迁移表 | 动作、路由集、条件、优先级、策略、输入、执行目标顺序和过渡逐字段对照；含跨角色引用；不得落回旧播放。记录原 GUID／哈希与新映射，不重复转换原始旧配置 |
| F03：制作入口对齐 | 更新 RoleConfigAssetEditor：识别新装配，显示其新根动作／映射来源和跳转，不把空旧 ActionRoot 当错误；复用新工作台的动作／过渡编辑入口，只补正式工作区路径或已有数据源引用 | 保留旧 Inspector 逻辑；不重写工作台界面、不引入 Domain、不新增第三套动作配置；新配置不会引导编辑旧动作树 |
| F04：UI 与输入外围接线 | 调整 SkillBtnModule、KeyBindingDisplayConfigAsset 的必要调用；为包内输入来源／当前连接补最小只读键位展示查询，返回有效绑定的文本与控件路径等中性数据；业务通过生成 InputAccess 选择语义，继续沿用现有图标表和 UI 刷新 | UI 不再 new PlayerControl、不直接读取／启停 InputAction；切角色／换输入集后刷新，缺少语义时显示不可用。StatusPanel、属性及冷却算法保持原样；其他直接输入消费者只改确实绕过封装的动作接点 |
| F05：正式启动入口 | 新增 ActionDemoBootstrap，复制第四批成功组合并引用已有正式系统配置；配表／资源就绪→Host→队伍动作访问／管线→成员就绪→启用 UI；绑定新怪物配置；按已有 F1 波次入口接生成。退出先结束实体／队伍／怪物，再关闭 Host 和它借用的服务 | 不与 GameRoot／旧 Test_Character 并行启动，不重复总控、输入采集、时间驱动或 UI；启动失败不得记录成功、打开半成品 UI 或继续刷怪；保留非动作 InputManager 中仍被相机／调试等使用的能力，不批量删除 |
| F06：正式场景与切换 | 从第四批场景复制 ActionDemo.unity，换正式启动和所有正式配置；登记为唯一启用的 Demo 构建入口；旧 Test_Player、四批隔离场景、旧 GameRoot 和正式源资产均保留 | 静态检查唯一启动组合、无预放重复角色、无运行依赖指向 Assets/Test；正常正式链路不装配旧动作控制器。Build Settings 修改前后清单可回查 |
| F07：编译／校验与交付 | 在另行获准的编译／校验阶段检查本批代码和保存资产，核对原文件保护、引用闭包、映射、输入身份与过渡；更新实施状态、回退说明和已知内容缺项 | 输出通过项与未执行项。停止在本批交付；人工玩法验收另行进行，不自动删除旧实现或开始延期数值改造 |

顺序：F01 → F02 → F03 → F04 → F05 → F06 → F07。每步限定明确改动和结果；不要为相邻任务提前重构整套系统。

## 5. 关键契约与具体限制

### 装配与生命周期

- 新角色继承原 RoleEntity，复用现有属性、生命周期、碰撞、移动与队伍接点。不是重写角色实体。
- 根动作与所有映射外部入口统一交 Host 准备；Player 自动装配 Director。资源加载、缓存、并发去重仍使用现有 ATEditor 能力。
- InputEnabled 由 Player／队伍控制；正式 RoleConfig 不新增 Move、LostMove 或每角色输入集字段。移动扩展继续使用生成访问器及现有 InputConfig 手感参数。
- 异步初始化结束时核对本次实例／代次；新类释放自己创建的订阅与服务，不能关闭借用的全局服务。具体防护只覆盖本批真实重入、退出和生成流程。

### UI 输入展示

- 展示查询必须以当前输入连接及 InputDefinition 为依据，不能拿旧输入资产猜键位，也不能暴露 InputAction／InputActionAsset 给 UI。
- 图标映射继续使用原控件路径配置；新增查询提供生效的绑定信息，原生 API 留在 ActionSystem 内部。
- 不增加重新绑定编辑器、设备切换系统或完整游戏手柄 UI；现有项目若有多绑定，则保留明确的选择规则，不能硬写所有角色固定键。
- 搜索当前 UI 未发现直接读取旧 ActionController／ActionPlayer；不能拿历史报告推断它必须整套重写。已确认要改的是 SkillBtnModule 的 PlayerControl 实例和相关查询。

### 迁移配置与内容缺项

- ActionMigrationMapAsset／ActorActionBridge 本批保留。旧动作引用仍可能存在于受击、支援、AI 等业务配置及映射源字段，必须标注为兼容身份，不要求本批“零旧类型引用”。要求的是不再进入旧播放链。
- 原 RoleConfigAssetEditor 的旧根动作／Domain 拓扑只对旧配置有效；新分支应读新静态动作依赖，不给新系统补造 Domain。
- 青衣空受击条目、Ellen 四个临时受击 ID 缺正式技能表、青衣 AssultAid 跨 Ellen 引用按既有记录保留并在正式配置检查中显式列出。不猜测新 ID、不临时复制动画填空、不把试点 JSON／Buff 测试替身提升到正式业务。
- 正式资产中缺表／缺受击内容须清晰报告；如果影响某项展示，就把该项列为未完成内容，不把“编译成功”写成该玩法已经可用。相关补内容另定具体数据，不能靠无条件放行费用或强制播放掩盖。

## 6. 验证、回退与最终停止条件

执行范围以之后的实施授权为准：只授权开发则不自动编译；若用户授权沿用“逐任务开发＋编译＋校验，无需测试”，则每项完成后进行该项最小编译／静态检查，全部完成后停止。不自动启动 Test Runner、Play Mode、Computer Use、独立 Review、Player 构建或全量评估。

静态验收清单：

1. 正式脚本不引用 Samples 类；正常启动链的运行资产不引用 Assets/Test。
2. 三个实体的根动作、外部入口、路由集、条件、提交操作、动作目标与过渡完整；青衣跨角色目标重接到正式 Ellen 副本。
3. 旧引用仅存在于列明的迁移身份接点；新实体不创建旧播放／输入适配链，默认动画服务不被临时手动替代。
4. 系统配置复用正式绑定集；生成访问器与 Definition 身份不因复制配置变成两份；UI 不创建原生输入实例。
5. 场景接线和 Build Settings 可追溯；原场景、原配置、原 GUID 与隔离基线未被覆盖。Unity API 制作资产不等于运行验收。

回退：实施前保存本批受影响路径、Git 状态与资产哈希；新代码／资产分别列账，记录 Build Settings 的原登记清单。保留所有旧入口，切回旧场景即可选择原装配。撤销本批时只处理本批明确差异，不 reset／批量 restore 工作树。只有用户要求才提交或推送。

人工验收另列：正式场景启动、UI 键位／属性、移动停步、双角色切换与支援、攻击／受击／招架、怪物 AI／失衡／死亡／回池、退出再进入。用户先前“正常”的反馈不替代这些新增正式接点的验收。

**本批结束后另行处理：**验收发现的具体问题；旧配置改为原生新动作引用并解除迁移映射；确认无消费者后清理旧系统／临时副本；Player 发布验证。最后才是已记录的 HitEffect 打断力／移除动作韧性改造。

## 7. 实施结果

| 任务 | 结果 |
| --- | --- |
| F01 | ActionRoleEntity 由原试点复制整理，带装配代次、失败／释放收束、单 Player／External 驱动；Unity 编译通过 |
| F02 | 268份文件闭包复制到正式目录：102动作、49个实际使用的路由集、98时间轴及配置／映射／Prefab；102组映射。主资产及行为树子资产按持久身份重接，逐字段对照通过，不复制美术大文件 |
| F03 | 角色 Inspector 识别新根动作／映射和新静态拓扑；三个工作区指向正式动作目录，共用真实技能 JSON 数据源。原 Sample 身份文件和 ATEditor 配置未改 |
| F04 | 包内新增可选 IInputBindingDisplaySource 和只读展示快照，当前输入连接负责查询；UI 用生成 InputAccess，停止创建 PlayerControl。按有效 bindingMask 下第一条配置绑定展示，使用生效的覆盖路径；未实现重绑界面／自动设备切换 |
| F05 | ActionDemoBootstrap 复制原组合整理：资源／配表／Host／队伍依次装配，成员就绪后开放 UI 与 F1；失败停止启动，退出结束本入口拥有的服务 |
| F06 | ActionDemo.unity 已保存，登记为唯一启用的 Demo 场景；旧禁用登记项及其 GUID、原场景与隔离场景保留 |
| F07 | Unity 最终退出码0；静态迁移错误0，1332份来源文件／meta 哈希不变；10处同源特效引用缺失单独记录。未运行任何测试或 Player 构建 |

证据：`docs/实施证据/ActionSystemFormalMigration/交付说明.md`、`inventory.json`、`static-validation.json`、`file-validation.json`、`F01.log`—`F06.log`、`F07-final.log`。首次资产校验暴露的行为树子资产映射／导入问题及来源匹配工具错误已修正，初次失败日志保留，不把中间失败覆盖成从未发生。

本批到此交付并停止。下一步为正式场景人工验收；旧配置原生化、旧系统清理、缺失特效补齐和延期数值改造均未执行。
