param(
    [Parameter(Mandatory)] [string] $ProtocPath,
    [string] $ServerProtocol = 'D:/DesKtop/Project/MServer/Online/Protos/online_v1.proto'
)

$ErrorActionPreference = 'Stop'
$protoc = (Resolve-Path -LiteralPath $ProtocPath).Path
$source = (Resolve-Path -LiteralPath $ServerProtocol).Path
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$version = & $protoc --version
if ($LASTEXITCODE -ne 0 -or $version -ne 'libprotoc 26.1') {
    throw 'OnlineV1.cs 使用 Grpc.Tools 2.65.0 附带的 protoc 26.1 生成。'
}

$temp = Join-Path ([IO.Path]::GetTempPath()) ('zzz-online-proto-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$localProto = Join-Path $temp 'online_v1.proto'
$generated = Join-Path $temp 'OnlineV1.cs'
try {
    [IO.File]::Copy($source, $localProto)
    & $protoc "--proto_path=$temp" "--csharp_out=$temp" $localProto
    if ($LASTEXITCODE -ne 0) { throw '联机协议生成失败。' }
    [IO.File]::Copy($localProto, (Join-Path $repo 'Assets/GameClient/Generate/Network/Proto/online_v1.proto'), $true)
    [IO.File]::Copy($generated, (Join-Path $repo 'Assets/GameClient/Generate/Network/Protocol/OnlineV1.cs'), $true)
}
finally {
    [IO.File]::Delete($localProto)
    [IO.File]::Delete($generated)
    [IO.Directory]::Delete($temp)
}
