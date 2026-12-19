# Run in Windows PowerShell x86 after building the development loader and Host Guard fixtures.
param([Parameter(Mandatory=$true)][string]$Game,[string]$Guard)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
if(!$Guard){$Guard=Join-Path (Split-Path $root) 'civ5-host-guard'}
. "$PSScriptRoot\LuaVM.ps1" -Game $Game
$encoded=node "$Guard\tests\Assemble.cjs" $root $Game
if($LASTEXITCODE){throw 'Build scenario'}
$text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded))
$begin='local main=[====['
$i=$text.IndexOf($begin,[StringComparison]::Ordinal)
$j=$text.IndexOf(']====]',$i+$begin.Length,[StringComparison]::Ordinal)
$end=$text.IndexOf('return r'+[char]10+'end',$text.IndexOf('local function run(opt)'))
if($i -lt 0 -or $j -le $i -or $end -le $j){throw 'Unexpected fixture layout'}
$i+=$begin.Length
$work=Join-Path "$root\out\installer\tests" ('late-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
[IO.File]::WriteAllText("$work\source.lua",$text.Substring($i,$j-$i))
& node "$PSScriptRoot\LateStart.cjs" "$work\source.lua" "$work\delayed.lua"
if($LASTEXITCODE){throw 'Assemble delayed menu'}
$body=$text.Substring(0,$i)+[IO.File]::ReadAllText("$work\delayed.lua")+$text.Substring($j,$end-$j)+"return r"+[char]10+"end"+[char]10+[IO.File]::ReadAllText("$PSScriptRoot\LateStart.lua")
foreach($mode in 'DX9','DX11','Tablet'){
    $touch=if($mode -eq 'Tablet'){'true'}else{'false'}
    $code="local mode='$mode';local touch=$touch"+[char]10+$body
    try{$result=[PathVM]::Check($code)}
    catch{
        if($_.Exception.Message -match ':(\d+):'){
            $line=[int]$Matches[1];$lines=$code.Split([char]10)
            $lines[($line-3)..($line+1)]
        }
        throw
    }
    if($result -notlike 'PASS delayed*'){throw $result}
    "$mode $result"
}
