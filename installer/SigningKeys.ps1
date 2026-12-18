# Windows PowerShell 5.1. Never print a password or export a plaintext private key.
[CmdletBinding(DefaultParameterSetName='Test')]
param(
 [Parameter(ParameterSetName='Test')][switch]$Test,
 [Parameter(Mandatory,ParameterSetName='Check')][switch]$CheckBackup,
 [Parameter(ParameterSetName='Check')][switch]$ShowPassword,
 [Parameter(Mandatory,ParameterSetName='Create')][switch]$Create,
 [Parameter(Mandatory,ParameterSetName='Restore')][string]$Restore,
 [Parameter(Mandatory,ParameterSetName='Create')]
 [Parameter(Mandatory,ParameterSetName='Check')]
 [Parameter(Mandatory,ParameterSetName='Restore')][ValidateSet('Modules','Updates')][string]$Role,
 [Parameter(ParameterSetName='Create')][switch]$GeneratePassword
)
$ErrorActionPreference='Stop'
$store='Cert:\CurrentUser\My'
$homeDir=Join-Path $env:LOCALAPPDATA 'Civ5NetMods\Signing'
$format=[Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob
function New-RandomPassword {
 $bytes=New-Object byte[] 32
 $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
 try{
  $rng.GetBytes($bytes)
  return ConvertTo-SecureString ([Convert]::ToBase64String($bytes)) -AsPlainText -Force
 }finally{$rng.Dispose();[Array]::Clear($bytes,0,$bytes.Length)}
}
function Assert-FreeName($name){
 if([Security.Cryptography.CngKey]::Exists($name) -or
    (Get-ChildItem $store | Where-Object Subject -eq "CN=$name")){throw "Already exists: $name"}
}
function Test-Signer($name,$pin,[switch]$Restored){
 $key=[Security.Cryptography.CngKey]::Open($name)
 try{
  if($key.KeyUsage -ne 'Signing' -or ($Restored -and $key.ExportPolicy -ne 'None')){throw 'Wrong key policy'}
  $public=[Convert]::ToBase64String($key.Export($format))
  if($pin -and $pin -cne $public){throw 'Wrong signing key'}
  $signer=[Security.Cryptography.ECDsaCng]::new($key)
  try{
   $data=[guid]::NewGuid().ToByteArray()
   $sig=$signer.SignData($data)
   if($signer.KeySize -ne 256 -or $sig.Length -ne 64 -or !$signer.VerifyData($data,$sig)){throw 'Signature failed'}
  }finally{$signer.Dispose()}
  return $public
 }finally{$key.Dispose()}
}
function Test-Backup($path,$password,$name,$pin){
 $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new($path,$password,
    [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
 try{
  if(!$cert.HasPrivateKey -or $cert.Subject -cne "CN=$name"){throw 'Wrong certificate'}
  $ec=[Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPrivateKey($cert)
  try{
   if([Convert]::ToBase64String($ec.Key.Export($format)) -cne $pin){throw 'Wrong backup key'}
   $data=[guid]::NewGuid().ToByteArray()
   if(!$ec.VerifyData($data,$ec.SignData($data))){throw 'Backup signature failed'}
  }finally{$ec.Dispose()}
 }finally{$cert.Dispose()}
}
function Import-Signer($path,$password,$name,$pin){
 Assert-FreeName $name
 Test-Backup $path $password $name $pin
 $cert=Import-PfxCertificate -FilePath $path -Password $password -CertStoreLocation $store
 $null=Test-Signer $name $pin -Restored
 return $cert
}
function New-Backup($name,$path,$password){
 Assert-FreeName $name
 $cert=New-SelfSignedCertificate -Subject "CN=$name" -Container $name -Type Custom -KeyAlgorithm ECDSA_nistP256 -KeyExportPolicy ExportableEncrypted -KeyUsage DigitalSignature -KeyUsageProperty Sign -CertStoreLocation $store -Provider 'Microsoft Software Key Storage Provider'
 try{
  $pin=Test-Signer $name
  $null=Export-PfxCertificate -Cert $cert -FilePath $path -Password $password -CryptoAlgorithmOption AES256_SHA256 -NoClobber -ChainOption EndEntityCertOnly
  Test-Backup $path $password $name $pin
 }finally{
  # Only the certificate created by this invocation, before the final non-exportable import.
  Remove-Item -LiteralPath "$store\$($cert.Thumbprint)" -DeleteKey -Force
 }
 return $pin
}
function Test-RoundTrip {
 $name='Civ5NetMods-Probe-'+[guid]::NewGuid().ToString('N')
 $path=Join-Path $env:TEMP "$name.pfx"
 $password=New-RandomPassword
 try{
  $pin=New-Backup $name $path $password
  $wrong=New-RandomPassword
  try{
   $accepted=$false
   try{Test-Backup $path $wrong $name $pin;$accepted=$true}catch [Security.Cryptography.CryptographicException]{}
   if($accepted){throw 'Incorrect password accepted'}
  }finally{$wrong.Dispose()}
  $cert=Import-Signer $path $password $name $pin
  try{
   $accepted=$false
   try{Test-Signer $name 'wrong' -Restored;$accepted=$true}catch{if($_.Exception.Message -ne 'Wrong signing key'){throw}}
   if($accepted){throw 'Incorrect pin accepted'}
  }finally{Remove-Item -LiteralPath "$store\$($cert.Thumbprint)" -DeleteKey -Force}
  Assert-FreeName $name
  Write-Host 'PASS encrypted PFX, wrong password, restore, public pin, signing, non-exportable key and cleanup'
 }finally{
  $password.Dispose()
  if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
 }
}
if($PSCmdlet.ParameterSetName -eq 'Test'){Test-RoundTrip;return}
if($Create){Test-RoundTrip}
$cfg=Get-Content "$PSScriptRoot\channel.json" -Raw -Encoding UTF8|ConvertFrom-Json
$field=if($Role -eq 'Modules'){'modulePublicKey'}else{'publicKey'}
$Role=if($Role -eq 'Modules'){'Modules'}else{'Updates'}
$name="Civ5NetMods-$Role"
$path="$homeDir\Backups\$name.pfx"
$secret="$homeDir\Local\$name.dpapi"
if($CheckBackup){
 if(!$cfg.$field){throw 'Missing public pin'}
 $password=Get-Content -LiteralPath $secret | ConvertTo-SecureString
 try{
  Test-Backup $path $password $name $cfg.$field
  Write-Host "PASS backup matches $name"
  if($ShowPassword){
   # Local display only. Do not send secrets to stdout or the clipboard.
   Add-Type -AssemblyName System.Windows.Forms
   $cred=[Net.NetworkCredential]::new('', $password)
   [void][Windows.Forms.MessageBox]::Show($cred.Password,$name)
  }
 }finally{$password.Dispose()}
 return
}
Assert-FreeName $name
if($Restore){
 if(!$cfg.$field){throw 'Missing public pin'}
 $password=Read-Host 'PFX password' -AsSecureString
 try{$null=Import-Signer (Get-Item -LiteralPath $Restore).FullName $password $name $cfg.$field}
 finally{$password.Dispose()}
 Write-Host "Restored $name"
 return
}
if($cfg.$field){throw "Already pinned: $field"}
if((Test-Path -LiteralPath $path) -or (Test-Path -LiteralPath $secret)){throw 'Backup already exists'}
[void][IO.Directory]::CreateDirectory((Split-Path $path))
if($GeneratePassword){
 [void][IO.Directory]::CreateDirectory((Split-Path $secret))
 $password=New-RandomPassword
 try{ConvertFrom-SecureString $password | Out-File -LiteralPath $secret -Encoding ascii -NoClobber}
 finally{$password.Dispose()}
 $password=Get-Content -LiteralPath $secret | ConvertTo-SecureString
}else{
 $password=Read-Host 'New PFX password (20+ characters)' -AsSecureString
 if($password.Length -lt 20){throw 'Password too short'}
}
try{
 $pin=New-Backup $name $path $password
 $null=Import-Signer $path $password $name $pin
 Write-Output "$field = $pin"
}finally{$password.Dispose()}
