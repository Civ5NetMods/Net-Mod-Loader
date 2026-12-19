# Run on source fragments before packing the two Lua interfaces.
param([Parameter(Mandatory)][string]$Source,[string[]]$Additional=@())
$ErrorActionPreference='Stop'
$strings=[IO.File]::ReadAllText((Join-Path $Source 'Strings.lua'))
$keys=@{}
foreach($line in ($strings -split '\r?\n')){
 if($line -notmatch '^\s*(\w+)\s*='){continue}
 if($line -notmatch '=\s*localized\('){continue}
 if($line -cnotmatch '^\s*(\w+)=localized\("([^"]+)","([^"]+)"\),$'){throw "Expected two translations: $line"}
 $name,$ru,$en=$Matches[1],$Matches[2],$Matches[3]
 if($keys.ContainsKey($name)){throw "Duplicate UI text: $name"}
 if($ru -notmatch '[\u0400-\u04ff]' -or $en -match '[\u0400-\u04ff]' -or $en -notmatch '[a-zA-Z]'){throw "Invalid RU/EN pair: $name"}
 $keys[$name]=$false
}
if(!$keys.Count){throw 'Empty UI dictionary'}
$paths=@(Get-ChildItem -LiteralPath $Source -Filter '*.lua' -File | Where-Object Name -ne 'Strings.lua' | ForEach-Object FullName)
foreach($path in ($paths+$Additional)){
 $lua=[IO.File]::ReadAllText($path)
 if($lua -match '"[^"\r\n]*[\u0400-\u04ff]' -or $lua -cmatch ':(SetText|SetToolTipString)\(\s*"(?!SteamID\b)[A-Za-z]'){throw "UI text outside Strings.lua in $path"}
 foreach($m in [regex]::Matches($lua,'\buiText\.(\w+)')){
  $name=$m.Groups[1].Value
  if(!$keys.ContainsKey($name) -or $keys.Keys -cnotcontains $name){throw "Unknown UI text $name in $path"}
  $keys[$name]=$true
 }
}
foreach($name in $keys.Keys){if(!$keys[$name]){throw "Unused UI text: $name"}}
Write-Host "PASS $($keys.Count) RU/EN messages in $Source"
