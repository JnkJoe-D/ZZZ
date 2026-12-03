param([string]$ProjectRoot='D:/Unity/ZZZ')
$ErrorActionPreference='Stop'
$ProjectRoot=[IO.Path]::GetFullPath($ProjectRoot)
$graph=Get-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/asset-reachability.json') -Raw|ConvertFrom-Json
$table=Get-Content -LiteralPath (Join-Path $ProjectRoot 'Assets/Configs/zzz_tbskill.json') -Raw|ConvertFrom-Json
$tableById=@{}; foreach($entry in $table){$tableById[[int]$entry.id]=$entry.name}
$rows=foreach($relative in @(& rg -l '^  ID: ' (Join-Path $ProjectRoot 'Assets/Resources/Serializations/ScriptableObjects/CharacterConfig') -g '*.asset')){
    $match=Select-String -LiteralPath $relative -Pattern '^  ID: (-?\d+)'|Select-Object -First 1
    if(-not $match){continue}
    $id=[int]$match.Matches[0].Groups[1].Value
    $path=$relative.Substring($ProjectRoot.Length+1).Replace('\','/')
    [pscustomobject]@{Id=$id;Name=[IO.Path]::GetFileNameWithoutExtension($relative);Path=$path;TableName=$tableById[$id];ReachableFromTestPlayer=$graph.Roots[0].Paths -contains $path}
}
$duplicates=@($rows|Group-Object Id|Where-Object Count -gt 1|ForEach-Object {[pscustomobject]@{Id=[int]$_.Name;Paths=@($_.Group.Path)}})
$result=[pscustomobject]@{
    Scope='CharacterConfig subtree assets with a top-level ID field. Semantic name comparison is not automated. Reachability is conservative external-GUID reachability from Test_Player.'
    TableRowCount=$table.Count
    AssetRows=@($rows)
    DuplicateIds=$duplicates
    ReachableAssetsWithIds=@($rows|Where-Object ReachableFromTestPlayer).Count
    ReachableRowsWithoutTableEntry=@($rows|Where-Object {$_.ReachableFromTestPlayer -and -not $_.TableName})
}
$result|ConvertTo-Json -Depth 7|Set-Content -LiteralPath (Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/action-id-inventory.json') -Encoding utf8
[pscustomobject]@{Assets=$rows.Count;DuplicateGroups=$duplicates.Count;ReachableWithIds=$result.ReachableAssetsWithIds;ReachableWithoutTable=$result.ReachableRowsWithoutTableEntry.Count}
