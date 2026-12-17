# E05 战斗链路验证

从 Unity 仓库根目录运行，两个命令行项目使用 .NET 10。联机工程与数据包路径均作为外部输入，仓库不包含联调凭据。

```powershell
$online = 'D:/DesKtop/Project/MServer/Online'
$actions = '.tmp/e04-04/04C/formal/ActionData'
dotnet run --project Tools/Verification/PartyRegression -c Release -p:OnlineRoot=$online -- $actions
dotnet run --project Tools/Verification/ClientBoundaries -c Release -- Library/Bee/artifacts/1900b0aPDevDbg.dag/Assembly-CSharp.rsp
```

- PartyRegression 使用正式图。测试在内存调整目标 HP 和无敌配置，验证能量、致死收益、纯收益、分段命中与存活查询。分配对照由同一进程预热后采样。
- [EllenChargeChecks](PartyRegression/EllenChargeChecks.cs) 随 PartyRegression 运行。可用 `Assets/Configs/Online/ActionWorld` 作为正式图目录。仅在内存调整敌人位置和一组初始能量。检查横扫跨片段与跨目标去重、续段独立扣费及降级、快剪与蓄力剪、闪避冲刺、六点封顶、角色归属和普攻消耗。世界步、单独路由与命中采样覆盖范围见[急冻核查](../../docs/实施证据/MServerOnline/E05-01艾莲急冻充能核查.md)。
- [QingYiVoltageChecks](PartyRegression/QingYiVoltageChecks.cs) 使用包含 141171 的正式图检查八个长按入口、阈值、整槽扣费、提前松手与自动收招、伤害和失衡快照。另按导出的角色前向位移和怪物受击位移回放连续命中，检查收招路径及侧后方、超距排除。该回放使用固定朝向，真实输入、索敌与同步仍须双端确认。
- ClientBoundaries 使用本次 Windows Player 的 Assembly-CSharp.rsp。Unity 版本或构建选项改变时替换为实际路径。按声明位置检查 Framework、GamePlay、Presentation、App，限定依赖从后向前或层内。用同名类型正反例自检，发现反向边、UnityEditor 或绑定错误时返回非零。范围限静态符号，不覆盖反射、序列化资源或同层环。
- [PartyPlayerProbe](PartyPlayerProbe.cs) 只供临时验收包。用主工程或已有隔离工程，将此脚本临时编入 Assembly-CSharp，将 [EllenBattle.prefab](../../Assets/Content/Unity/Cinematics/Ellen/EllenBattle.prefab) 临时复制到 Resources/PartyProbeShot.prefab，使用独立的 meta。等队伍装配完成且艾莲位于本机前台，在 Unity 主线程等待 PartyPlayerProbe.Run(log)，断言失败会抛异常。探针会短暂接管镜头，限隔离测试。构建完成后移除临时脚本、素材副本及其临时 meta。
- 本机编排脚本在 `.tmp/e05-00`，依赖既有 04C 数据、04D 临时入口、独立数据库与证书配置，不能作为全新检出的独立测试入口。verify.py 用 formal、fixture、edit 分别构建和运行 EditMode。rig.py 负责双端场景，result.py 汇总 trace。逐项核对场景完成标志、双方 END、异常、目标序号、伤害及关键断言。
