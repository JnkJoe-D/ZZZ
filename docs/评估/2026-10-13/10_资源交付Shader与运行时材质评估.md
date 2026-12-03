# 第八批评估：资源交付、Shader 收集与运行时材质

日期：2026-10-14。范围为 YooAsset 收集与内置包、`Resources` 目录、当前 `Test_Player` 的材质/Shader 可达性、CrossFlash 渲染资源和 UI 运行时材质所有权。本批仍是静态评估；Unity 编译、Player 构建与内存测量继续受 ENG-01 阻塞。后续边界更新：`Assets/Resources/Shaders/lilToon` 由用户确认为第三方插件，插件目录内部实现排除评估与修复；这里只保留项目资产对其 Shader 的使用方可达性证据。

## 1. 问题与结论

当前资源链同时存在三套彼此没有闭合的交付入口：Build Settings 没有可用 Demo 场景，YooAsset 收集的是 `MainLobby` 和部分旧内容，而当前演示入口是 `Test_Player`；Player 又会把编辑器模拟模式降级为离线模式并读取现有 StreamingAssets 内置包。现有内置包不是一份能够证明当前 Demo 可发布的构建产物。

项目还把约 685.73 MiB 的源资源放在 `Assets/Resources`，其中五个子目录又被 YooAsset 收集。Unity 会把 `Resources` 中的资产及依赖纳入 Player，重叠内容存在重复交付和包体膨胀风险；该数字是源文件体积，不是最终压缩包体积。

当前场景保守可达的 17 个材质都能解析 Shader，角色 Animator 不挂 Controller 是自研 PlayableGraph 路线的预期结构。真正的发布风险是 CrossFlash 仅通过字符串 `Shader.Find` 获得 Shader，且该 Shader 没有资源引用、没有进入 Always Included，也没有出现在当前内置包证据中；编辑器可见不代表 Player 可见。

## 2. 证据边界

资源盘点脚本读取收集配置、当前 Test_Player 外部 GUID 可达闭包和现有 `Assets/StreamingAssets/yoo/Test1`，没有解析 YooAsset 二进制清单内部依赖。`直接位于收集根目录` 只表示路径匹配，不能用来断言依赖最终没有被收集。

| 项目 | 结果 |
| --- | --- |
| YooAsset 包 | `Test1`，11 个 Collector，所有路径存在 |
| 场景收集 | 收集 `Assets/Scenes/MainLobby.unity`；不收集 `Test_Player.unity` |
| 当前场景外部 GUID 闭包 | 442 个路径；14 个直接落在 Collector 下，428 个不直接落在 Collector 下 |
| 现有内置包 | 30 个 bundle，50.22 MiB；BuildinCatalog 版本 `2026-03-07-138` |
| Resources 源文件 | 1507 个非 meta 文件，685.73 MiB；五个 Collector 根位于 Resources 下 |
| 当前场景材质 | 17 个材质，3 个唯一 Shader，未发现材质引用的 Shader 文件缺失 |
| 动画资产形态 | 当前闭包中无 `.controller` 和独立 `.anim`；角色通过 FBX 子资产和 MAnimSystem PlayableGraph 播放 |

证据：`evidence/resource-delivery-inventory.json`、`evidence/render-animation-inventory.json` 及其同名审计脚本。前一份清楚记录了直接路径检查的限制；后一份不分析运行时生成材质、Shader Variant、Animator 行为语义和二进制子资产。

## 3. 资源交付发现

