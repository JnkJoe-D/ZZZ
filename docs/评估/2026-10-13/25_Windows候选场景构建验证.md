# Windows 候选场景构建验证

日期：2026-10-14。继 242/242 EditMode 通过后推进 V07；当前候选场景为 `Assets/Scenes/Test_Player.unity`。

## 1. 构建入口

新增 `Assets/Editor/ZZZBuildValidation.cs`，入口 `Game.Editor.Validation.ZZZBuildValidation.BuildWindowsDevelopment`。构建显式指定 Windows x64、Development、Test_Player 场景、输出路径，并记录 BuildSummary 与逐步消息；BuildReport 非 Succeeded 或异常时以非零退出码退出。

输出：`docs/评估/2026-10-13/evidence/w0/windows-development/ZZZ.exe`。

命令：

```powershell
& 'D:/Unity/2022.3.44f1c1/Editor/Unity.exe' -batchmode -force-d3d11 --burst-disable-compilation -projectPath 'D:/Unity/ZZZ' -executeMethod Game.Editor.Validation.ZZZBuildValidation.BuildWindowsDevelopment -logFile 'D:/Unity/ZZZ/docs/评估/2026-10-13/evidence/w0/windows-development-build.log'
```

该入口不更改 Build Settings，也不表示候选场景已经成为正式发布入口。后续复验需归档旧输出或使用干净输出，不能把旧 EXE 的存在当成本次构建成功。

## 2. ENG-02 编译边界整改

SerializationUtility 的 UnityEditor using、ExportToSO 与 SaveDual 由 UNITY_EDITOR 包围。运行时 JSON 解析接口保留；非 Editor 分支中的旧 SkillSystemContext 改为现有 ActionSystemContext，动画子资产类型判断明确为 UnityEngine.AnimationClip。

修改前核对 ExportToSO、SaveDual 的生产消费者均位于 Editor。未移动已有脚本或改变 GUID、配置字段与序列化类型身份。

构建工具首次编译出现报告计数字段 int/uint 不匹配，已改为与本机 Unity API 一致的 int 后重跑；属于本轮新增工具错误，不列作原项目缺陷。

## 3. 当前结果

实际生成 Windows x64 Development Player，BuildReport 为 Succeeded，但 totalErrors=1、totalWarnings=113，产物 1,266,332,259 字节，构建耗时约 757 秒。EXE 可启动；**V07 未通过**。

异常来自 XLua 的构建后处理 `Generator.CheckGenerate`，提示 Code has not been generated。没有修改 XLua 插件实现；该项作为生成链/启用范围问题登记 ENG-143。构建入口已进一步收紧为 Result=Succeeded 且 totalErrors=0 才成功退出，避免这类“有产物但含错误”的结果被自动化误判。收紧退出码后未重复完整打包，本次历史 BuildReport 原样保留。

隐藏窗口烟测日志 `evidence/w0/windows-player-startup.log` 证明：

- EditorSimulate 自动降级到 Offline，并加载旧 Test1 清单 2026-03-07-138（ENG-103 动态证实）。
- `Assets/Configs/zzz_tbcharacterbase.json` 不在当前包中，ConfigManager 报缺表；启动链仍继续初始化其他服务（ENG-07 动态证实）。
- MonsterStatusPanel.prefab 与 UIGlobalSettingSO.asset 加载失败；部分 UI 使用原生/降级路径继续打开，不能由“面板已打开”推断资源链成功。
- 只完成启动日志烟测，没有验证输入操作、完整战斗或视觉效果。测试 Player 已按本次 EXE 路径及 PID 精确关闭。

新增构建入口解决了“没有可执行构建命令”的一部分问题，ENG-15 仍需正式 Demo 入口与完整启动验收；本轮没有重建 YooAsset 内容包、修正正式资产或执行 Release 构建。

构建中已出现历史 Timeline 的 `ATEditor.HitTrack, Assembly-CSharp` 缺失类型消息，验证了 ENG-100 的发布资产风险。未对这些资产执行自动替换或保存迁移。

完成 Player 编译边界及构建工具修改后再跑全量回归，`evidence/w0/editmode-results-after-player-build.xml` 为 **242/242 通过**。此结果替代本轮较早的 EditMode XML 作为最新代码状态的验证证据；没有因构建异常而忽略功能测试。

## 4. 第三方边界

`Assets/Resources/Shaders/lilToon` 排除内部评估与修复。Unity 构建钩子自动改写两份插件 Shader；构建前已确认目录零差异，构建结束后仅恢复这两项本轮副作用，插件目录已回到零差异，没有升级或修复插件实现。

使用方的 Shader 可达性与 Player 表现仍属于项目发布验证，构建日志中插件自动编译记录不代表对插件内部实现做评审。

## 5. 完成条件

V07 需要 BuildReport Succeeded，并实际启动候选场景、角色/资源成功加载、启动日志没有未处置错误。仅构建成功不等于该门禁通过。V06 资源包、V08 Release 与 V16 性能仍分别验收。
