# 属性与威胁会话隔离验证

2026-10-14。直接编译当前项目的 AttributeInstance、AttributeModifier、AttackThreatSession；没有复制被测算法。桩仅提供实体身份、属性枚举和 Mathf 边界，不模拟 Unity 生命周期、伤害管线或警告管理器。

需要 .NET 10 SDK。将 StatusSessionProbe.csproj.template 复制为同目录 StatusSessionProbe.csproj，运行 `dotnet restore StatusSessionProbe.csproj --configfile NuGet.Config`、`dotnet build StatusSessionProbe.csproj --no-restore -p:UseAppHost=false`，再运行 `dotnet bin/Debug/net10.0/StatusSessionProbe.dll`。无外部包依赖。

首次探针将浮点结果与 120 作严格相等比较，实际结果为 120.00001，导致探针自身断言失败；改用 0.001 容差后通过。首次异常后的 apphost 文件短暂被占用，最终通过 DLL 入口完成验证。这不是项目源码编译错误，也不是 Unity 验证。

结果见上级目录 status-session-results.json，源码快照哈希见 status-session-source-hashes.json。验证证明属性两个数值的差异、Close 清空豁免和对象池重用导致的引用别名；不证明 Unity 场景中已经触发这些问题。生产源码后续改变时，应重新验证。