| 编号 | 等级 / 证据状态 | 定位 | 触发与影响 | 推荐改进 / 验收 |
| --- | --- | --- | --- | --- |
| ENG-103 | P1 / 静态配置证实，Player 待验证 | AssetsCollector.asset:33-116；ResourceConfig.asset:15-20；ResourceManager.cs:106-110、192-208；现有 BuildinCatalog | 当前演示场景未在 Collector 中；配置为 EditorSimulate，Player 会进入 Offline 并依赖现有内置包。现有包名和收集内容仍以 Test1、MainLobby、安比等旧入口为主，无法证明 QingYi/Ellen 的当前 Demo 能从干净发布物启动 | 确定唯一 PC Demo 启动场景和包名；由可重复构建命令生成场景、清单及内置资源。清空旧产物后构建 Player，在无 Library 缓存环境启动并完成角色加载、动作、切人、UI 和场景退出；保存 Build Report 与清单 |
| ENG-104 | P1 / 静态体积与配置证实，最终包体待测 | Assets/Resources；AssetsCollector.asset 中五个 Resources 根；StreamingAssets/yoo/Test1 | Resources 有 1507 个文件、685.73 MiB 源体积，同时 Prefab、Settings、Audio、安比动画和 Timelines 又由 YooAsset 收集。Unity 会把 Resources 资产及依赖放入 Player，重叠归属可能重复打包并扩大启动数据 | 只保留最小启动配置在 Resources，其他运行内容迁至单一 YooAsset 所有权路径；逐步替换 `Resources.Load` 兜底。用干净 PC 构建的 Build Report/包清单对照迁移前后体积和重复资产，不能用源目录体积宣称优化完成 |
| ENG-105 | P1 / 静态包含风险，Player 待验证 | CrossFlashRendererFeature.cs:28；CrossFlashPresenterComponent.cs:117-120；CrossScreenFlash.shader；GraphicsSettings.asset | CrossFlash Shader 只由 `Shader.Find("Game/VFX/CrossScreenFlash")` 字符串访问，没有材质或 Renderer Data 序列化引用，也不在 Always Included/Resources。Player 剥离后 Feature 和兜底都会拿不到 Shader，核心战斗闪光可能静默消失 | 让组合根或 Presenter 持有序列化 Shader/材质，或用受控 Shader Variant Collection/资源包显式包含；不要为一个效果把大批变体加入 Always Included。PC Player 实际触发闪避/切人闪光并检查日志、Frame Debugger 与构建清单 |
| ENG-106 | P2 / 当前 UI Prefab 引用，运行待测 | StatusPanelView.cs:138；MonsterStatusPanelView.cs:77；对应两个 Panel Prefab | 角色状态面板每次初始化克隆 6 个材质，怪物状态面板每个池实例克隆 2 个材质，最终移除/销毁路径未释放这些原生 Material；反复打开面板或销毁池可能累计原生对象 | 显式保存本组件拥有的材质实例，在面板最终销毁或池整体 Dispose 时逐个 `Destroy` 并清空 Image 引用。重复打开/关闭角色面板、生成/回收怪物并卸载场景，Profiler 中 Material 数量和 Native Memory 应回到稳定基线 |

`SkillSwitchBtnFill` 展示了相邻模块已有的正确做法：缓存一份材质实例并在 `OnDestroy` 释放。`SkillEvadeBtnFill` 也有相同释放逻辑，但当前没有 Prefab、场景或资产引用，且更新方法尚未接入；它更适合作为清理或后续接线项，不单独列为高等级缺陷。

## 4. 当前结构与真实约束

```mermaid
flowchart LR
    BS[Build Settings<br/>无启用场景] --> Player
    RC[ResourceConfig<br/>EditorSimulate] --> RM[ResourceManager]
    RM -->|Editor| Sim[YooAsset 模拟]
    RM -->|Player 降级| Offline[OfflinePlayMode]
    Offline --> Builtin[StreamingAssets/yoo/Test1]
    AC[AssetsCollector<br/>MainLobby + 部分目录] --> Builtin
    Res[Assets/Resources<br/>685.73 MiB 源体积] --> Player
    Res --> AC
```

约束包括：当前资源地址大量保存为完整 `Assets/...` 路径；动作元数据同时存在 SO/JSON；迁移必须保留 GUID 和子资产引用；现有工作树有用户未提交修改。YooAsset 2.3.17 的清单会登记资产原始路径，因此不能把完整路径加载方式本身判为错误。ENG-101 只针对退回 `Resources.Load` 时没有移除 `Assets/Resources/` 和扩展名。

## 5. 方案比较

方案 A 是先闭合一个可发布 Demo：启用唯一启动场景，统一 ResourceConfig/Collector/内置包，显式包含 CrossFlash Shader，补运行时材质释放，再做一次干净 PC 构建。这能最快得到求职 Demo 的可复现交付证据。

