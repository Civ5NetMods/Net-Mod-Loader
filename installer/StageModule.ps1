# Windows PowerShell 5.1. Stage only, never publish or increment versions.
param(
 [Parameter(Mandatory)][string]$Archive,
 [Parameter(Mandatory)][ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,30}$')][string]$Id,
 [Parameter(Mandatory)][string]$AboutFile,
 [ValidatePattern('\A(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}\z')][string]$ReleaseVersion,
 [ValidatePattern('\A[1-9][0-9]{0,18}\z')][string]$WorkshopId,
 [switch]$Release
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\src\Sign.ps1"
$about=Get-Content -LiteralPath $AboutFile -Encoding UTF8 -Raw | ConvertFrom-Json
foreach($text in $about.en,$about.ru){
 if($text -isnot [string] -or [string]::IsNullOrWhiteSpace($text) -or $text.Length -gt 600 -or $text -match '[\p{Cc}\[\]]'){throw 'Expected short mod descriptions in en and ru'}
}
$file=Get-Item -LiteralPath $Archive
if($file.Length -lt 1 -or $file.Length -gt 16MB){throw 'Expected a ZIP up to 16 MiB'}
$zip=[IO.File]::ReadAllBytes($file.FullName)
if(!('ModulePackage' -as [type])){
 Add-Type -Path "$PSScriptRoot\ModulePackage.cs","$PSScriptRoot\WorkshopUpdate.cs","$PSScriptRoot\VersionCatalog.cs" -ReferencedAssemblies System.dll,System.Core.dll,System.Xml.dll,System.IO.Compression.dll,System.Web.Extensions.dll
}
$key=if($Release){Open-ReleaseSigner Modules}else{Open-LabSigner}
try{
 $pin=[Convert]::ToBase64String($key.Key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
 $version=[ModulePackage]::ValidateArchive($Id,$zip,$pin)
 $sha=[Security.Cryptography.SHA256]::Create()
 try{$hash=[BitConverter]::ToString($sha.ComputeHash($zip)).Replace('-','')}finally{$sha.Dispose()}
 # Existing clients read the About text from the signed notes fields.
 $meta=[ordered]@{product=$Id;version=[string]$version;size=$zip.Length;sha256=$hash;notes=$about.en;notesRu=$about.ru}
 $meta.iconSha256=$null
 $icon=Join-Path (Get-Item -LiteralPath $AboutFile).DirectoryName 'Icon.dds'
 if(Test-Path -LiteralPath $icon){
  $art=Get-Item -LiteralPath $icon -Force
  if($art.Length -ne [ReleaseInfo]::IconSize -or ($art.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Invalid icon: $icon"}
  $dds=[IO.File]::ReadAllBytes($icon)
  if(![ReleaseInfo]::IconFormat($dds)){throw "Expected a 64x64 BGRA8 DDS: $icon"}
  $meta.iconSha256=(Get-FileHash -LiteralPath $icon -Algorithm SHA256).Hash
 }
 if($ReleaseVersion){$meta.releaseVersion=$ReleaseVersion}
 if($WorkshopId){$meta.workshopId=$WorkshopId}
 $bytes=[Text.Encoding]::UTF8.GetBytes(($meta|ConvertTo-Json -Compress))
 $sig=$key.SignData($bytes)
 $null=[ReleaseInfo]::Verify($bytes,$sig,$pin,$Id)
 if($sig.Length -ne 64 -or !$key.VerifyData($bytes,$sig)){throw 'Invalid signature'}
}finally{$key.Dispose()}
$parent=Join-Path $file.DirectoryName $Id
$tag=if($ReleaseVersion){$ReleaseVersion}else{$version}
$folder=Join-Path $parent "v$tag"
if(Test-Path -LiteralPath $folder){throw 'Module already staged'}
$temp=Join-Path $parent ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
[IO.File]::WriteAllBytes("$temp\$Id.zip",$zip)
[IO.File]::WriteAllBytes("$temp\module.json",$bytes)
[IO.File]::WriteAllBytes("$temp\module.sig",$sig)
[IO.Directory]::Move($temp,$folder)
if($Release){
 try{
  $null=& "$PSScriptRoot\StageCatalog.ps1" -Modules $folder
 }catch{throw "Release incomplete. Fix the error and retry StageCatalog.ps1 -Modules '$folder'. $($_.Exception.Message)"}
}
Write-Output $folder
