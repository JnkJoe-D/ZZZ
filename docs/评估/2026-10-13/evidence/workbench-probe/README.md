# 工作台计划与匹配隔离验证

直接编译实际 ChangePlanner、ChangePlan、ActionTimelineMatcher、WorkbenchCharacterContext、ActionAssetIndexItem、TimelineAssetIndexItem。桩仅提供 Unity 类型/资产数据库和上游配置边界。AssetDatabase 返回空，指定目录无实际资产，不执行创建/绑定；路径桩不用于评价真实路径检查。

验证：同批目标重复但均 Ready；两个时间轴候选均存在时未绑定动作反而不能修复；新建动作可从不同名称分别取 JSON 与 SO。仅证明算法路径，不是 Unity AssetDatabase、Undo 或场景运行验证。

.NET 10 SDK：将 WorkbenchProbe.csproj.template 复制为 WorkbenchProbe.csproj；`dotnet restore WorkbenchProbe.csproj --configfile NuGet.Config`；`dotnet build WorkbenchProbe.csproj --no-restore`；`dotnet bin/Debug/net10.0/WorkbenchProbe.dll`。结果和源码哈希位于上级目录 workbench-results.json、workbench-source-hashes.json。
