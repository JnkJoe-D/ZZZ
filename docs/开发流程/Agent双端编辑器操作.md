# Agent 操作路由、双端同步与本机服务器

适用 NetworkActionWorld 的 party-world 联调。先按[双端资产人工修改与同步指南](双端资产人工修改与同步指南.md)判断是否需要发布。命令实现位于 [PartyEditorCommand.cs](../../Assets/Editor/Online/PartyEditorCommand.cs)，与人工面板复用路由服务、项目同步适配器及本机服务器服务。

## 选择入口

| 任务 | 接口 |
| --- | --- |
| 查询、修改动作或共享路由集的优先级 | 本文 routes.list 和 routes.patch |
| 管理工作区、查看、校验、创建或修改时间轴 | [TimelineAuthoringCommand](../时间轴工作区与批处理.md) |
| 战斗表、命中效果和片段绑定 | [prepare.py 与 CombatInstruction](战斗配表与命中效果.md) |
| 发布整图、时间轴副本、共享路径及哈希检查 | 本文 sync 系列 |
| 状态、启动、停止和重启本机服务 | 本文 server 系列 |

**查询、修改、发布、重启分别执行。** 每条命令只做一个操作。写入请求默认预览，只有 JSON 布尔值 `"apply":true` 表示执行。按用户授权范围选择步骤，查询不会自动修复，保存路由不会同步，发布不会自动重启。不要为修改路由而批量重写 YAML 或手改生成图。

## 调用与结果

Unity 已打开时，已有编辑器自动化宿主可以从主线程直接调用 `Game.Editor.Online.PartyEditorCommand.Execute(json, (resultJson, ok) => { ... })`。等待回调，尤其是服务器操作，不能阻塞主线程。该接口本身不开网络端口、不监听请求目录。没有可调用的宿主时，使用已开放的菜单或在工程释放后运行批处理，不要删除 Unity 锁或再开同一工程。

工程空闲时，从目标检出目录的项目根使用 PowerShell 7 和 [Invoke-PartyEditor.ps1](../../Tools/CombatAuthoring/Invoke-PartyEditor.ps1)。脚本所在工程决定 Unity 项目、共享路径设置、服务器控制目录及发布位置。不要把隔离工程的结果当作正式工程的发布记录。

```powershell
$invoke = './Tools/CombatAuthoring/Invoke-PartyEditor.ps1'
function Invoke-PartyRequest([hashtable]$Body) {
    $file = Join-Path ([IO.Path]::GetTempPath()) ("party-" + [Guid]::NewGuid().ToString("N") + ".json")
    try {
        [IO.File]::WriteAllText($file, ($Body | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
        & $invoke -Request $file -Verbose
    }
    finally { Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue }
}
$info = Invoke-PartyRequest @{ operation = 'sync.status' }
$info | Format-List
```

脚本按项目版本以 D3D11 启动 Unity。每次保留 `.tmp/party-editor/<唯一目录>/request.json`、`result.json`、`editor.log`。底层参数为 `-batchmode -force-d3d11 -projectPath <工程> -executeMethod Game.Editor.Online.PartyEditorCommand.Run -partyRequest <输入.json> -partyResult <新结果.json> -logFile <日志>`。**本命令不要传 -quit**，完成后由回调退出，其他编辑器命令仍遵循各自说明。

成功看 `ok`、`applied` 和具体结果。失败看 `error`、退出码及日志。编译失败可能没有结果文件。超时先确认 Unity 进程、磁盘文件及服务器状态，不要直接重复写操作。请求中不放账号、证书、令牌或数据库连接串。

## 路由工作流

