# AI 与 FSM 源码隔离验证

2026-10-14。直接链接实际 FSMSystem、IFSMState、MonsterAttackTask、MonsterTacticalContext、NPBehave.Clock。

验证退出回调内嵌套切换导致 C.Enter 无配对 C.Exit、外层覆盖为 B；攻击任务在未提供正常完成结果时，仅因动作资产替换就报告成功。桩提供实体代理状态、NPBehave.Task 结果接收和 Unity 边界；不模拟完整 NPBehave 节点状态、场景、动作管线或真实中断。时钟更新和被测算法来自生产源码。

.NET 10 SDK：将模板复制为 AiFsmProbe.csproj，运行 `dotnet restore AiFsmProbe.csproj --configfile NuGet.Config`、`dotnet build AiFsmProbe.csproj --no-restore`、`dotnet bin/Debug/net10.0/AiFsmProbe.dll`。结果与 SHA256 快照位于上级目录 ai-fsm-results.json、ai-fsm-source-hashes.json。
