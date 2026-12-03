# 内置输入最小样例

2026-10-20：T07 已迁接 Host／Player，未编译／运行验收。

在独立空场景放一份 **BuiltinInputHost.prefab**，再放 **BuiltinInputSample.prefab**；多个角色共用一份 Host。Host 引用本目录 BuiltinInputSystemConfig.asset，角色只指定根动作并开启输入，Director 由 Player 自动添加。HUD 可关闭／恢复自身输入，不停止动作或共享来源。

在输入窗口 Settings 选择同一份系统配置即可查看路由输入选项，本轮不自动更改项目设置。

开发交付，未编译或运行验收。首次在编译后执行 Tools/ActionSystem/示例/准备包内输入样例（或“准备输入样例（含艾莲）”），通过实际导入的 Action 引用补齐 BuiltinInputBindings.asset。若绑定集已有完整引用则无需重跑准备菜单。

进入 Play Mode 后 Player 等待 Host 与资源准备，再启动根动作。HUD 不转发按键或 Tick；原生引用已补齐时可省略准备菜单，本轮不重写绑定配置。

- 空格：普通 Next + NextHeld。按下经 Started 路由进入 Feedback；Hold 达阈值时最新交互显示 Held。
- Enter：仅 ChargeHeld，达到原生阈值才有 Held 路由；此前 IsPressed 已反映物理状态，无额外 Started/Performed/Canceled。
- Ready 时间轴循环且 Execute 窗口覆盖全段；Feedback 0.8 秒后通过 Default 完成策略回 Ready。Feedback 播放期间没有输入路由。

无模型、动画、移动、业务事件或配表依赖。键位/交互在 BuiltinInput.inputactions 编辑，映射/生成配置在 Tools/ActionSystem/输入配置编辑。代码生成默认关闭，可自行启用查看输出。

准备工具只填空原生引用，重复执行不覆盖已有映射，也不重写动作与时间轴；条目名称和列表排序可改，持久 ID 保持。不再需要准备时可直接沿用已保存的完整绑定集。