1. `routes.list` 使用 `folder` 递归查看目录中的来源，或用单个动作或路由集的 `ownerGuid`。两者不同时传。选动作会展开引用集，目录视图按来源去重。可用 `query` 匹配来源、输入、窗口、目标，可用 `onlyMismatch:true` 缩小缓冲/执行差异范围。
2. 关注 `rows` 的 `ownerGuid`、`number`、`input`、`window`、`timing`、`target` 和 `priority`。编号从 **1** 开始，指来源列表位置，与面板 # 序号一致。排序后不能用结果数组位置代替。差异提示不证明两个窗口同时可执行。
3. `sources[ownerGuid]` 给出实际资产路径、文件 SHA-256、脏标记、共享标记和全部直接引用动作 GUID。只对确认的来源修改。一个请求限制为一个来源，可同时改多行，逐项预检后才写入。缺少旧值、编号重复、来源有未保存修改、哈希变化或旧值不符时停止。
4. 先预览，核对差异与共享影响，再在授权范围内执行。写入共享集还需 `allowShared:true`。返回的 rows 和 sources 是修改前快照，应用后按 `newHash` 和重新查询结果核对。

```powershell
$routes = Invoke-PartyRequest @{
    operation = 'routes.list'
    folder = 'Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem/Ellen/Actions'
    query = '140221'
}
$routes.rows | Format-Table number,priority,window,target,ownerGuid
```

以下为请求格式示意。用真实查询的 GUID、hash、编号、旧值及确认的目标值替换，before 与 after 使用十进制整数字符串，避免遗漏字段误写为 0。

```json
{
  "operation": "routes.patch",
  "ownerGuid": "实际来源GUID",
  "expectedHash": "来源文件SHA256",
  "changes": [{"number": 2, "before": "10", "after": "20"}],
  "allowShared": false,
  "apply": false
}
```

## 双端同步工作流

| 操作 | 请求补充字段 | 内容 |
| --- | --- | --- |
| sync.status | 无 | 已保存路径、共享工作区 ID 和名称、两端磁盘哈希及 sameFiles |
| sync.directory | directory | 相对路径从项目根计算，@default 恢复环境变量或内置默认目录。保存后与两个面板及服务器管理共用 |
| sync.graph | 无 | 完整联机动作图，无时间轴副本 |
| sync.timelines | timelineGuids 字符串数组 | 整图加指定时间轴副本 |
| sync.workspace | workspaceId | 整图加指定工作区副本 |
| sync.all | 无 | 整图加全部有效工作区副本，无效项查看报告和日志 |

先保存源资产，配表变化先完成 Luban。发布预览会真实计算候选图的 `proposedHash` 和资源统计，在写图和回填设置前返回。副本范围以 `requestedCopies` 列出，单份副本的序列化、跳过清单和最终写权限在执行时确定。所有发布操作都会带入完整联机图的其他改动。路径设置单独执行，发布不接受临时覆盖路径。

```powershell
$preview = Invoke-PartyRequest @{ operation = 'sync.graph' }
$preview | Format-List
# 仅在已授权发布时执行以下两行
$published = Invoke-PartyRequest @{ operation = 'sync.graph'; apply = $true }
if (!$published.sameFiles -or $published.clientHash -ne $preview.proposedHash) { throw '发布结果与预览不一致，请先核查差异' }
```

## 本机服务器工作流

`server.status` 返回 alive、phase、serverPid、runningDirectory、runningHash、pending。`server.start`、`server.stop`、`server.restart` 默认只展示当前状态及 wouldChange。启动使用已保存的本机配置、现有服务端 DLL 和共享图目录，必要时会构建启动器。预览不实际检查端口与启动结果。停止和重启会断开连接。运行中的服务不会因改路径或同步自动切换。

```powershell
$state = Invoke-PartyRequest @{ operation = 'server.status' }
$disk = Invoke-PartyRequest @{ operation = 'sync.status' }
$state | Format-List
# 仅在已授权重启且磁盘版本已确认时执行
if (!$disk.sameFiles) { throw '双端磁盘图不一致' }
$state = Invoke-PartyRequest @{ operation = 'server.restart'; apply = $true }
if ($state.phase -ne 'running' -or $state.runningHash -ne $disk.serverHash) { throw '运行版本待核对' }
```

启动、重启须等启动器报告 running，停止须等待原进程退出。查看 `Library/LocalPartyServer` 日志定位失败。三份哈希一致仍不代表旧 Player 已更新，联机动作及 UI 需另行验证。
