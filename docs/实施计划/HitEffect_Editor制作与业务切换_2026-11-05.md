# HitEffect Editor 制作与业务切换

用户已明确：最终在 Unity Editor 管理 HitEffect，不再用 Excel；旧配置保留但不使用。数值与效果组合均进入 SO，不另拆数值表。

## 公共工作区分类（2026-11-05补充）

- 通过现有管理者 `WorkspaceStore.Load()` 获取公共配置，HitEffect编辑器不保存公共配置路径，也不直接读公共JSON。
- 资产保存稳定WorkspaceId；分类、显示名、排序来自公共配置。左侧为“公共分类→工作区→效果”树；Inspector和新建／复制归属采用同源下拉。
- 已将18组艾莲、15组青衣、6组怪物效果归入对应正式工作区，删除原有自由分类字段；命中ID、效果参数和GUID不变。
- 工作区保存／切换时刷新缓存，窗口获得焦点及手动刷新时重新向管理者请求；OnGUI不读取公共JSON。工作区删除后的效果放入“失效工作区”，未指定归属单列。
- HitEffectId下拉同步按公共工作区ID筛选，移除旧角色别名硬编码。未编译或进行界面验收。

## 当前落地

- 一组命中效果一个 `HitEffectAsset`，包含原ID、名称、分类、说明、有序效果项。效果类型、目标、概率、多段策略、伤害倍率／属性增量／Buff ID、反馈及打断力逐项保留。类型专用字段在编辑器按需显示。
- `HitEffectCatalog` 是正式目录；`ConfigManager` 启动时加载并构建ID索引。普通命中、招架预判与实际招架结算共用该索引。缺目录、重复ID、无效ID使初始化明确失败；不回读旧表。
- `Tools/Combat/命中效果编辑器` 提供分类／搜索、新建、复制、保存、刷新；右侧卡片配置效果，支持排序、增删和Unity撤销。新建资产自动加入正式目录，复制自动分配新ID。
- 时间轴Inspector选择器通过业务Editor注入，ATEditor不直接依赖业务SO或旧JSON。角色招架等HitEffectId属性绘制器沿用既有过滤UI，数据源换为同一SO目录。
- 初始迁移39组、89条效果，保留ID、效果顺序和所有结算值。时间轴与角色上的已有ID不需要批量改写。正式58处非零／零ID字段扫描中没有未登记的非零ID。
- 保留原Excel、JSON、Luban生成类及用户未提交修改。生成Tables仍声明历史表，ConfigManager对该表名返回空数组以阻止旧文件加载；所有正式消费者均使用新SO目录。以后可通过修改Luban表登记再生成来删除空表声明，本轮不手改生成代码。
- 顿帧、命中特效、音效与多段检测参数当前由时间轴DetectConfig提供，本轮不搬动这些字段，不变更伤害、反馈选择、打断力或概率结算规则。

## 数据链路

```mermaid
flowchart LR
    Editor[业务命中效果编辑器] --> SO[HitEffectAsset × N]
    Catalog[HitEffectCatalog] --> SO
    Init[ConfigManager 初始化] --> Catalog
    Timeline[时间轴 HitEffectId] --> Hit[ATHitHandler]
    Parry[招架 HitEffectId] --> Pre[招架预判／结算]
    Hit --> Lookup[ConfigManager.GetHitEffect]
    Pre --> Lookup
    Lookup --> SO
    SO --> Pipeline[原 HitPipeline]
```

## 文件与使用

- 运行时：`Assets/GameClient/1_GamePlay/Config/Combat/HitEffectAsset.cs`、`HitEffectCatalog.cs`。
- 编辑器：`Assets/Editor/Combat/HitEffectWindow.cs`、`HitEffectAssetEditor.cs`、`HitEffectEditorSource.cs`。
- 数据：`Assets/Resources/Settings/HitEffects/HitEffectCatalog.asset` 与 `Definitions/HitEffect_<ID>.asset`，由既有 Settings 采集目录覆盖。
- 打开面板选择分类或搜索ID／名称；编辑右侧效果并保存。现有ID变更不会自动修改引用，F07会检查正式资产中的无效ID。
- 初始化后修改SO数值需重新进入运行，目录ID索引不在战斗中动态重建。

## 执行状态

| 步骤 | 状态 |
| --- | --- |
| 现有消费者与数据盘点 | 完成 |
| SO、正式目录及独立编辑器 | 开发完成 |
| 39组数据迁移、运行时与选择器切换 | 开发完成 |
| F07命中ID检查、现有测试调用方调整 | 开发完成，未执行 |
| 源数据逐字段／顺序核对、旧读取点检索 | 完成 |
| Unity编译、资产导入及Editor人工验收 | 待执行 |
| 普通命中、招架、Buff／属性及保存撤销回归 | 待执行 |

本轮不自动编译、运行测试或Computer Use。当前是开发交付，不是玩法或界面验收通过。后续先编译／导入，再验收编辑器制作流程与命中链路；不追加其他系统重构。
