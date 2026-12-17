#requires -Version 7.0
# 从当前检出目录运行一次独立的 Unity 编辑器命令。请求中的 apply 控制写入。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Request,
    [string]$Unity = 'D:\Unity\2022.3.44f1c1\Editor\Unity.exe',
    [ValidateRange(60, 3600)][int]$TimeoutSeconds = 900
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$inputPath = (Resolve-Path -LiteralPath $Request).Path
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$body = [IO.File]::ReadAllText($inputPath, $utf8)
$parsed = ConvertFrom-Json -InputObject $body -AsHashtable
if ($parsed -isnot [Collections.IDictionary] -or !$parsed.operation) { throw '请求必须是带 operation 的 JSON 对象。' }
foreach ($field in 'apply','allowShared','onlyMismatch') {
    if ($parsed.Contains($field) -and $parsed[$field] -isnot [bool]) { throw "$field 必须为 JSON 布尔值。" }
}
if (!(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw "找不到 Unity 编辑器 $Unity" }
$lock = Join-Path $root 'Temp/UnityLockfile'
if ([IO.File]::Exists($lock)) {
    try { [IO.File]::Open($lock, 'Open', 'Read', 'None').Dispose() }
    catch { throw '当前工程由 Unity 占用。请使用已打开编辑器的主线程接口，勿并发打开或删除锁。' }
}

$run = Join-Path $root ('.tmp/party-editor/' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$command = Join-Path $run 'request.json'
$result = Join-Path $run 'result.json'
$log = Join-Path $run 'editor.log'
[IO.File]::WriteAllText($command, $body, $utf8)
Write-Verbose "命令目录 $run"
$arguments = @('-batchmode', '-force-d3d11', '-projectPath', ('"{0}"' -f $root),
    '-executeMethod', 'Game.Editor.Online.PartyEditorCommand.Run',
    '-partyRequest', ('"{0}"' -f $command), '-partyResult', ('"{0}"' -f $result),
    '-logFile', ('"{0}"' -f $log))
# 只等待 Unity 进程。服务器是独立长驻子进程。
$editor = Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -PassThru
try {
    if (!$editor.WaitForExit($TimeoutSeconds * 1000)) {
        throw "等待 Unity 超时，进程 $($editor.Id) 仍可能在执行。勿重试写入，请检查 $run"
    }
    if (![IO.File]::Exists($result)) { throw "没有命令结果，Unity 退出码 $($editor.ExitCode)。请检查 $log" }
    $response = [IO.File]::ReadAllText($result, $utf8) | ConvertFrom-Json -Depth 64
    if ($editor.ExitCode -ne 0 -or $response.ok -ne $true) { throw "命令失败 $($response.error) 详情见 $run" }
    $response
}
finally { $editor.Dispose() }
