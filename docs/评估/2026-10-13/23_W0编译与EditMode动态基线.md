# W0 第一批整改：编译与 EditMode 动态基线

最新进展（2026-10-14）：后续批次已关闭本文记录的全部 15 项剩余失败，原有 241/241 通过；新增真实 Play Mode 视觉生命周期用例后，全量 **242/242 通过**，V02 已通过，V03 仅部分覆盖。本文下方保留当时的分轮记录；当前状态与失败归因以 `24_动作播放契约与剩余测试归因.md`、`evidence/w0/editmode-results-with-playerloop.xml` 和门禁矩阵为准。

日期：2026-10-14。本批从静态评估进入 W0，处理 Unity 可编译性、测试资产隔离、最小运行装配和 ATEditor 生命周期，并建立 EditMode 动态基线。没有修改配置、Prefab、场景、Build Settings、程序集或目录结构。`Assets/Resources/Shaders/lilToon` 已按用户要求作为第三方插件排除，不再评估或修复其内部实现。

## 1. 改动

### ENG-01：编译阻断

`TransitionConditions.cs` 新增的 `IsStunCondition` 之后残留三层多余右括号。仅删除多余括号并补齐文件结尾换行，没有改动条件逻辑。

Unity 2022.3.44f1c1 随后完成 Assembly-CSharp 与 Assembly-CSharp-Editor 编译，日志包含 `Tundra build success` 和 `Exiting batchmode successfully`，返回码为 0。V01 更新为通过。

### ENG-120：测试资产隔离

`WorkbenchPhase6IntegrationTests` 原先在正式艾莲 Action 目录使用固定文件名，并在 SetUp、TearDown 和 finally 无条件删除。

现在每个测试实例生成唯一根目录：

```text
Assets/__ValidationTemp_WorkbenchPhase6_<guid>
```

测试配置的 `ActionConfigRoot` 指向该根，只允许删除带上述前缀且由当前实例记录的目录。全量 EditMode 完成后没有残留该前缀的目录，正式艾莲路径不再被测试引用。

### ENG-141：ActionPlayer 最小时钟装配

第一轮 EditMode 的 72 个失败中，61 个共享同一 SetUp 根因：`ActionPlayer.Initialize` 无条件访问 `_entity.Clock.EffectiveScale`，而 EditMode 的最小实体装配尚未执行 Awake 时 Clock 为空。

`CharacterEntity.OnLogicTick` 已经把空 Clock 定义为 1×。本批让 ActionPlayer 初始化采用同一默认语义：有 Clock 时读取 EffectiveScale，无 Clock 时使用 1×。第二轮不再出现 `ActionPlayer.Initialize:79` 空引用。

### ENG-142：MovementComponent 的无效自动依赖

`MovementComponent` 的 `RequireComponent` 要求 Unity 自动添加抽象 `CharacterEntity`。Unity 无法实例化抽象组件，使测试场景添加 MovementComponent 失败，随后 5 个 RotationFilter 用例空引用。

现在 `RequireComponent` 只保留可自动装配的具体 `CharacterController`；CharacterEntity 仍由 `Initialize` 显式注入。RotationFilter 定向测试 5/5 通过。

### ENG-40：ATEditor Process 生命周期闭环

Runner 在 Play 时对所有 Process 调用 `OnEnable`，中断时却只对已经进入片段区间的 Process 调用 `OnStop`。未来片段可能已预加载资源或建立订阅，却在归还对象池前收不到中断清理。现在中断会向全部已启用 Process 发送一次 `OnStop`。

Rewind Process 还在 `OnEnable` 订阅时间轴消息。为覆盖自然结束路径，它把幂等退订注册到 `ProcessContext` 的统一 cleanup，并在 `OnStop`、`Reset` 保留防御性退订。新增用例验证自然清理后订阅数回到零；ProcessLifecycle 定向测试 8/8 通过。

### CameraTarget 测试契约修正

三条测试直接调用 `Initialize → OnEnter`，绕过生产 Runner 明确执行的 `OnEnable`，因此 Handler 从未解析。测试改为遵守正式生命周期，没有为了迁就测试改变运行时依赖解析时机。CameraTarget 定向测试 5/5 通过。

### Action Route 测试夹具修正

