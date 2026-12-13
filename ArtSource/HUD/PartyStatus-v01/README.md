# 小队状态栏 · 2026-12-13

[参考图](Source/Reference.png) · [正式面板](../../../Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/StatusPanel.prefab) · [切图母稿](PartyStatus.psd) · [Unity 素材](../../../Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/RoleStatus/Party)

## 比例与切图

参考截图主位头像约 139 × 49，以现有 180 × 64 头像和 1920 × 1080 Canvas 为准。黑底 680 × 82，左右固定 386 与 48，横向九切中段，副位每人增加 238。空队隐藏整块，单人、双人、三人宽分别为 680、918、1156。副位头像 104 × 38，专属条挂点按主位的 0.58 缩放。头像和专属计数从角色配置取得。

[生成的数字母图](Source/Digits.png)按轮廓切成 0 至 9 与斜杠，字腔留出采样余量。每格 48 × 64，6 列 2 行，最后一格空白。正式面板使用同一张多精灵图集和预置 Image，生命数值向上取整，宽度不足时字形与字距等比缩小，整行保持居中。其余轮廓和渐变按参考图的比例在 [export.cjs](export.cjs) 中参数化，离线输出透明 PNG。运行时使用既有 HP / MP 边缘流动材质，条形贴图保留独立 0–1 UV。

从项目根运行 `node ArtSource/HUD/PartyStatus-v01/export.cjs`，生成 Export、字形检查图和含 13 个图层的 PSD，校验图层像素。PSD 是切件原尺寸排版，屏幕位置以 UGUI 为准。修改后只同步相应 PNG，保留已有 meta 和切片 ID。

## UGUI 与预览

[StatusPanelAuthor.cs](StatusPanelAuthor.cs)记录本次隔离制作过程。仅在已有隔离工程内临时放入 Assets/Editor，配齐正式脚本、角色资源和 PNG，设置 STATUS_OUT 为预览输出目录后运行 StatusPanelAuthor.Run。该命令会写入测试工程中的导入设置和预制体。日常运行无需该脚本。

- [一人低血量](Unity/Party-1-1200.png) · [双人](Unity/Party-2-1200.png) · [双人换位](Unity/Party-2-swap-1200.png) · [三人](Unity/Party-3-1200.png) · [缩小预览](Unity/Party-3-800.png)
- 以上是 Unity 2022.3.44f1c1、D3D11 隔离预览场景的局部截图，使用示例数值和第三人头像，未调整队伍存档。左侧橙条读取每名队员的 Decibel 及其属性上限，右侧为能量与强化特殊技阈值。喧响来源和终结技消耗由玩法层负责。
- 暂停按钮通过 StatusPanelModule.PauseRequested 发出请求，未接菜单、光标切换或时间控制。护盾与其他外部状态本次不显示。
