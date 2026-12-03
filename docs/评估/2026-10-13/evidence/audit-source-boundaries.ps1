param([string]$ProjectRoot='D:/Unity/ZZZ')
$ErrorActionPreference='Stop'
$ProjectRoot=[IO.Path]::GetFullPath($ProjectRoot)
$sourceRoot=Join-Path $ProjectRoot 'Assets/GameClient'
$files=@(Get-ChildItem -LiteralPath $sourceRoot -File -Recurse -Filter '*.cs')

function Get-RelativePath([string]$path){
    return $path.Substring($ProjectRoot.Length).TrimStart('\','/').Replace('\','/')
}

$records=foreach($file in $files){
    $relative=Get-RelativePath $file.FullName
    $under=$relative.Substring('Assets/GameClient/'.Length)
    $top=$under.Split('/')[0]
    $text=[IO.File]::ReadAllText($file.FullName)
    $namespaceMatches=@([regex]::Matches($text,'(?m)^\s*namespace\s+([^\s{;]+)')|ForEach-Object {$_.Groups[1].Value}|Sort-Object -Unique)
    $usingMatches=@([regex]::Matches($text,'(?m)^\s*using\s+((?:Game|ATEditor|MAnimSystem|NPBehave|cfg)(?:\.[A-Za-z0-9_]+)*)\s*;')|ForEach-Object {$_.Groups[1].Value}|Sort-Object -Unique)
    $isEditorPath=$relative -match '(^|/)Editor(/|$)'
    $isRuntimeTestOrSample=(-not $isEditorPath) -and ($relative -match '(^|/)(Test|Tests|Debug)(/|$)' -or $file.BaseName -match '^(Test|Sample_)')
    [pscustomobject]@{
        Path=$relative
        TopDirectory=$top
        CompileBucket=if($isEditorPath){'Assembly-CSharp-Editor'}else{'Assembly-CSharp'}
        Namespace=$namespaceMatches
        Usings=$usingMatches
        HasUnityEditorToken=$text.Contains('UnityEditor')
        HasUnityEditorConditional=$text.Contains('#if UNITY_EDITOR')
        RuntimeTestOrSample=$isRuntimeTestOrSample
        Lines=([regex]::Matches($text,"`n").Count+1)
    }
}

$topSummary=@($records|Group-Object TopDirectory|Sort-Object Name|ForEach-Object {
    $g=$_.Group
    [pscustomobject]@{
        Directory=$_.Name
        Files=$g.Count
        RuntimeFiles=@($g|Where-Object CompileBucket -eq 'Assembly-CSharp').Count
        EditorFiles=@($g|Where-Object CompileBucket -eq 'Assembly-CSharp-Editor').Count
        Lines=($g|Measure-Object Lines -Sum).Sum
        RuntimeTestOrSampleFiles=@($g|Where-Object RuntimeTestOrSample).Count
    }
})

$dependencyEdges=@()
foreach($sourceGroup in ($records|Group-Object TopDirectory)){
    $counts=@{}
    foreach($record in $sourceGroup.Group){
        foreach($using in $record.Usings){
            $target=if($using -like 'Game.Framework*'){'Framework'}elseif($using -like 'Game.GamePlay*'){'GamePlay'}elseif($using -like 'Game.Presentation*' -or $using -like 'Game.UI*'){'Presentation'}elseif($using -like 'Game.App*'){'App'}elseif($using -like 'Game.Network.Protocol*' -or $using -like 'cfg*' -or $using -like 'Game.Input*'){'Generate'}elseif($using -like 'ATEditor*'){'ATEditor'}elseif($using -like 'MAnimSystem*'){'MAnimSystem'}elseif($using -like 'NPBehave*'){'NPBehave'}else{'OtherGame'}
            if(-not $counts.ContainsKey($target)){$counts[$target]=0}
            $counts[$target]++
        }
    }
    foreach($entry in $counts.GetEnumerator()){
        $dependencyEdges += [pscustomobject]@{SourceDirectory=$sourceGroup.Name;TargetFamily=$entry.Key;FilesWithUsing=$entry.Value}
    }
}

$asmdefs=@(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'Assets') -File -Recurse -Filter '*.asmdef'|ForEach-Object {Get-RelativePath $_.FullName})
$asmrefs=@(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'Assets') -File -Recurse -Filter '*.asmref'|ForEach-Object {Get-RelativePath $_.FullName})
$result=[pscustomobject]@{
    Scope='Regex inventory of GameClient source layout, conventional Editor folders and explicit using directives. Same-namespace and fully-qualified references are not a complete compiler dependency graph.'
    SourceFiles=$records.Count
    RuntimeCompileFiles=@($records|Where-Object CompileBucket -eq 'Assembly-CSharp').Count
    EditorCompileFiles=@($records|Where-Object CompileBucket -eq 'Assembly-CSharp-Editor').Count
    GameClientAsmdefs=@($asmdefs|Where-Object {$_ -like 'Assets/GameClient/*'})
    GameClientAsmrefs=@($asmrefs|Where-Object {$_ -like 'Assets/GameClient/*'})
    AllAssetAsmdefs=$asmdefs
    AllAssetAsmrefs=$asmrefs
    TopDirectorySummary=$topSummary
    ExplicitUsingEdges=@($dependencyEdges|Sort-Object SourceDirectory,TargetFamily)
    RuntimeTestOrSampleFiles=@($records|Where-Object RuntimeTestOrSample|Select-Object Path,TopDirectory,Lines)
    RuntimeUnityEditorTokenFiles=@($records|Where-Object {$_.CompileBucket -eq 'Assembly-CSharp' -and $_.HasUnityEditorToken}|Select-Object Path,HasUnityEditorConditional)
    Files=$records
}
$out=Join-Path $ProjectRoot 'docs/评估/2026-10-13/evidence/source-boundary-inventory.json'
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $out -Encoding utf8
[pscustomobject]@{Files=$result.SourceFiles;Runtime=$result.RuntimeCompileFiles;Editor=$result.EditorCompileFiles;GameClientAsmdefs=$result.GameClientAsmdefs.Count;RuntimeTestOrSample=$result.RuntimeTestOrSampleFiles.Count;RuntimeUnityEditorTokens=$result.RuntimeUnityEditorTokenFiles.Count}