5 条输入条件测试在 RoleInputAdapter 创建前用空条件绑定 Mock，随后启用控制时没有输入源；现改为先完成最小运行装配，再把 Mock 设置为 fallback provider。另有一条测试要求路由必须恰好有一个动作目标，却与同文件允许纯事件路由的正式契约冲突；已改为验证“动作目标至多一个”。窗口隔离测试的两条路由没有有效执行目标，会被正式分桶逻辑按无效配置过滤；测试现提供合法目标。以上 7 项恢复通过，没有放宽生产校验。

## 2. 验证结果

| 验证 | 结果 |
| --- | --- |
| Unity 编译 | 通过；正常退出，返回码 0 |
| 第一轮 EditMode | 240 总数，168 通过，72 失败，0 跳过 |
| 第二轮 EditMode | 240 总数，209 通过，31 失败，0 跳过 |
| 第三轮 EditMode | 240 总数，218 通过，22 失败，0 跳过；完成 RotationFilter 与首轮 ATEditor 生命周期修复 |
| 生命周期闭环后 EditMode | 241 总数，219 通过，22 失败，0 跳过；新增 Rewind 自然清理回归 1 项并通过 |
| 路由夹具修正后 EditMode | 241 总数，226 通过，15 失败，0 跳过 |
| ENG-141 | 原 61 条 SetUp 空引用全部消失；其中部分用例随后暴露出自身行为断言失败 |
| ENG-142 | RotationFilter 定向测试 5/5 通过 |
| ENG-40 | ProcessLifecycle 定向测试 8/8 通过；CameraTarget 5/5 通过 |
| 测试资产清理 | 通过；无 `Assets/__ValidationTemp_WorkbenchPhase6_*` 残留 |
| 第三方边界 | 初次空图形设备验证曾改变 lilToon `CurrentRP.txt`，已恢复；后续固定 Direct3D 11，当前 lilToon 目录零差异，且已排除在评估与修复范围外 |

最终 V02 仍为失败，不能把 226/241 写成测试通过。

## 3. 剩余 15 个失败

| 失败簇 | 数量 | 当前含义 |
| --- | ---: | --- |
| Action Route / Window / Domain | 3 | 继承历史、即时决选和根动作播放仍与测试装配或现行契约不一致 |
| Monster / Stun / ActionController | 8 | 招架事件、根动作初始化、输入服务、开始时间和完成回调仍有差异或空引用 |
| Input 转向 | 2 | 180 度输入变化与转向条件没有满足既有断言 |
| VisualRotationOffset | 2 | 局部和世界偏航结果与断言相反 |

这些失败包含两种可能：当前实现回归，或测试仍描述旧契约。下一批必须逐簇核对生产调用和目标行为，不能为了全绿直接修改断言。

## 4. 证据

- `evidence/w0/preflight-head.txt`
- `evidence/w0/preflight-status.txt`
- `evidence/w0/eng-01-before.json`
- `evidence/w0/unity-compile-after-eng01.log`
- `evidence/w0/editmode.log`
- `evidence/w0/editmode-results.xml`
- `evidence/w0/editmode-failures.csv`
- `evidence/w0/editmode-after-clock-fallback.log`
- `evidence/w0/editmode-results-after-clock-fallback.xml`
- `evidence/w0/editmode-failures-after-clock-fallback.csv`
- `evidence/w0/rotation-filter-results.xml`
- `evidence/w0/camera-target-results.xml`
- `evidence/w0/process-lifecycle-results-after-rewind-cleanup.xml`
- `evidence/w0/editmode-results-after-rewind-cleanup.xml`
- `evidence/w0/editmode-failures-after-rewind-cleanup.csv`
- `evidence/w0/editmode-results-after-route-fixtures.xml`
- `evidence/w0/editmode-failures-after-route-fixtures.csv`

## 5. 当前门禁

- V00：本轮通过。验证前快照存在，测试临时资产已清理，识别出的渲染器探测副作用已恢复。
- V01：通过。Unity 脚本编译成功。
- V02：失败。测试已真实执行，但仍有 15 个失败。
- V03 及后续：尚未执行。

下一批处理动作路由与怪物行为断言，再处理输入转向和视觉旋转偏移。每一簇先确认当前契约和生产消费者，再决定修实现还是修过期测试。

