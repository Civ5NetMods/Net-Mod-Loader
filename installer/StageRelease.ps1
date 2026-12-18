param(
 [string]$Notes,[string]$NotesRu,
 [Security.Cryptography.CngKey]$SigningKey
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\src\Sign.ps1"
$cfg=Get-ReleaseChannel
if($SigningKey){
 if(!$SigningKey.IsEphemeral -or $cfg.repository -cne 'Test/Loader'){throw 'Temporary keys are restricted to the test channel'}
 $signer=[Security.Cryptography.ECDsaCng]::new($SigningKey)
}else{
 $signer=Open-ReleaseSigner Updates
}
try{
 $public=[Convert]::ToBase64String($signer.Key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
 $installer=Split-Path $PSScriptRoot
 $out=Join-Path $installer 'out\official\installer'

 if(!$cfg.repository -or $public -cne $cfg.publicKey){throw 'Wrong channel or key'}
 foreach($s in @($Notes,$NotesRu)){
    if([String]::IsNullOrWhiteSpace($s) -or $s.Length -gt 600 -or $s -match '[\p{Cc}\[\]]'){throw 'Use 1..600 characters, no control codes or square brackets'}
 }
 $exe=Get-Item -LiteralPath "$out\NetModLoaderSetup.exe"
 $setup=[IO.File]::ReadAllBytes($exe.FullName)
 $asm=[Reflection.Assembly]::Load($setup)
 $channel=$asm.GetType('Channel',$true)
 foreach($field in @(@('Repo',$cfg.repository),@('Public',$public),@('Version',$cfg.version),@('Modules',$cfg.modulePublicKey))){
   if($channel.GetField($field[0]).GetRawConstantValue() -cne $field[1]){throw 'Wrong build, rebuild and test first'}
 }
 if($setup.Length -gt 16MB){throw 'Installer too large'}
 $sha=[Security.Cryptography.SHA256]::Create()
 try{$hash=[BitConverter]::ToString($sha.ComputeHash($setup)).Replace('-','')}finally{$sha.Dispose()}
 $meta=[ordered]@{product='NetModLoader';version=$cfg.version;size=$setup.Length;sha256=$hash;notes=$Notes;notesRu=$NotesRu}
 $bytes=[Text.Encoding]::UTF8.GetBytes(($meta|ConvertTo-Json -Compress))

 $signer.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
 $sig=$signer.SignData($bytes)
 if(!$signer.VerifyData($bytes,$sig) -or $sig.Length -ne 64){throw 'Signature failed'}
 $folder=Join-Path $out ('releases\v'+$cfg.version)
 if(Test-Path -LiteralPath $folder){throw 'Release already staged'}
 [void][IO.Directory]::CreateDirectory($folder)
 [IO.File]::WriteAllBytes("$folder\NetModLoaderSetup.exe",$setup)
 if((Get-FileHash -LiteralPath "$folder\NetModLoaderSetup.exe" -Algorithm SHA256).Hash -cne $hash){throw 'Setup changed'}
 [IO.File]::WriteAllBytes("$folder\update.json",$bytes)
 [IO.File]::WriteAllBytes("$folder\update.sig",$sig)
 try{
  $null=& "$PSScriptRoot\StageCatalog.ps1" -Loader $folder -SigningKey $SigningKey
 }catch{throw "Release incomplete. Fix the error and retry StageCatalog.ps1 -Loader '$folder'. $($_.Exception.Message)"}
 Write-Output $folder
}finally{$signer.Dispose()}
