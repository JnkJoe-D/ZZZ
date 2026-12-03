# 逻辑缺陷隔离探针

本探针直接链接仓库中四份当前 C# 源码，边界替身见 BoundaryStubs.cs。它复现当前缺陷，不是产品修复，不是 Unity 集成测试。

需要已安装 .NET 10 SDK，无第三方 NuGet 依赖。由项目根目录执行：

```powershell
Copy-Item -LiteralPath 'docs/评估/2026-10-13/evidence/logic-probe/LogicProbe.csproj.template' -Destination 'docs/评估/2026-10-13/evidence/logic-probe/LogicProbe.csproj'
dotnet restore 'docs/评估/2026-10-13/evidence/logic-probe/LogicProbe.csproj' --configfile 'docs/评估/2026-10-13/evidence/logic-probe/NuGet.Config'
dotnet run --project 'docs/评估/2026-10-13/evidence/logic-probe/LogicProbe.csproj' --no-restore
```

结果写入上一级 evidence/probe-results.json。源码当前版本的 SHA256 记录在 evidence/probe-source-hashes.json；之后源码改变会影响结果。

边界说明：

- 指令工厂、候选比较、候选池排空均执行原源码。
- 多段命中用反射取得原源码 private 枚举器并手动推进；模拟一次 MoveNext 为一次渲染帧，逻辑时钟保留最后增量。
- 不运行 Unity 协程调度、场景、对象销毁、物理或真正的时钟树；模拟结果不能替代 Unity/Player 验证。
- 程序打印观察到的结果，退出码0只表示探针运行完成。报告依据输出字段认定缺陷，不能把退出码解释为游戏测试通过。

项目文件以 .template 保存，因为根 .gitignore 忽略 .csproj。正式证据不依赖被忽略的生成文件；本次 bin/obj 缓存已清理。
