param([string]$ProjectRoot='D:/Unity/ZZZ')
$ErrorActionPreference='Stop'
$ProjectRoot=[IO.Path]::GetFullPath($ProjectRoot)
$reach=(Get-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/asset-reachability.json') -Raw|ConvertFrom-Json).Roots[0]
$guidMap=@{}
foreach($meta in @(& rg --files --hidden --no-ignore (Join-Path $ProjectRoot 'Assets') (Join-Path $ProjectRoot 'Packages') (Join-Path $ProjectRoot 'Library/PackageCache') -g '*.meta')){
    $m=[regex]::Match([IO.File]::ReadAllText($meta),'(?m)^guid:\s*([a-fA-F0-9]{32})\s*$')
    if($m.Success){$guidMap[$m.Groups[1].Value.ToLowerInvariant()]=$meta.Substring($ProjectRoot.Length+1,$meta.Length-$ProjectRoot.Length-6).Replace('\','/')}
}
$materials=@(); foreach($path in @($reach.Paths|Where-Object {$_ -like '*.mat'})){
    $m=[regex]::Match([IO.File]::ReadAllText((Join-Path $ProjectRoot $path)),'(?m)^\s*m_Shader:\s*\{[^}]*guid:\s*([a-fA-F0-9]{32})')
    $guid=if($m.Success){$m.Groups[1].Value.ToLowerInvariant()}else{''}
    $materials += [pscustomobject]@{Path=$path;ShaderGuid=$guid;ShaderPath=if($guidMap.ContainsKey($guid)){$guidMap[$guid]}else{$null}}
}
$controllers=@($reach.Paths|Where-Object {$_ -like '*.controller'}|Sort-Object)
$result=[pscustomobject]@{
    Scope='Assets reachable through external GUIDs from Test_Player. Does not inspect runtime-created materials, shader variants, Animator parameter use, state behavior semantics or binary subassets.'
    ReachableMaterials=$materials.Count
    Materials=@($materials)
    MissingShaderDefinitions=@($materials|Where-Object {-not $_.ShaderPath})
    UniqueShaderPaths=@($materials.ShaderPath|Where-Object {$_}|Sort-Object -Unique)
    ReachableControllers=$controllers.Count
    Controllers=$controllers
    ReachableAnimationClips=@($reach.Paths|Where-Object {$_ -like '*.anim'}).Count
}
$result|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/render-animation-inventory.json') -Encoding utf8
[pscustomobject]@{Materials=$materials.Count;MissingShaders=$result.MissingShaderDefinitions.Count;UniqueShaders=$result.UniqueShaderPaths.Count;Controllers=$controllers.Count;AnimationClips=$result.ReachableAnimationClips}
