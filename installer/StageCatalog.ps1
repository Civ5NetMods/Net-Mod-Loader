# Merge staged products into the local catalog. No Git or network operations.
param(
 [string]$Loader,
 [string[]]$Modules=@(),
 [Security.Cryptography.CngKey]$SigningKey
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\src\Sign.ps1"
$cfg=Get-ReleaseChannel
if(!$Loader -and !$Modules.Count){throw 'Supply a staged loader or at least one staged module.'}
if(!('VersionCatalog' -as [type])){
 Add-Type -Path "$PSScriptRoot\ModulePackage.cs","$PSScriptRoot\WorkshopUpdate.cs","$PSScriptRoot\VersionCatalog.cs" -ReferencedAssemblies System.dll,System.Core.dll,System.Xml.dll,System.IO.Compression.dll,System.Web.Extensions.dll
}
function Resolve-ReleaseFolder([string]$Path){
 $item=Get-Item -LiteralPath $Path
 if(!$item.PSIsContainer){throw "Expected a staged release directory: $Path"}
 $item.FullName
}
if($Loader){$Loader=Resolve-ReleaseFolder $Loader}
$dirs=[string[]]@(foreach($folder in $Modules){Resolve-ReleaseFolder $folder})
$root=Split-Path $PSScriptRoot
$out=Join-Path $root 'out\official'
[void][IO.Directory]::CreateDirectory($out)
$file=Join-Path $out 'versions.json'
$repoFile=Join-Path $root 'versions.json'
$gate=[Threading.Mutex]::new($false,'Local\Civ5NetMods.StageCatalog')
$locked=$false
try{
 try{$locked=$gate.WaitOne(30000)}catch [Threading.AbandonedMutexException]{$locked=$true}
 if(!$locked){throw 'Another catalog update is in progress.'}
 $previous=$null
 foreach($path in $repoFile,$file){
  if(Test-Path -LiteralPath $path){
   $item=Get-Item -LiteralPath $path -Force
   if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt [VersionCatalog]::Limit){throw "Invalid catalog file: $path"}
   if($null -eq $previous){$previous=[IO.File]::ReadAllBytes($path)}
  }
 }
 if($SigningKey){
  if(!$SigningKey.IsEphemeral -or $cfg.repository -cne 'Test/Loader'){throw 'Temporary keys are restricted to the test channel'}
  $signer=[Security.Cryptography.ECDsaCng]::new($SigningKey)
 }else{$signer=Open-ReleaseSigner Updates}
 try{
  $signer.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
  $bytes=[VersionCatalog]::Stage($Loader,$dirs,$previous,$signer,$cfg.publicKey,$cfg.modulePublicKey)
 }finally{$signer.Dispose()}
 # Commit the repository file last. Restore the build copy on a failed replacement.
 $token=[guid]::NewGuid().ToString('N')
 $stage="$file.$token.tmp"
 $pending="$repoFile.$token.tmp"
 $backup="$file.$token.bak"
 try{
  [IO.File]::WriteAllBytes($stage,$bytes)
  [IO.File]::WriteAllBytes($pending,$bytes)
  if([IO.File]::Exists($file)){[IO.File]::Replace($stage,$file,$backup)}
  else{[IO.File]::Move($stage,$file)}
  try{
   if([IO.File]::Exists($repoFile)){[IO.File]::Replace($pending,$repoFile,[System.Management.Automation.Language.NullString]::Value)}
   else{[IO.File]::Move($pending,$repoFile)}
  }catch{
   if([IO.File]::Exists($backup)){[IO.File]::Replace($backup,$file,[System.Management.Automation.Language.NullString]::Value)}
   else{[IO.File]::Delete($file)}
   throw
  }
  if([IO.File]::Exists($backup)){[IO.File]::Delete($backup)}
 }finally{
  foreach($tmp in $stage,$pending){if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
 }
}finally{
 if($locked){$gate.ReleaseMutex()}
 $gate.Dispose()
}
Write-Host "Updated $repoFile locally. Publish versions.json in Net Mod Loader main after uploading release assets."
Write-Output $file
