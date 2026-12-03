param([string]$ProjectRoot='D:/Unity/ZZZ')
$ErrorActionPreference='Stop'
$ProjectRoot=[IO.Path]::GetFullPath($ProjectRoot)
$collectorPath=Join-Path $ProjectRoot 'Assets/Resources/Settings/AssetsCollector.asset'
$collectorText=[IO.File]::ReadAllText($collectorPath)
$collectorPaths=@([regex]::Matches($collectorText,'(?m)^\s*- CollectPath:\s*(.+?)\s*$')|ForEach-Object {$_.Groups[1].Value.Trim().Trim('"').Replace('\u5B89\u6BD4','安比').Replace('\','/').TrimEnd('/')})
$reach=(Get-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/asset-reachability.json') -Raw|ConvertFrom-Json).Roots[0]
$classifications=foreach($path in $reach.Paths){
    $matching=@($collectorPaths|Where-Object {$path -eq $_ -or $path.StartsWith($_+'/',[StringComparison]::OrdinalIgnoreCase)})
    [pscustomobject]@{Path=$path;DirectlyUnderCollector=$matching.Count -gt 0;MatchingCollector=@($matching)}
}
$streamRoot=Join-Path $ProjectRoot 'Assets/StreamingAssets/yoo/Test1'
$bundles=@(Get-ChildItem -LiteralPath $streamRoot -File -Filter '*.bundle')
$catalog=Get-Content -LiteralPath (Join-Path $streamRoot 'BuildinCatalog.json') -Raw|ConvertFrom-Json
$resourcesRoot=Join-Path $ProjectRoot 'Assets/Resources'
$resourceFiles=@(Get-ChildItem -LiteralPath $resourcesRoot -File -Recurse|Where-Object {$_.Extension -ne '.meta'})
$resourceGroups=@($resourceFiles|Group-Object { $relative=$_.FullName.Substring($resourcesRoot.Length).TrimStart('\','/'); if($relative.Contains([IO.Path]::DirectorySeparatorChar)){$relative.Split([IO.Path]::DirectorySeparatorChar)[0]}else{'(root)'} }|ForEach-Object {[pscustomobject]@{Group=$_.Name;FileCount=$_.Count;Bytes=($_.Group|Measure-Object Length -Sum).Sum}}|Sort-Object Bytes -Descending)
$resourceCollectorRoots=@($collectorPaths|Where-Object {$_ -eq 'Assets/Resources' -or $_.StartsWith('Assets/Resources/',[StringComparison]::OrdinalIgnoreCase)})
$result=[pscustomobject]@{
    Scope='Static collector roots and current StreamingAssets artifact names. DirectlyUnderCollector does not include dependency collection and does not prove manifest inclusion.'
    PackageName='Test1'
    CollectorPaths=@($collectorPaths|ForEach-Object {[pscustomobject]@{Path=$_;Exists=Test-Path -LiteralPath (Join-Path $ProjectRoot $_)}})
    TestPlayerIsCollector=$collectorPaths -contains 'Assets/Scenes/Test_Player.unity'
    MainLobbyIsCollector=$collectorPaths -contains 'Assets/Scenes/MainLobby.unity'
    TestPlayerReachableCount=$reach.Paths.Count
    DirectlyUnderCollectorCount=@($classifications|Where-Object DirectlyUnderCollector).Count
    NotDirectlyUnderCollectorCount=@($classifications|Where-Object {-not $_.DirectlyUnderCollector}).Count
    ReachableClassifications=@($classifications)
    BuildinPackageVersion=$catalog.PackageVersion
    BundleCount=$bundles.Count
    BundleBytes=($bundles|Measure-Object Length -Sum).Sum
    BundleNames=@($bundles.Name|Sort-Object)
    ResourcesScope='Source footprint excluding .meta; this is not compressed Player size. Unity includes Resources assets and their dependencies in a Player, while listed collector roots also feed YooAsset bundles.'
    ResourcesFileCount=$resourceFiles.Count
    ResourcesBytes=($resourceFiles|Measure-Object Length -Sum).Sum
    ResourcesGroups=$resourceGroups
    ResourceCollectorRoots=$resourceCollectorRoots
}
$result|ConvertTo-Json -Depth 7|Set-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/resource-delivery-inventory.json') -Encoding utf8
[pscustomobject]@{Collectors=$collectorPaths.Count;MissingCollectors=@($result.CollectorPaths|Where-Object {-not $_.Exists}).Count;Reachable=$reach.Paths.Count;DirectlyCollected=$result.DirectlyUnderCollectorCount;NotDirectlyCollected=$result.NotDirectlyUnderCollectorCount;Bundles=$bundles.Count;BundleMiB=[math]::Round($result.BundleBytes/1MB,2);ResourcesFiles=$resourceFiles.Count;ResourcesMiB=[math]::Round($result.ResourcesBytes/1MB,2);ResourceCollectorRoots=$resourceCollectorRoots.Count;Version=$result.BuildinPackageVersion}
