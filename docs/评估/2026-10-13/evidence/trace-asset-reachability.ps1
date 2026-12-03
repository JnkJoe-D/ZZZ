param([string]$ProjectRoot='D:/Unity/ZZZ')
$ErrorActionPreference='Stop'
$ProjectRoot=[IO.Path]::GetFullPath($ProjectRoot)
$map=@{}; $nodes=@{}; $managed=[Collections.Generic.List[object]]::new()
foreach($root in @('Assets','Packages','Library/PackageCache')) {
    $absolute=Join-Path $ProjectRoot $root
    if(-not(Test-Path -LiteralPath $absolute)){continue}
    foreach($meta in @(& rg --files --hidden --no-ignore $absolute -g '*.meta')) {
        $m=[regex]::Match([IO.File]::ReadAllText($meta),'(?m)^guid:\s*([a-fA-F0-9]{32})\s*$')
        if($m.Success){$map[$m.Groups[1].Value.ToLowerInvariant()]=$meta.Substring($ProjectRoot.Length+1,$meta.Length-$ProjectRoot.Length-6).Replace('\','/')}
    }
}
foreach($file in @(& rg --files (Join-Path $ProjectRoot 'Assets') -g '*.unity' -g '*.prefab' -g '*.asset' -g '*.mat' -g '*.controller' -g '*.overrideController' -g '*.anim' -g '*.playable')) {
    $content=[IO.File]::ReadAllText($file)
    if(-not $content.StartsWith('%YAML')){continue}
    $path=$file.Substring($ProjectRoot.Length+1).Replace('\','/')
    $guids=@([regex]::Matches($content,'guid:\s*([a-fA-F0-9]{32})')|ForEach-Object {$_.Groups[1].Value.ToLowerInvariant()}|Sort-Object -Unique)
    $nodes[$path]=$guids
    foreach($m in [regex]::Matches($content,'type:\s*\{class:\s*([^,}]+),\s*ns:\s*([^,}]*),\s*asm:\s*([^,}]+)\}')) {
        $managed.Add([pscustomobject]@{Path=$path;Class=$m.Groups[1].Value.Trim();Namespace=$m.Groups[2].Value.Trim();Assembly=$m.Groups[3].Value.Trim()})
    }
}
$results=@()
foreach($seed in @('Assets/Scenes/Test_Player.unity','Assets/Scenes/MainLobby.unity','Assets/Scenes/Test_Player 1.unity','Assets/Scenes/Test_Shader.unity')) {
    $visited=[Collections.Generic.HashSet[string]]::new(); $queue=[Collections.Generic.Queue[string]]::new(); $unresolved=[Collections.Generic.List[object]]::new()
    $queue.Enqueue($seed)
    while($queue.Count -gt 0){
        $path=$queue.Dequeue(); if(-not $visited.Add($path)){continue}
        if(-not $nodes.ContainsKey($path)){continue}
        foreach($guid in $nodes[$path]){
            if($guid -match '^0{16}'){continue}
            if($map.ContainsKey($guid)){$queue.Enqueue($map[$guid])}
            else{$unresolved.Add([pscustomobject]@{Owner=$path;Guid=$guid})}
        }
    }
    $results += [pscustomobject]@{Seed=$seed;ReachableAssets=$visited.Count;ReachableYamlAssets=@($visited|Where-Object {$nodes.ContainsKey($_)}).Count;Paths=@($visited|Sort-Object);Unresolved=@($unresolved.ToArray())}
}
$output=Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence'
[pscustomobject]@{Scope='Conservative external GUID reachability only. Includes inactive objects and all serialized branches. Does not imply runtime use; excludes string/resource/JSON address resolution, meta importer dependencies and binary subassets.';Roots=$results}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $output 'asset-reachability.json') -Encoding utf8
$managed.ToArray()|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $output 'managed-reference-types.json') -Encoding utf8
$results|ForEach-Object {[pscustomobject]@{Seed=$_.Seed;Reachable=$_.ReachableAssets;Yaml=$_.ReachableYamlAssets;UnresolvedPairs=$_.Unresolved.Count}}
$managed|Group-Object Class,Namespace,Assembly|ForEach-Object {[pscustomobject]@{Type=$_.Name;Occurrences=$_.Count}}|Sort-Object Type|Export-Csv -LiteralPath (Join-Path $output 'managed-reference-type-summary.csv') -NoTypeInformation -Encoding utf8
