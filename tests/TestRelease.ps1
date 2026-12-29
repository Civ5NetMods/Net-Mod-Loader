param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
$test=Join-Path $project ('out\release-tests\'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory("$test\out")
Copy-Item -LiteralPath "$project\installer","$project\tests","$project\src" -Destination $test -Recurse
$ec=[Security.Cryptography.ECDsaCng]::new(256)
try{
 $ec.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
 $pk=$ec.Key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
 $cfg=Get-Content "$test\installer\channel.json" -Raw -Encoding UTF8|ConvertFrom-Json
 $cfg.publicKey=[Convert]::ToBase64String($pk)
 $module=[Security.Cryptography.ECDsaCng]::new(256)
 $module.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
 $cfg.modulePublicKey=[Convert]::ToBase64String($module.Key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
 $cfg.repository='Test/Loader'
 . "$test\src\Sign.ps1"
 $saved=$cfg.modulePublicKey
 $cfg.modulePublicKey=$cfg.publicKey
 [IO.File]::WriteAllText("$test\installer\channel.json",($cfg|ConvertTo-Json))
 $rejected=$false
 try{$null=Get-ReleaseChannel}catch{if($_.Exception.Message -notlike '*distinct signing keys*'){throw};$rejected=$true}
 if(!$rejected){throw 'Duplicate signing keys accepted'}
 $cfg.modulePublicKey=$saved
 [IO.File]::WriteAllText("$test\installer\channel.json",($cfg|ConvertTo-Json))
 & "$test\installer\build.ps1" -Game $Game -Release
 $wrong=[Security.Cryptography.ECDsaCng]::new(256)
 try{
  $rejected=$false
  try{& "$test\installer\StageRelease.ps1" -SigningKey $wrong.Key -Notes 'Smoke test' -NotesRu 'Test RU'}
  catch{if($_.Exception.Message -ne 'Wrong channel or key'){throw};$rejected=$true}
  if(!$rejected){throw 'Wrong update key accepted'}
 }finally{$wrong.Dispose()}
 $folder=& "$test\installer\StageRelease.ps1" -SigningKey $ec.Key -Notes 'Smoke test' -NotesRu 'Test RU'
 $bytes=[IO.File]::ReadAllBytes("$folder\update.json")
 if(!$ec.VerifyData($bytes,[IO.File]::ReadAllBytes("$folder\update.sig"))){throw 'Signature failed'}
 $meta=[Text.Encoding]::UTF8.GetString($bytes)|ConvertFrom-Json
 $exe=Get-Item "$folder\NetModLoaderSetup.exe"
 if($meta.version -ne $cfg.version -or $meta.size -ne $exe.Length -or $meta.sha256 -cne (Get-FileHash $exe.FullName).Hash){throw 'Wrong release'}
 $versions="$test\out\official\versions.json"
 $repoFile="$test\versions.json"
 function Read-TestCatalog {
  if((Get-FileHash -LiteralPath $versions).Hash -cne (Get-FileHash -LiteralPath $repoFile).Hash){throw 'Catalog copies differ'}
  [VersionCatalog]::Verify([IO.File]::ReadAllBytes($repoFile),$cfg.publicKey,$cfg.modulePublicKey)
 }
 $only=Read-TestCatalog
 if($only.Count -ne 1 -or $only['NetModLoader'].version -ne $cfg.version){throw 'Missing automatic loader entry'}

 # Only the disposable project uses this signer. Exercise the normal module release commands.
 $mock=@'
function Open-ReleaseSigner($Role){
 $source=if($Role -eq 'Updates'){$testUpdatesKey}else{$testModulesKey}
 $copy=[Security.Cryptography.ECDsaCng]::new($source)
 $copy.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
 return $copy
}
'@
 $testUpdatesKey=$ec.Key
 $testModulesKey=$module.Key
 [IO.File]::AppendAllText("$test\src\Sign.ps1",([Environment]::NewLine+$mock+[Environment]::NewLine))
 . "$test\src\Sign.ps1"
 Add-Type -AssemblyName System.IO.Compression.FileSystem
 function New-TestModule([string]$Id,[int]$Version,[string]$Contents,[string]$Publication){
  $parent=Join-Path $test ([guid]::NewGuid().ToString('N'))
  $dir=Join-Path $parent $Id
  [void][IO.Directory]::CreateDirectory($dir)
  [IO.File]::WriteAllText("$dir\C5ML$($Id)Session.lua",$Contents)
  [IO.File]::WriteAllText("$dir\C5ML$($Id)Session.xml",'<Context/>')
  Write-ModuleRecord -Path $dir -Id $Id -Name $Id -Version $Version -Release
  $dest=Join-Path $parent 'stage'
  [void][IO.Directory]::CreateDirectory($dest)
  $archive="$dest\mod.zip"
  $zip=[IO.Compression.ZipFile]::Open($archive,'Create')
  try{
   foreach($file in Get-ChildItem -LiteralPath $dir -File){
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,"$Id/$($file.Name)")
   }
  }finally{$zip.Dispose()}
  $aboutFile=Join-Path $parent "About.json"
  if($Id -eq 'HostGuard' -and $Version -eq 1){
   $dds=[byte[]]::new(16512)
   $header=[int[]]@(0x20534444,124,0x100f,64,64,256,0,0,0,0,0,0,0,0,0,0,0,0,0,32,0x41,0,32,0xff0000,0xff00,0xff,0xff000000,0x1000)
   [Buffer]::BlockCopy($header,0,$dds,0,$header.Length*4)
   [IO.File]::WriteAllBytes("$parent\Icon.dds",$dds)
  }
  [IO.File]::WriteAllText($aboutFile,(@{en="About $Id";ru="RU $Id"}|ConvertTo-Json))
  $options=@{}
  if($Publication){$options.WorkshopId=$Publication}
  & "$test\installer\StageModule.ps1" @options -Release -Id $Id -Archive $archive -ReleaseVersion "1.0.$($Version-1)" -AboutFile $aboutFile
 }
 $first=New-TestModule HostGuard 1 'return 1'
 $all=Read-TestCatalog
 $icon=(Get-FileHash (Join-Path $first '..\..\..\Icon.dds')).Hash
 if($all['HostGuard'].iconSha256 -cne $icon){throw 'Missing signed icon digest'}
 if($all.Count -ne 2 -or $all['HostGuard'].version -ne '1' -or $all['HostGuard'].releaseVersion -ne '1.0.0' -or (Split-Path $first -Leaf) -ne 'v1.0.0'){throw 'Missing automatic module entry'}
 if($all['HostGuard'].notes -cne 'About HostGuard' -or $all['HostGuard'].notesRu -cne 'RU HostGuard'){throw 'Missing localized mod descriptions'}
 $other=New-TestModule OtherMod 1 'return true' '8589934634'
 $second=New-TestModule HostGuard 2 'return 2'
 if([IO.File]::ReadAllText("$second\module.json") -notmatch '"iconSha256":null'){throw 'Missing explicit no-icon marker'}
 $null=& "$test\installer\StageCatalog.ps1" -Loader $folder -SigningKey $ec.Key
 $all=Read-TestCatalog
 if($all['HostGuard'].notes -cne 'About HostGuard' -or $all['OtherMod'].notesRu -cne 'RU OtherMod'){throw 'Mod descriptions changed across releases'}
 if($all.Count -ne 3 -or $all['HostGuard'].version -ne '2' -or $all['OtherMod'].version -ne '1' -or $all['NetModLoader'].version -ne $cfg.version){throw 'Lost catalog entry'}
 if($all['OtherMod'].workshopId -cne '8589934634'){throw 'Lost Workshop ID'}
 & "$env:WINDIR\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "$test\tests\WorkshopIndex.ps1" -Game $Game -Native "$test\out\official\installer\native" -Catalog $repoFile -Repo $cfg.repository
 if($LASTEXITCODE){throw 'Native Workshop index verification failed'}
 function Assert-CatalogRejected([scriptblock]$Operation){
  $before=(Get-FileHash $repoFile).Hash
  $output=(Get-FileHash $versions).Hash
  $rejected=$false
  try{& $Operation}catch{$rejected=$true}
  if(!$rejected -or (Get-FileHash $repoFile).Hash -ne $before -or (Get-FileHash $versions).Hash -ne $output){throw 'Unsafe catalog change'}
 }
 Assert-CatalogRejected {New-TestModule OtherMod 2 'return 2'}
 Assert-CatalogRejected {New-TestModule OtherMod 2 'return 2' '1234'}
 Assert-CatalogRejected {New-TestModule AnotherMod 1 'return 1' '8589934634'}
 Assert-CatalogRejected {& "$test\installer\StageCatalog.ps1" -Modules $first}
 Assert-CatalogRejected {New-TestModule HostGuard 2 'return 99'}
 [IO.File]::WriteAllText("$second\HostGuard.zip",'changed')
 Assert-CatalogRejected {& "$test\installer\StageCatalog.ps1" -Modules $second}
 $valid=[IO.File]::ReadAllBytes($repoFile)
 [IO.File]::WriteAllText($repoFile,'broken')
 Assert-CatalogRejected {& "$test\installer\StageCatalog.ps1" -Modules $other}
 [IO.File]::WriteAllBytes($repoFile,$valid)
 Write-Output 'PASS automatic loader and module staging, preserved other products, rejected downgrade, same-version conflict, tampering and broken catalog'
 Write-Output 'PASS staging release with temporary key, signature, version, hash and size'
}finally{if($module){$module.Dispose()};$ec.Dispose()}
