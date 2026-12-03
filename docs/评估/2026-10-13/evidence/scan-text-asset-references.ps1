param([string]$ProjectRoot = 'D:/Unity/ZZZ')
$ErrorActionPreference = 'Stop'
$ProjectRoot = [IO.Path]::GetFullPath($ProjectRoot)
$guidMap = @{}
$roots = @('Assets','Packages','Library/PackageCache')
foreach ($root in $roots) {
    $absolute = Join-Path $ProjectRoot $root
    if (-not (Test-Path -LiteralPath $absolute)) { continue }
    $metas = @(& rg --files --hidden --no-ignore $absolute -g '*.meta')
    foreach ($meta in $metas) {
        $match = [regex]::Match([IO.File]::ReadAllText($meta), '(?m)^guid:\s*([a-fA-F0-9]{32})\s*$')
        if ($match.Success) { $guidMap[$match.Groups[1].Value.ToLowerInvariant()] = $meta.Substring(0,$meta.Length-5) }
    }
}
$files = @(& rg --files (Join-Path $ProjectRoot 'Assets') -g '*.unity' -g '*.prefab' -g '*.asset' -g '*.mat' -g '*.controller' -g '*.overrideController' -g '*.anim' -g '*.playable')
$unresolved = [Collections.Generic.List[object]]::new()
$references = 0; $yamlFiles = 0; $builtinReferences = 0
foreach ($file in $files) {
    $content = [IO.File]::ReadAllText($file)
    if (-not $content.StartsWith('%YAML')) { continue }
    $yamlFiles++
    $lineNumber = 0
    foreach ($line in ($content -split '\r?\n')) {
        $lineNumber++
        foreach ($match in [regex]::Matches($line, 'guid:\s*([a-fA-F0-9]{32})')) {
            $references++
            $guid = $match.Groups[1].Value.ToLowerInvariant()
            if ($guid -match '^0{16}') { $builtinReferences++; continue }
            if (-not $guidMap.ContainsKey($guid)) {
                $unresolved.Add([pscustomobject]@{Path=$file.Substring($ProjectRoot.Length+1).Replace('\','/');Line=$lineNumber;Guid=$guid;Context=$line.Trim()})
            }
        }
    }
}
$result = [pscustomobject]@{Scope='Text YAML references in Assets; GUID index includes Assets, Packages and current Library/PackageCache. Does not validate fileID/type/subassets or binary assets. Zero-prefix GUIDs recorded as built-in/empty candidates, not checked.';IndexedGuids=$guidMap.Count;CandidateFiles=$files.Count;YamlFiles=$yamlFiles;References=$references;BuiltinOrEmptyCandidates=$builtinReferences;UnresolvedReferences=@($unresolved.ToArray())}
$output = Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/text-asset-reference-inventory.json'
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $output -Encoding utf8
[pscustomobject]@{IndexedGuids=$guidMap.Count;YamlFiles=$yamlFiles;References=$references;Unresolved=$unresolved.Count}
