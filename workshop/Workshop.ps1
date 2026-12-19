param(
 [Parameter(Mandatory=$true)][string]$Game,
 [ValidateSet('status','verify','update-private','gallery','require-loader','add-previews')][string]$Action='status',
 [ValidateSet('3858250019','3858250185')][string]$Item,
 [string]$Build,
 [string]$PackageHash,
 [string]$PreviousHash,
 [string]$PreviousCoverHash
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$tool="$root\out\workshop\publication\steam"
[void][IO.Directory]::CreateDirectory($tool)
$native=Join-Path $Game 'LaunchPad\steam_api64.dll'
if(!(Test-Path -LiteralPath $native)){throw 'Missing Steamworks library'}
$arguments=@($Action)
if($Action -in 'gallery','require-loader','add-previews'){
 if(!$Item){throw 'Item is required'}
 $folder='-'
 if($Action -eq 'add-previews'){
  if(!$Build){throw 'Supply a folder containing only selected PNGs'}
  $folder=(Resolve-Path -LiteralPath $Build).Path
 }
 $arguments+=@($Item,$folder)
}elseif($Action -ne 'status'){
 if(!$Item -or !$Build){throw 'Choose the item and package directory'}
 foreach($hash in $PackageHash,$PreviousHash,$PreviousCoverHash){
  if($hash -cnotmatch '^[0-9A-F]{64}$'){throw 'Supply exact uppercase SHA256 hashes'}
 }
 $dir=(Resolve-Path -LiteralPath (Join-Path $Build $Item)).Path
 $arguments+=@($Item,$dir,$PackageHash,$PreviousHash,$PreviousCoverHash)
}
Push-Location -LiteralPath $tool
try{
 & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /out:Workshop.exe "$PSScriptRoot\Workshop.cs" "$PSScriptRoot\Gallery.cs"
 if($LASTEXITCODE){throw 'Compilation failed'}
 [IO.File]::WriteAllText("$tool\steam_appid.txt",'8930',[Text.Encoding]::ASCII)
 Copy-Item -LiteralPath $native -Destination "$tool\steam_api64.dll" -Force
 & "$tool\Workshop.exe" @arguments
 if($LASTEXITCODE){throw 'Workshop operation failed'}
}finally{Pop-Location}
