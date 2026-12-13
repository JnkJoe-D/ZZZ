# 青衣 · 闪络电压

2026-12-12，素材和机制分析阶段。[互动试排](Preview.html) · [布局截图](Preview.png) · [逐状态对照](States.png) · [分层母稿](Export/QingYi-Voltage.psd) · [切片坐标](Export/Slices.json)

## 原片能确认什么

用户提供的演示片长约 143 秒，1280 × 720，标称 30 fps。按播放时间取左上角 512 × 104 的局部截图。视频有剪辑、变速、转场和场景光，取帧时间不用于推算正式技能帧数。左栏标注的是播放位置。原片没有电压数字。

| 播放位置 | 可见现象 | 制作判断 |
| --- | --- | --- |
| [00:38.00](Reference/Blue.png) | 头像下有独立的青蓝色细条，约四分之一，三角标记不动 | 与头像右侧的能量区分开 |
| [01:20.02](Reference/Charged.png) 至 [01:20.62](Reference/Spent.png) | 画面介绍重击，金条在发动前后变空。后续字幕描述五次突进 | 计数按一次施放消耗，不能给每次突进各扣一遍。实际结算点以服务端为准 |
| [01:26.50](Reference/Idle.png) | 槽为空，框和标记仍在 | 用于对照空态，0 点也要保留底板 |
| [02:11.80](Reference/Rising.png) 至 [02:11.89](Reference/Flash.png) | 蓝条接近标记后出现一帧浅金白亮光 | 只有从阈值下方进入就绪才触发。亮度与时长需要进 Unity 后调 |
| [02:12.18](Reference/Ready.png) | 标记左侧已经为金色，右侧仍空 | 就绪和满槽分开，金色底板保留未填满的右段 |
| [02:15.57](Reference/Over.png) 至 [02:15.97](Reference/Fading.png)、[02:17.80](Reference/Empty.png) | 连携选择画面结束后金色越过标记，随后整体变暗，空槽继续显示 | 保留延长段。中间有镜头切换，不能据此认定连携选择直接清空或发放电压 |

## 青衣玩法与项目落点

[技能资料](https://wiki.biligame.com/zzz/%E9%9D%92%E8%A1%A3)与[招式说明](https://wiki.bittopup.com/zh-CN/zzz/Agents/350)均给出下列基础规则。这里记录未加影画的基线，未找到能从本片直接读出的版本号或逐段获电表。

- 电属性伤害积累电压。普攻第三段可连续点按维持，停止后衔接第四段。第三段持续时长和电压阈值分别判断，不能用一个状态替代另一个。
- 电压达到 75% 可长按普攻发动「醉花月云转」。起手消耗全部电压，该招自身不回充。最多五次突进后收招，中途松开可提前收招。应在裁决成功时保存消耗前电压再归零，避免伤害计算读到 0。
- 设消耗百分数为 V，额外部分为 max(0, V − 75)。每超出一个百分点，该招伤害增加 1%，失衡增加 0.5%。满槽分别增加 25% 和 12.5%。这是该招自身的收益，与终结一击给敌人叠加的「羁服」独立。
- 终结命中、突进次数和极限闪避影响羁服层数，目标从失衡中恢复时清除。后续应按敌人维护，不能把层数写回玩家电压。资料中的基础数值、影画及敌人分类需要分别校核。

| 现有项目 | 影响 |
| --- | --- |
| [青衣 UIConfig](../../../Assets/Content/Unity/Serializations/ScriptableObjects/UIConfig/QingYi.asset) 已引用 [IconRoleGeneral29](../../../Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/RoleGeneral/IconRoleGeneral29.png)，机制预制体未绑定 | 预览只引用原头像。该配置的 EXSpecialAttackID 仍为 140240，动作图中青衣强化特殊技为 141190。后续核对能量阈值时一起处理 |
| [正式图](../../../Assets/Configs/Online/ActionWorld/world-action-graph.json) 中 1004 的 custom_attributes 为空，[属性快照](../../../Assets/GameClient/1_GamePlay/Entity/Status/AttributeSet.cs) 当前仅识别艾莲与安比 | 电压需要独立属性，2010 已分给安比。按角色实体读取归一化 Progress，不能借用通用能量或取整层数 |
| 141130 可派生 141131、141140。141131 可再转自身或 141150 | 作为连打和收招的核查入口。当前命中效果不能证明具体电压量，不根据视频亮条长度反推每击收益 |
| 141160 与 141170 共用同一条 Branch_01 时间轴和 1050070，技能没有消耗。未检出其他已发布青衣动作引用这两个动作 GUID | [动画导入配置](../../../Assets/Content/Source/RawArtAssets/Animation/Role/QingYi/Avatar_Female_Size01_QingYi_Ani.fbx.meta) 包含 Attack_Branch_01_Enhance 与 Attack_Branch_01_Enhance_End。已有片段可优先试播，尚不能判定为已接入的强化动作 |
| [StatusPanel](../../../Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/StatusPanel.prefab) 的三处头像都有 MechanicAnchor | 复用同一份计数条，副位跟挂点缩小。换位、重入和拒绝回退只恢复当前电压，不重播阈值闪光 |

## 拆件与试排

参考框左上角约 (76,72)，外框 84 × 16，填充左缘 x≈88，右缘 x≈148，标记中心 x≈133。由此得到 (133−88) / (148−88) ≈ 75%。边缘受压缩影响约 1～2 px。使用原截图像素，按轮廓剔除上、下边缘露出的部分场景色。三角和内框保留在底图，减少多层对齐误差。没有重画头像或整张 HUD，也没有用生成模型补造被遮挡的图案。

| 图层 | 切片 | 试排方式 |
| --- | --- | --- |
| [EmptyTrack](Export/EmptyTrack.png) | 84 × 16 | 低于阈值时使用，三角常驻 |
| [ChargeBlue](Export/ChargeBlue.png) | 41 × 6 | 从局部 (12,5) 向右延展，上限为 45 像素 |
| [ReadyTrack](Export/ReadyTrack.png) | 84 × 16 | 达标后替换空槽与蓝条，自带阈值左侧的金光 |
| [OverGold](Export/OverGold.png) | 12 × 10 | 从 (58,3) 向右延展，额外的 25% 映射至 14 像素，给中央标记留 1 像素 |
| [ReadyFlash](Export/ReadyFlash.png) | 84 × 16 | 阈值瞬间的整槽状态。预览按钮用于静态比对，未定稿播放时长 |

试排按 1920 × 1080 的面板参考比例，初选主位 126 × 24，头像左下角向右 30、向下 2，副位 63 × 12。视频未清楚展示青衣在副位，按现有面板 50% 缩放。手动调节位置只影响预览。100% 的末端、颜色和光晕以近满帧估计。高倍图仍能看出视频压缩、外沿少量底色和不同帧的光差，需按原尺寸判断。

执行 `node ArtSource/HUD/QingYi-Voltage-v01/export.cjs` 复用 Tools/UIArt 依赖，从 Reference 重建五张 PNG、坐标清单和 PSD 并回读图层。PSD 默认显示蓝条，查看金色时关掉前两层、打开 ReadyTrack 和 OverGold。查看瞬间亮光时单独打开 ReadyFlash。预览页附加 `#sheet` 显示六组左右对照。当前仅完成静态样稿，待确认位置和样式后再导入、搭建和接线。
