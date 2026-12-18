param(
 [Parameter(Mandatory=$true,ParameterSetName='Named')][string]$KeyName,
 [Parameter(Mandatory=$true,ParameterSetName='Memory')][Security.Cryptography.CngKey]$SigningKey,
 [string]$Notes,[string]$NotesRu,[Parameter(ParameterSetName='Named')][switch]$NewKey
)
# The private CNG key never enters the repository or release files.
$ErrorActionPreference='Stop'
if($KeyName -eq 'Civ5ModLoader-local-test-v9' -or ($SigningKey -and !$SigningKey.IsEphemeral)){throw 'Use a separate named signing key for updates'}
if($SigningKey){$key=$SigningKey}elseif($NewKey){
 if([Security.Cryptography.CngKey]::Exists($KeyName)){throw 'Key already exists'}
 $props=[Security.Cryptography.CngKeyCreationParameters]::new()
 $props.ExportPolicy=[Security.Cryptography.CngExportPolicies]::None
 $props.KeyUsage=[Security.Cryptography.CngKeyUsages]::Signing
 $key=[Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256,$KeyName,$props)
}else{$key=[Security.Cryptography.CngKey]::Open($KeyName)}
try{
 $public=[Convert]::ToBase64String($key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
 if($NewKey){Write-Output $public;return}
 $installer=Split-Path $PSScriptRoot
 $out=Join-Path $installer 'out\installer'
 $cfg=Get-Content -LiteralPath "$PSScriptRoot\channel.json" -Raw -Encoding UTF8|ConvertFrom-Json
 if(!$cfg.repository -or $public -cne $cfg.publicKey){throw 'Wrong channel or key'}
 foreach($s in @($Notes,$NotesRu)){
    if([String]::IsNullOrWhiteSpace($s) -or $s.Length -gt 600 -or $s -match '[\p{Cc}\[\]]'){throw 'Use 1..600 characters, no control codes or square brackets'}
 }
 $exe=Get-Item -LiteralPath "$out\Civ5ModLoaderSetup.exe"
 $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe.FullName))
 $channel=$asm.GetType('Channel',$true)
 foreach($field in @(@('Repo',$cfg.repository),@('Public',$public),@('Version',$cfg.version))){
   if($channel.GetField($field[0]).GetRawConstantValue() -cne $field[1]){throw 'Wrong build, rebuild and test first'}
 }
 if($exe.Length -gt 16MB){throw 'Installer too large'}
 $hash=(Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash
 $meta=[ordered]@{product='Civ5ModLoader';version=$cfg.version;size=$exe.Length;sha256=$hash;notes=$Notes;notesRu=$NotesRu}
 $bytes=[Text.Encoding]::UTF8.GetBytes(($meta|ConvertTo-Json -Compress))
 $signer=[Security.Cryptography.ECDsaCng]::new($key)
 try{
   $signer.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
   $sig=$signer.SignData($bytes)
   if(!$signer.VerifyData($bytes,$sig) -or $sig.Length -ne 64){throw 'Signature failed'}
 }finally{$signer.Dispose()}
 $folder=Join-Path $out ('releases\v'+$cfg.version)
 if(Test-Path -LiteralPath $folder){throw 'Release already staged'}
 [void][IO.Directory]::CreateDirectory($folder)
 Copy-Item -LiteralPath $exe.FullName -Destination $folder
 if((Get-FileHash -LiteralPath "$folder\Civ5ModLoaderSetup.exe" -Algorithm SHA256).Hash -cne $hash){throw 'Setup changed'}
 [IO.File]::WriteAllBytes("$folder\update.json",$bytes)
 [IO.File]::WriteAllBytes("$folder\update.sig",$sig)
 Write-Output $folder
}finally{if(!$SigningKey){$key.Dispose()}}
