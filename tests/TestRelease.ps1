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
 $cfg.repository='Test/Loader'
 [IO.File]::WriteAllText("$test\installer\channel.json",($cfg|ConvertTo-Json))
 & "$test\installer\build.ps1" -Game $Game
 $folder=& "$test\installer\StageRelease.ps1" -SigningKey $ec.Key -Notes 'Smoke test' -NotesRu 'Test RU'
 $bytes=[IO.File]::ReadAllBytes("$folder\update.json")
 if(!$ec.VerifyData($bytes,[IO.File]::ReadAllBytes("$folder\update.sig"))){throw 'Signature failed'}
 $meta=[Text.Encoding]::UTF8.GetString($bytes)|ConvertFrom-Json
 $exe=Get-Item "$folder\Civ5ModLoaderSetup.exe"
 if($meta.version -ne $cfg.version -or $meta.size -ne $exe.Length -or $meta.sha256 -cne (Get-FileHash $exe.FullName).Hash){throw 'Wrong release'}
 Write-Output 'PASS staging release with temporary key, signature, version, hash and size'
}finally{$ec.Dispose()}