方案 B 是立即迁走整个 Resources 目录并重做所有地址、分组和更新策略。它最终能获得更清楚的所有权和包体控制，但会同时触及大量 Prefab、动作元数据、编辑器预览和序列化路径，当前编译基线尚未恢复，风险过大。

建议先执行 A，再按 Build Report 的实际重复项分批推进 B。迁移单位按角色、UI 或场景内容包划分，每批保持地址兼容或提供显式迁移，不进行一次性目录重排。

## 6. 原则与模式判断

- 资源位置应表达唯一交付所有者。相同运行内容同时依赖 Resources 隐式打包和 YooAsset 显式收集，使生命周期、版本和卸载责任不清楚。
- 动态查找适合可选扩展，不适合没有降级提示的核心战斗视觉。CrossFlash 应有可检查的序列化依赖或清单条目。
- 运行时创建的 `UnityEngine.Object` 需要明确所有者。UI View 创建材质时，也应负责最终释放；池归还和池销毁要区分。
- 自研 PlayableGraph 已是明确的动画播放策略。没有 Animator Controller 不是缺陷，不应为了形式完整再引入一套平行状态机。

## 7. 收益与代价

- 统一 Demo 入口和资源包会删除对旧内置包的偶然依赖，代价是需要明确一份可重复构建配置及一次干净验证。
- 迁出 Resources 可降低常驻内容和潜在重复包体，代价是地址迁移、编辑器预览兼容及内容重建。
- 显式 Shader 依赖可避免剥离失效；若无差别加入 Always Included，会增加变体和包体，因此应只收集实际需要的变体。
- 释放 UI 材质只增加很小的生命周期代码，但必须放在最终销毁点，不能在每次池归还时误销毁仍将复用的实例。

## 8. Unity 专属注意事项

Unity 文档说明 `Resources` 下的资产及其依赖会被放进 Player 的 `resources.assets`，大量使用会增加构建与内存管理成本：[Unity 2022.3 运行时加载 Resources](https://docs.unity3d.com/cn/2022.3/Manual/LoadingResourcesatRuntime.html)。这支持 ENG-104 的风险判断，但实际压缩包体仍需 Build Report。

Unity 也明确提示仅由 `Shader.Find` 名称访问的 Shader 可能不会进入构建，可通过场景材质引用、Always Included 或 Resources 保证包含：[Shader.Find](https://docs.unity3d.com/ja/2021.3/ScriptReference/Shader.Find.html)。项目应选择窄范围显式引用，并结合实际关键字控制变体：[Unity 2022.3 Shader 关键字](https://docs.unity3d.com/cn/2022.3/Manual/shader-keywords.html)。

当前 17 个可达材质使用 lilToon 两个 Shader 和 URP TerrainLit，静态引用均能解析。它只说明文件关系存在，不证明 URP Renderer、关键字变体、深度纹理或多相机行为在 Player 中正确；CrossFlash 多相机问题已记录为 ENG-98。

## 9. 推荐顺序

1. 先修 ENG-01 并取得 Unity 编译基线。
2. 把 ENG-15 与 ENG-103 合并实施：确定 `Test_Player` 或新的 DemoBootstrap 为唯一启动入口，生成新的 YooAsset 内置包和 PC Player。
3. 同批修复 ENG-105，让核心闪光资源由构建系统可见；实际 Player 验证效果。
4. 修复 ENG-106，并用 Profiler 验证面板与怪物反复生命周期。
5. 从当前 Demo 可达内容开始迁出 Resources；每批用构建清单和运行回归确认，再处理历史/未接入内容。

## 10. 验证门槛与完成状态

本批完成了 Collector、ResourceConfig、内置包目录、Resources 源体积、当前场景材质/Shader 引用、动画资产形态和四个 UI 材质组件的静态审查。没有修改生产代码、Prefab、场景、资源配置或规则。

本批没有证明 Player 能启动、包内包含全部当前内容、Shader 变体可用、包体减少或材质实际泄漏量。验收需要一份从干净资源产物生成的 Windows Player、Build Report、YooAsset 清单，以及在该 Player 上完成启动、战斗、切人、UI、场景退出和内存稳定性回归。
