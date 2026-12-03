# E02 多角色目录与远端同步

2026-12-02。基于 [E01 资产与能力清点](../E01/README.md)，实现艾莲、青衣在同一权威地图的双角色试点。

## 预览、发布和回退

- Unity 预览场景为 NetworkActionDemoE02。构建入口为 Tools > Online > Build NetworkActionDemoE02 (Windows)。YooAsset 沿用 Test1，登记试点配置、青衣包和新版地图清单。[试点场景](../../../../Assets/Scenes/NetworkActionDemoE02.unity) · [Collector](../../../../Assets/Editor/Content/AssetsCollector.asset)
- Tools > Online > Publish NetworkActionDemoE02 Data 从正式青衣资产采样，并复制艾莲 D04 的原始发布字节。选择独立服务端发布目录，MServer 以 character-pilot 模式和该目录启动。默认试点使用本机 TCP 33363、KCP 33364。Editor 的本机 TLS 配置为 UserSettings/NetworkActionDemoE02.local.json，配置字段为 controlPort、actionSchema（3）及 certificateSha256。Windows 开发包使用 -online-dev-cert-sha256 加本机指纹。[发布工具](../../../../Assets/Editor/Online/WorldCharacterPilotExporter.cs) · [地图清单](../../../../Assets/Configs/Online/Characters/world-map-catalog.json)
- 角色定义 1 为艾莲、2 为青衣。入场由玩家已激活并持有的角色决定。两端先验角色包，再核对整张地图清单的校验值。回退时使用 NetworkActionDemo、已有 D04 模式和配置。公共动作与原单机时间轴按原引用读取。[客户端配置](../../../../Assets/Content/Unity/Serializations/ScriptableObjects/Common/OnlineCharacterPilotSettings.asset)

## 可发布玩法

| 角色 | 本批内容 |
| --- | --- |
| 艾莲 | D04 的 12 个动作与原过渡表，延续已有走停、跑停、闪避、反向、两段普攻 |
| 青衣 | 待机 141000；走起 141010；走循环 141030；短停 141040；正常停 141050；两段普攻 141100、141110 |
| 固定靶 | 地图内共用一份 HP。双方角色各自按原动作采样时刻、检测范围和伤害倍率结算 |

青衣 Run_Loop 与 Walk_Loop 同为 141030。发布配置绑定 Walk_Loop 的具体资产，客户端按动作 GUID 精确装配。青衣 Walk_Loop 在时间轴 0.5 秒边界重进源动画，服务端曲线按这个周期采样。原动画仍由 Unity 播放。非循环待机完成时自动开始新实例，停步的空完成目标沿用正式根动作语义。二段动画交接容许源资产量化偏差 1 微秒。路由集要求的窗口要在消费时间轴上可达，公共集里的无对应窗口分支随发布裁掉。青衣真实移动 Performed 与 Hold 由 Unity Input System 发出，分别与物理按下、释放绑定到同一输入代次。其他角色的 D04 既有连续移动回流判定保持原行为。

服务端处理根位移、动作裁决、固定靶检测及 HP。StopAtObstacle 按当前地图矩形边界停止整个水平位移。Unity 根据角色与动作实例选择正式时间轴、模型和动画图，各实体有独立播放进度。技能消耗、复杂阻挡、场内切人和怪物 AI 由后续计划覆盖。[青衣导出配置](../../../../Assets/Editor/Online/QingYiWorldCombatExport.asset) · [Unity 会话](../../../../Assets/GameClient/1_GamePlay/Online/OnlineWorldSession.cs) · [Unity 观察端](../../../../Assets/GameClient/2_Presentation/UI/Modules/Online/OnlineWorldView.cs)

## 验证记录


| 校验 | 实际结果 |
| --- | --- |
| 发布和版本 | Unity 正式导出成功。艾莲 D04 的原文件 SHA-256 一致，青衣 7 个动作与正式 GUID 一致，服务端 9 个落地源码文件与编译副本逐字节一致。[发布校验](发布校验.txt) |
| 正式包回放 | 两名角色分别跨过两次走路循环，松开后完成停步和待机回落。艾莲二段在 333333 μs 启动，青衣二段在 416668 μs 启动。两套连段共四次命中，同一靶 HP 500 → 180，修订 4。[回放记录](正式包回放.txt) |
| KCP 环回 | 同地图双角色的首次攻击分别为 140140 和 141100。错指纹、错角色、错包和移动输入代次检查通过。断线移除、重连新实体、跨角色同动作 ID 的目录隔离和 D04 入场移动回归通过。正式双人样本最大快照 127 字节，当前单个 KCP 不可靠载荷预算为 1194 字节。[KCP 验证](KCP验证.txt) |

| Windows 构建 | YooAsset Test1 内置包及 NetworkActionDemoE02 Windows Development Player 构建成功，共 266.4 MiB。构建在 D 盘临时快照中进行，保留了原编辑器中未保存的场景。 |
| Unity 双端 | Unity Editor 与 Windows Player 以两个不同角色进入同图，各自使用正式模型和时间轴。艾莲走起 140010、停步 140050、连段 140140 → 140150，回待机后首击再次接受。青衣走入 141030、停步 141050、连段 141100 → 141110。双方同时记录青衣 1050000 同一命中，将共用靶从 340 扣到 260，随后双方记录艾莲的同一批次命中，最终 HP 100。青衣二段在该实机位置释放成功并播放，第二段命中由正式包回放验证。[艾莲轨迹](艾莲Unity轨迹.txt) · [青衣轨迹](青衣Unity轨迹.txt) |
| 中途入场与重连 | 青衣首次入场时对端正在 140150/6，客户端首个展示直接播放该实例的收招片段。双端复跑时青衣实体 5 退出，重新取票并进入为实体 6。艾莲端观察到离场和重新出现。[中途入场](青衣中途入场.txt) |
| 艾莲过渡复测 | E02 地图沿用正式 150 ms 混合。Unity Editor 单独采样到二段相位 0.016729s、目标动画权重 0.0345。[过渡权重](艾莲过渡权重.txt) |

两台客户端使用同机环回。故障用例由独立 KCP 测试与服务端回放覆盖。原单机角色资产、D04 发布字节和默认联机端口继续沿用既有配置。
