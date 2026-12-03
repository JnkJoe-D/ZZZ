param(
    [Parameter(Mandatory)]
    [string] $ServerRoot
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$serverRoot = (Resolve-Path -LiteralPath $ServerRoot).Path
if (!(Test-Path -LiteralPath (Join-Path $serverRoot 'Online/MServer.Online.csproj') -PathType Leaf)) {
    throw '目标目录必须包含 Online/MServer.Online.csproj。'
}

$source = Join-Path $projectRoot 'Assets/GameClient/1_GamePlay/Online/Motion'
$destination = Join-Path $serverRoot 'Online/World/Actions'
foreach ($name in 'WorldActionMotion.cs','WorldActionMotor.cs','WorldMotionData.cs') {
    $target = Join-Path $destination $name
    [IO.File]::Copy((Join-Path $source $name), $target, $true)
    $actual = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    $expected = (Get-FileHash -LiteralPath (Join-Path $source $name) -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "共享源码同步失败 $name" }
    "已同步 $name"
}
