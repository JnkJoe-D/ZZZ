param(
    [Parameter(Mandatory)]
    [string] $UnityEditorPath
)

$ErrorActionPreference = 'Stop'
$unity = Get-Item -LiteralPath $UnityEditorPath
$monoRoot = Join-Path $unity.Directory.FullName 'Data/MonoBleedingEdge'
$mono = Join-Path $monoRoot 'bin/mono.exe'
$compiler = Join-Path $monoRoot 'lib/mono/4.5/mcs.exe'
if (!(Test-Path -LiteralPath $mono -PathType Leaf) -or !(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw '指定的 Windows Unity 安装缺少 Mono 编译器或运行时。'
}

$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$work = Join-Path $root ('.tmp/deterministic-math/' + [Guid]::NewGuid().ToString('N'))
$artifacts = Join-Path $work 'build'
$packages = Join-Path $work 'packages'
$packageCache = Join-Path $work 'cache'
[void][IO.Directory]::CreateDirectory($packages)
$lib = Join-Path $PSScriptRoot 'ZZZ.DeterministicMath.csproj'
$test = Join-Path $PSScriptRoot 'Verification/Verification.csproj'

function Invoke-DotNet {
    param([string[]] $Options)
    & dotnet @Options
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Options[0]) 失败，退出码 $LASTEXITCODE" }
}

Invoke-DotNet @('restore', $lib, '--source', $packages, '--packages', $packageCache,
    '--artifacts-path', $artifacts)
Invoke-DotNet @('pack', $lib, '--no-restore', '-c', 'Release', '--artifacts-path', $artifacts, '-o', $packages)
Invoke-DotNet @('restore', $test, '--source', $packages, '--packages', $packageCache,
    '--artifacts-path', $artifacts)

$results = [ordered]@{}
foreach ($framework in 'net8.0', 'net10.0') {
    $output = Join-Path $work $framework
    Invoke-DotNet @('build', $test, '--no-restore', '-c', 'Release', '-f', $framework,
        '--artifacts-path', $artifacts, '-o', $output)
    $result = & dotnet (Join-Path $output 'Verification.dll')
    if ($LASTEXITCODE -ne 0) { throw "$framework 数值验证失败" }
    $results[$framework] = [string]$result
}

$source = Join-Path $root 'Assets/GameClient/Dependencies/DeterministicMath'
$sourceFiles = @(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' | ForEach-Object FullName)
$program = Join-Path $PSScriptRoot 'Verification/Program.cs'
$monoOutput = Join-Path $work 'Verification.Mono.exe'
& $mono $compiler '-langversion:7.2' '-sdk:4.8' '-optimize+' "-out:$monoOutput" @sourceFiles $program
if ($LASTEXITCODE -ne 0) { throw 'Unity Mono 编译失败' }
$result = & $mono $monoOutput
if ($LASTEXITCODE -ne 0) { throw 'Unity Mono 数值验证失败' }
$results['Unity Mono'] = ([string]$result).TrimStart([char]0xFEFF)

$lines = @($results.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" })
[IO.File]::WriteAllLines((Join-Path $work 'verification.txt'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
$lines
"验证产物 $work"
if (@($results.Values | Select-Object -Unique).Count -ne 1 -or $results['Unity Mono'] -notmatch '^PASS ') {
    throw '运行时验证结果不一致'
}
