# 框架与网络离线隔离验证

2026-10-14。直接链接 PacketCodec、MessageDispatcher、TcpChannel、FileLogHandler 和三个实际日志契约/值对象源文件。无服务器、无网络连接、不验证线程重连竞态；Unity 边界使用桩，Protobuf Parser 桩明确抛错，测试仅使用 RawHandler。

验证：编码上限与 TCP 解码上限不一致；UDP 忽略 Length 字段；回调退订自身导致下一回调遗漏；TCP Disconnect 保留接收队列；日志输出目录不可创建时仍排队。日志失败通过当前探针目录内的单文件夹占位模拟，文件由探针创建并在 finally 删除，不操作项目日志或配置。

.NET 10 SDK：将模板复制为 FrameworkNetworkProbe.csproj，运行 `dotnet restore FrameworkNetworkProbe.csproj --configfile NuGet.Config`、`dotnet build FrameworkNetworkProbe.csproj --no-restore`、`dotnet bin/Debug/net10.0/FrameworkNetworkProbe.dll`。结果与源码 SHA256 位于上级 framework-network-results.json、framework-network-source-hashes.json。生成的 bin/obj 不作为评估交付。
