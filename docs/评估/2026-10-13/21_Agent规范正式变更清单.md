# Agent 规范正式变更清单

日期：2026-10-14。状态：评估定稿建议，尚未替换现行 `AGENT.md`、`.agents` 内容或 `.gitignore`。

本清单描述正式整改时要实施的变化。它不在评估阶段自动成为新规则。

## 1. 目标文件结构

```text
AGENTS.md
docs/architecture/project-map.md
docs/architecture/decisions/
docs/engineering/validation.md
.agents/skills/
  action-authoring/
  ateditor-development/
  ui-module-development/
  unity-architecture-review/
```

`.agents` 不应整体忽略。正式 skill、引用资料和可复现脚本进入 Git；缓存、输出、个人配置和临时证据按具体目录忽略。

## 2. 根入口 AGENTS.md

### 必须包含

- 项目名 ZZZ、PC 求职 Demo 定位、玩法参考和当前 Unity 版本入口。
- 中文沟通、UTF-8、代码标识符语言等稳定协作约定。
- 不覆盖既有未提交工作；修改前核查消费者、生命周期、配置源和序列化引用。
- 生产代码、生成代码、第三方源码、Editor 和 Tests 的归属规则。
- 修改公共契约、字段、SerializeReference 类型、程序集或目录前的迁移要求。
- 编译、EditMode、PlayMode、Player 和性能结论的证据要求。
- 项目地图、验证文档、ADR 和专题 skill 的短索引。

### 必须删除或改写

- 将 Server_Game 全部改为当前项目名 ZZZ，并删除旧目录地图。
- 删除 character-config-codex 的调用要求；该 skill 已废弃，不恢复。
- 删除不存在的项目级 karpathy skill 路径；如需要使用用户级 skill，只说明其用途，不把个人机器路径写进仓库规则。
- 删除按代码行数决定是否确认、固定旧 Agent 临时目录等宿主特定规则。
- 删除 UI、ATEditor、角色配置的旧路径和旧 API 示例。
- 将绝对设计口号改为可验证约束：时间域、根运动、GC、工厂、生命周期所有权、命名空间和 MonoBehaviour 命名均按实际边界定义。

### 保持简短

根入口不复制长篇架构原则、完整制作教程或所有命令。稳定约束放根文件；易变化的项目事实放 project-map；命令放 validation；任务步骤放 skill。

## 3. 项目地图

`docs/architecture/project-map.md` 需要记录：

- `0_Framework`、`1_GamePlay`、`2_Presentation`、`App`、`Dependencies`、`Generate`、`Editor`、`Tests` 的当前职责。
- GameRoot、Test_Character、候选 Demo 场景和 BuildPlayer 入口。
- 允许的编译依赖和运行时调用方向。
- YooAsset、Resources、Luban、Protobuf、ActionTimeline SO/JSON 的权威数据与生成方向。
- ATEditor、MAnimSystem、NPBehave 的上游/自研/集成归属。
- 当前例外和迁移状态，避免文档提前描述尚未实施的目标架构。

项目地图在每次目录、程序集、入口或数据权威变化时更新，不在多个 skill 中复制。

## 4. 验证文档

`docs/engineering/validation.md` 以 V00～V16 为来源，正式落地后包含：

- 匹配 Unity 版本的编译、EditMode、PlayMode 和 Player 命令。
- 安全测试过滤只允许作为临时措施；全量门禁的恢复条件。
- Demo 场景、Build Target、资源模式和输出目录。
- NUnit XML、日志、BuildReport、Profiler 与 manifest 的判定方式。
- 生产资产变化检查和失败后的证据保留。
- 目标硬件、分辨率、画质、场景负载和性能预算。

只维护经过实际运行的命令。目标接口与当前可执行入口必须显式区分。

## 5. 专题 skills

### action-authoring

- 读取当前配置权威、ID 规则、角色工作区和可用模板。
- 规划 Action、Timeline、动画、路由、命中、VFX 与配表修改。
- 使用临时复制资产执行预览、Undo、取消、保存和重开。
- 校验 ID、引用、SO/JSON/Luban 一致性和运行时播放。
- 不引用已废弃 character-config-codex，不假定旧 registry 是权威源。

### ateditor-development

- 使用当前 ActionTimeline、Track、Clip、Process、Service 和 Preview API。
- 明确 Runtime、Editor、GameIntegration 的所有权。
- 新增类型同时覆盖 Drawer、运行 Process、预览、序列化和停止清理。
- 验证短片段跨步、Seek、Stop/Play、域重载和保存恢复。

### ui-module-development

- 使用当前 `Assets/GameClient/2_Presentation/UI` 路径和 UIManager 契约。
- 区分 Panel、Widget、View、用户意图和只读表现状态。
- 覆盖加载中关闭、反复 Open/Close、场景切换、订阅退订和绑定代码编译。
- 删除旧 `Assets/GameClient/UI/Modules` 与非 Codex 工作流命令。

### unity-architecture-review

- 保留证据、约束、方案比较、迁移和验收框架。
- 把长模式目录作为参考材料按需读取，不要求每个普通修复输出固定长模板。
- 先找真实变化点和调用链，再决定接口、状态机、Pipeline、工厂或程序集。

## 6. Workflow 处理

- 现有 workflow 若只是人工教程，移动到文档并由 AGENTS.md 索引。
- 需要按任务自动发现和执行的流程，改造成带明确 description、输入、步骤、失败处理和验收的 skill。
- 每个流程只有一个权威版本；旧 API 示例随代码变更更新或删除。
- 不使用不可验证的魔法命令；调用 Unity、生成器或脚本时记录实际路径与输出。

## 7. 规则验收

规则改写后执行四个代表任务：

1. 修复一个有明确复现和测试的运行时缺陷。
2. 在复制资产上新增一个动作并完成预览、取消、保存和运行播放。
3. 新增一个临时 UI 模块并验证生成绑定、加载取消和场景重进。
4. 对一个跨模块改动形成依赖、序列化、迁移和 Player 验证记录。

由未参与规则编写的人或新的 Agent 只按仓库内材料执行。通过标准是入口可发现、路径/API 正确、失败可定位、没有修改正式示例资产、结果可重复。失败时修正文档或工具，不能用口头补充作为长期流程。

## 8. 实施顺序

1. W0 恢复编译和验证入口。
2. 创建 `AGENTS.md`，把旧 `AGENT.md` 的有效稳定约束迁入。
3. 创建 project-map 和 validation，修正旧路径与命令。
4. 更新或建立四个专题 skill；正式文件纳入 Git。
5. 执行代表任务并记录偏差。
6. 删除重复、过期规则与旧 workflow 引用。
7. 规则稳定后再启用自动架构检查；检查行为边界与程序集依赖，命名检查单独维护。

## 9. 不纳入正式规则

- 前任 Agent 或当前 Codex 的产品缺陷、个人偏好和机器专用目录。
- 未实施的目标目录、目标类名或目标构建入口。
- 不能由代码、资产或测试验证的“必须使用某模式”要求。
- 为未来不确定玩法准备的网络、任务、装备或 ECS 扩展规范。
- 把性能目标写成无硬件、无场景、无构建配置的绝对数字。

