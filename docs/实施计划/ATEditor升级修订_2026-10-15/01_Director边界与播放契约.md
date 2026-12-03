# Plan 01：Director 边界与播放契约

状态：待审阅；只形成方案，未修改功能代码。共同约束见 [总览](00_总览与执行顺序.md)。本 Plan 不改变逻辑/渲染推进算法，该部分由 Plan 02 承接。

## 目标与明确决策

Director 管理时间轴播放、会话身份、开始位置、暂停/停止/Seek、准备提交和生命周期通知。Target、MoveInput、ReferenceCamera、TurnSpeed 不再成为其正式公共业务状态；外部 Handler 继续动态查询。保留旧 PlayAction 的组合请求思路，不把源动作 ExitTime 放入播放器。

默认能力仍自动可用。建议增加宿主级 `UnityActionModules`（暂定名）管理默认后端和池；默认运动/方向绑定放在其配套组件中。外部 ServiceProvider 优先，默认服务补齐缺项；外部服务仍由调用方拥有。无需新 DI 框架。

播放请求建议归并为 `ActionPlaybackRequest`：Timeline、StartTime、BlendDuration 覆盖、单次回调和 Metadata；时钟输入契约见 Plan 02。源退出条件由 ActionRuntime 决策。参数校验与时间轴解析先于破坏现有播放。

## 文件与改造范围

路径前缀：`Assets/GameClient/`。

| 现有位置 | 具体改造 |
| --- | --- |
| Dependencies/ATEditor/Extensions/Unity/Runtime/ActionDirector.cs | 接收组合请求，保留旧 Play 重载作为转发；移除正式目标/输入/相机字段依赖；统一通知身份与时序 |
| 同目录 DefaultActionServices.cs | 拆分宿主级默认服务和会话级租约/约束，改为组合服务装配，不再由默认运动服务反查 Director 字段 |
| 同目录 UnityTransformHandler.cs、UnityRootMotionHandler.cs | 注入方向/目标查询及运动配置，保留可替换 ITransformHandler；窗口按会话释放 |
| Dependencies/ATEditor/Extensions/MAnimSystem/Integration/MAnimAnimationHandler.cs | 区分单次播放控制与宿主动画图释放；停止旧会话不销毁宿主图 |
| Dependencies/ATEditor/Runtime/Playback/Core/ProcessContext.cs | 保留服务获取、PlaybackId 和 Metadata；避免调用方直接改内部 Context 才能传合法参数 |
| Dependencies/ActionSystem/Extensions/Unity/DirectorActionPlayback.cs、Runtime/IActionPlayback.cs、Runtime/IActionTransitionPolicy.cs | 使播放适配能够传完整请求；保留 Prepare→业务 Commit→首帧的约束 |
| 1_GamePlay/ActionSystem/ZZZRoleActionRuntime.cs、1_GamePlay/ATAdapters/Service/ATTransformHandler.cs | 新链接入现有动态目标/输入能力；不把旧适配器直接扩大成新链全量装配，防止根运动所有权冲突 |

## 分批步骤

**01-A：播放契约与动态服务。**

1. 检索 Director 字段、Play/Prepare 和生命周期订阅的全部消费者，登记正式资产与隔离示例使用情况，只读取本批有关路径。
2. 新增请求与带 PlaybackId 的通知结果；保留便捷 Play(timeline, startTime) 转发和必要旧事件兼容，内部只走一条实现链。
3. 为默认运动提供简单绑定组件/查询委托，项目注入 TargetFinder 与现有输入提供者。默认固定 Transform 只是默认目标查询的一种实现。
4. 迁移源码消费者；Director 旧序列化字段先只用于兼容读取，新增代码不再读写它们。完成资产迁移前不直接删除旧字段。

**01-B：宿主与会话生命周期。**

1. 动画图、默认池及可持续表现由宿主模块持有；单次会话持有片段、播放身份、过滤窗口和资源租约。外部图/池不被工具接管销毁。
2. 旧 Runner 中断即停止玩法；旧动画状态可以保留为淡出源，新请求使用 BlendDuration 与 StartTime。旧淡出状态不得再产生命中、根运动或业务事件。
3. VFX/音频按片段生命周期策略处理：强制结束、自然排空或允许跨动作尾迹；不能因换动作统一 Dispose 全部声音/特效。宿主 Shutdown 最终收回其拥有的资源。
4. 明确并发 Animator 占用契约，默认不偷偷接管已有外部控制图。保持运行时动画图跨会话有效，不要求把独立预览也改成相同生命周期。

## 生命周期契约

| 场景 | 约定 |
| --- | --- |
| 成功开始 | 已完成准备和业务提交；更新当前会话；发 Start；随后才允许首帧副作用 |
| 自然到末尾 | Complete 一次；显示收尾遵从模块策略；不得额外发 Interrupt |
| 显式停止/新动作替换 | 对已开始会话发 Interrupt 一次，携带原因；不走自然完成回流 |
| 准备失败或取消 | 不冒充已开始，不发 Start/Complete；返回失败/取消结果，不冒充正常播放的 Interrupt |
| 回调内停止/换动作 | 保留安全点与身份检查，不允许旧调用栈覆盖新会话；单帧极短动作也保持 Start 先于终止通知 |

## 兼容、收益与限制

保留旧 ActionPlayer/ATServiceFactory 正式入口，不顺带重写。迁移到新绑定组件时必须显式复制序列化值、检验 Prefab override 和引用；先在隔离副本演练，不依赖跨组件字段重命名属性。

新增宿主模块会增加一次装配层级，换取明确生命周期及覆盖能力。不会把所有 ITransformHandler 方法拆成独立接口；仅分离真实动态数据来源。完整动画/根运动时间同步在 Plan 02 完成，不能凭本 Plan 宣布高刷和慢动作验收通过。

## 验收与退出条件

- 同一段持续朝向目标的动作，从 A 目标切到 B，下一次查询立即返回 B；改变相机方向或输入来源不需要修改 Director。
- 缺省模块可独立播放；替换动画/运动服务时无隐式默认组件抢占和外部资源销毁。
- A→B 混合期间保留旧姿态参与；旧逻辑不再执行；配置的 StartTime 与 BlendDuration 真正被消费，不只存字段。
- 验证 Start/Complete/Interrupt 顺序、同一 Timeline 连播身份、准备取消、首帧异常、回调内 Stop/Play；费用提交/退款原有行为不得退化。
- 定向回归 ActionDirectorTests、ActionPreparationTests，追加生命周期及动态查询用例；真实动画混合用 PlayMode 验证，不以 mock 证明画面。

交付：请求 API、动态查询默认/项目示例、后端所有权说明、专项结果和实施状态更新。01-A 与 01-B 分开可审；不在本 Plan 执行资产批量迁移。
