# E05-04-B　前台个人喧响 v01

2026-12-16 · [子计划](../../../docs/实施计划/E05-04_数值与战斗反馈子计划_2026-12-16.md) · [录屏分析](../../../docs/玩法设计/喧响与伤害跳字.md)

[左侧录屏、右侧同值试排](Compare.png) · [艾莲 1×](Preview.png) · [青衣 1×](Swap.png) · [2× 细节](Large.png) · [分层](Layers.png)

## 查看方式

- 以 100% 查看 Preview 和 Swap。沿用[现有状态栏预览](../PartyStatus-v01/README.md)中的双人截图作定位底图。排列顺序为 0340 PTS、1000 喧、2000 特、3000 极、3000 极带连携×2。青衣换到前台时另做一张满档对照。生命值和后台角色均沿用旧截图。本次为离线合成。
- Compare 取用户[录屏切片](../DecibelDamage-Reference/Index.html)的 0340、1086、2015、3000 和 3000 连携×2 五组。右侧用同一组拆件重排。两档英文副标取渐显中间态。色相、亮度和星芒位置只作静帧示意。Layers 从上到下是黑底、主字、副标、星芒与柔光。
- 头像高 64 对应录屏 89，首轮换算系数 0.72。以 Content 左上为原点，向右、下为正，带等级的黑底约从 (10, 142) 开始，低档约从 (180, 142) 开始。主数字字高约 50，PTS 约 31，等级字约 81，副标约 20。数字 1 采用窄进位。低档起点以 0340 的轮廓与主行对齐试排，略靠右于早期估计，待确认。
- [样图集](SampleAtlas.png)和[切片表](SampleAtlas.json)使用 2× 制作尺寸、左上原点、8 像素片间距。24 片含 0–9、PTS、三级中英文字、连携、乘号、三段底板、星与柔光。计数复用数字。数字和等级共用渐变坐标，允许副标单独渐隐。亮星与字面黑星共用星形，字形本身不挖固定缺口。
- [第一张生成母图](Source/Rank.png)取用户录屏作参考，极字有固定星形，已弃用该字。[第二张生成母图](Source/Extra.png)补极字、数字和事件拆件。生成字形经人工选区和字面宽度校正，非录屏中的原始字体。底板遮挡部分、渐变与字距为估计值。
- 在项目根运行 `node ArtSource/HUD/Decibel-v01/export.cjs`，依赖 Tools/UIArt 中的 sharp。导出时逐片核对 Alpha，按 50% 不透明度阈值检查 100 对相邻数字的同行净距。脚本写入本目录，不触及 Unity 资源。

## 04-C　正式接入

四档样张已经确认。新增[事件副标母图](Source/Events.png)，用 Alpha 提取支援攻击、破招、属性异常。原样张与正式版分别导出。[正式图集](Decibel.png)为 1024 × 832，含 27 片，[坐标清单](Decibel.json)与图集同源。Unity 采用 Multiple、Full Rect、PPU 100、双线性、无 MipMap、无压缩。切片依赖由[正式面板](../../../Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/StatusPanel.prefab)直接持有。

[单人 0340](Unity/HUD-340-None-1200.png) · [双人 1000](Unity/HUD-1000-None-1200.png) · [三人 2000](Unity/HUD-2000-None-1200.png) · [青衣 3000](Unity/HUD-3000-None-1200.png) · [连携×2](Unity/HUD-3000-Chain-1200.png) · [支援攻击](Unity/HUD-149-Assist-1200.png) · [破招](Unity/HUD-2015-Break-800.png) · [属性异常](Unity/HUD-1830-Anomaly-800.png)

以上 8 张图为 Unity 2022.3.44f1c1 的 D3D11 编辑器预览，使用预设输入与示例头像。没有经过实战触发。重做时在已有隔离工程放入同版状态面板、UI 代码、角色素材和图集及其 meta。把 [DecibelAuthor.cs](DecibelAuthor.cs) 临时放进 Assets/Editor，STATUS_OUT 指向本目录的 Unity 子目录，执行 DecibelAuthor.Run。该入口会保存隔离工程中的导入设置与预制体，按切片名保留 ID。更新主工程时检查引用和差异，保留原有 GUID。

- [前台读数](../../../Assets/GameClient/2_Presentation/UI/Modules/RoleStatus/DecibelReadout.cs)是 Content 下的共享 UIWidget。仅绑定前台实际值和上限，后台仍按各自比例更新。数字向下取整，增长用 0.15 秒追赶，回退、扣费、换人和入场回填直接定位。分档按实际值，跨满档有短闪与大星芒。Image 共用默认材质，字面用顶点色扫色，星芒、黑色缺口与柔光独立。
- 本机连携与快速支援首次切入确认后分别显示「连携」和「支援攻击」，1.2 秒后恢复英文或收底。一次确认计一次。当前测试怪物每次失衡只允许一次成功连携，「连携×2」仅作排版示范。破招与属性异常须有明确的权威事件后再绑定。
- 后续实战核对临界值、快速换人、重复同步、终结技扣费与拒绝返还、重连、HUD 隐藏恢复和双端归属。编辑器截图仅覆盖静态显示。
