# 青衣闪络电压 · 四层素材与正式面板

[交互预览](Preview.html) · [积累状态](Blue.png) · [就绪状态](Preview.png) · [四层 PSD](Export/QingYi-Voltage.psd) · [原片取帧与机制分析](../QingYi-Voltage-v01/README.md)

## 素材与排布

用内置 ImageGen 以用户视频中截取的空槽、蓝条、金条为参考，分别重建[底板](Source/Track.png)、[蓝色带](Source/Blue.png)、[金色带](Source/Gold.png)。保留[提示词](Source/Prompts.md)。[角色能量条的灰色角标](../../../Assets/Content/Source/RawArtAssets/UI/Sprite/Icon/Bar/IconRoleSPPointGrey.png)直接复用，未生成头像。原片有压缩，本版是按比例校准的高清候选，边框倒角、金属反光和光晕仍需目视确认。

主位按 126 × 24 试排，PSD 按四倍尺寸 504 × 96 保存。坐标以左上角为原点，向下为正。副位由 MechanicAnchor 等比缩至一半。[正式预制体](../../../Assets/Content/Unity/Prefab/UI/PanelView/RoleStatus/QingYiVoltage.prefab) 通过 [青衣 UIConfig](../../../Assets/Content/Unity/Serializations/ScriptableObjects/UIConfig/QingYi.asset) 的 MechanicUIPrefab 引用。主位位于头像左下角向右 30、向下 2 的位置。通用面板按队员创建、换位并释放，副位沿用 50% 缩放。

| PSD 图层从下至上 | PNG 与 PSD 尺寸 | PSD 左上角 | UGUI |
| --- | --- | --- | --- |
| [Background](Export/Background.png) | 504 × 96 | 0, 0 | 126 × 24，常驻，无角标、无电压 |
| [FillBlue](Export/FillBlue.png) | 360 × 24 | 72, 36 | 低于 75% 时按当前电压裁切 |
| [FillGold](Export/FillGold.png) | 360 × 24 | 72, 36 | 75% 起按完整电压替换蓝条 |
| [Threshold](Export/Threshold.png) | 64 × 88 | 310, 4 | 16 × 22，居中后向右 22.5，常驻置顶 |

角标中心横坐标为 72 + 360 × 0.75 = 342。PSD 默认显示满长金条，蓝条隐藏，切换两层可单独取图。蓝色与金色只取母图的内部色带，去掉生成时的外溢白边。两层形状一致，切换时无须再叠加一段金条。

## 效果

[Unity Shader](../../../Assets/GameClient/2_Presentation/UI/Shaders/UI_QingYiVoltage.shader) 使用一张 Fill 纹理和局部 UV，按归一化电压控制终点，外发光在纵向和两端平滑衰减。色带和发光共用一次采样，无额外蒙版。UGUI 上使用独立的 Full Rect Sprite、Simple Image，不进图集，关闭 Preserve Aspect 和射线响应。两个填充节点各占 90 × 24，着色器只在中间 6 单位显示实体，余下留给光晕。将节点高度直接设为 6 会导致重复压缩。

视频约 01:19.70～01:20.30 可见金条亮度随时间起伏，02:11.80～02:12.18 可见转金短闪。片段经过剪辑，未能确认持续扫光方向或频率。以下为正式材质默认值。

| 参数 | 蓝色 | 金色 |
| --- | --- | --- |
| 荧光频率 | 0.9 Hz | 1.8 Hz |
| 荧光起伏 | 0.20 | 0.20 |
| 柔光强度 | 0.30 | 0.30 |
| 扫光强度 | 0.50 | 0.50 |

[青衣电压材质](../../../Assets/Content/Source/RawArtAssets/UI/Materials/QingYiVoltage.mat) 沿用 HP、MP 的正弦边缘波动、端点衰减与边光算法。按 MP 的高度频率 2.1 设置，HP 为 6.6。共用速度 1.8、振幅 0.0115、倾斜 0、边宽 0.0089、边光 Alpha 0。波动采样使用中间实体条的高度范围。

跨越 75% 时记一次 `_FlashStart`，约 180 毫秒淡出。重复更新维持金色，初始载入和降回蓝色不闪。[运行组件](../../../Assets/GameClient/2_Presentation/UI/Modules/RoleStatus/QingYiVoltageView.cs) 按角色使用独立材质实例，`_PreviewTime` 保持 -1，使用与 `_Time.y` 对应的时间。入场、换位、网络纠正只同步数值与颜色。

## 试排与复用

- 打开 [Preview.html](Preview.html)，拖动电压或点 74%、75%、100%，可调整起伏、柔光与扫光，重播转金。浏览器使用 WebGL 近似展示，图像亮度受色彩空间和采样影响。无 WebGL 时只显示静态裁切。
- Unity 菜单 `Tools/UGUI/青衣闪络电压试排` 的[编辑器工具](../../../Assets/Editor/Tools/UI/QingYiVoltagePreview.cs)在独立预览场景直接实例化正式预制体。关闭窗口释放材质与渲染纹理，编辑器滑块不会写回正式材质。
- 从仓库根运行 `node ArtSource/HUD/QingYi-Voltage-v02/export.cjs`，读取本版 Source 和项目已有角标，用 Tools/UIArt 依赖生成 PNG、PSD 和带内嵌纹理的 Preview.html。重新生成会覆盖该版导出文件，先另存人工编辑过的 PSD。预览源码在 [preview.template.html](preview.template.html)。
- 已回读 PSD 图层并生成 WebGL 预览。导出目录与项目 Sprite 分开，重导母稿后需保留原 GUID 同步到项目。正式面板已绑定角色专属属性 2020，初始 0，上限 100。技能侧尚未实现积累与消耗，未执行 Unity 编译、运行验证或打包。
