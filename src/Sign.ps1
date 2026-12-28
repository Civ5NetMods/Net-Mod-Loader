# Windows CNG signers. Private keys never enter build directories.
function Get-ReleaseChannel {
 $cfg=Get-Content -LiteralPath "$PSScriptRoot\..\installer\channel.json" -Raw -Encoding UTF8|ConvertFrom-Json
 if(!$cfg.repository -or $cfg.modulePublicKey -ceq $cfg.publicKey){throw 'Missing repository or distinct signing keys'}
 foreach($pin in $cfg.modulePublicKey,$cfg.publicKey){
  if($pin -cnotmatch '\A[A-Za-z0-9+/]{96}\z'){throw 'Missing or invalid P-256 pin'}
  $blob=[Convert]::FromBase64String($pin)
  if([Text.Encoding]::ASCII.GetString($blob,0,4) -cne 'ECS1'){throw 'Expected ECDSA P-256'}
  $pub=[Security.Cryptography.CngKey]::Import($blob,[Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
  $pub.Dispose()
 }
 return $cfg
}
function Open-ReleaseSigner([ValidateSet('Modules','Updates')]$Role){
 $cfg=Get-ReleaseChannel
 $pin=if($Role -eq 'Modules'){$cfg.modulePublicKey}else{$cfg.publicKey}
 $key=[Security.Cryptography.CngKey]::Open("Civ5NetMods-$Role")
 try{
  if($key.ExportPolicy -ne 'None' -or $key.KeyUsage -ne 'Signing' -or
    [Convert]::ToBase64String($key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)) -cne $pin){
   throw "Wrong key or policy for $Role"
  }
  $ec=[Security.Cryptography.ECDsaCng]::new($key)
  $ec.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256
  return $ec
 }finally{$key.Dispose()}
}
$ErrorActionPreference='Stop'
# Optional display asset. Keep the existing record and archive format compatible
# with earlier loaders. Only the 43x43 BGRA pixels are transported, never a path.
function Add-ModuleIcon([xml]$Metadata,[string]$Path,[string]$Source,[switch]$Release){
 if(!(Test-Path -LiteralPath $Source)){return}
 $art=Get-Item -LiteralPath $Source
 if($art.Length -ne 16512 -or ($art.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Invalid 64x64 icon: $Source"}
 $dds=[IO.File]::ReadAllBytes($Source)
 if([Text.Encoding]::ASCII.GetString($dds,0,4) -cne 'DDS ' -or [BitConverter]::ToInt32($dds,12) -ne 64 -or
    [BitConverter]::ToInt32($dds,16) -ne 64 -or [BitConverter]::ToInt32($dds,20) -ne 256 -or
    [BitConverter]::ToString($dds,80,28) -cne '41-00-00-00-00-00-00-00-20-00-00-00-00-00-FF-00-00-FF-00-00-FF-00-00-00-00-00-00-FF'){throw "Expected BGRA8 DDS: $Source"}
 $pixels=[byte[]]::new(43*43*4)
 for($y=0;$y -lt 43;$y++){[Array]::Copy($dds,128+$y*256,$pixels,$y*172,172)}
 $record=[IO.File]::ReadAllBytes("$Path\C5ML.module")
 $tag='C5MLIcon1:'
 $body=[byte[]]([Text.Encoding]::ASCII.GetBytes($tag)+$record[0..307]+$pixels)
 $signer=if($Release){Open-ReleaseSigner Modules}else{Open-LabSigner}
 try{
   if($record.Length -ne 372 -or !$signer.VerifyData([byte[]]$record[0..307],[byte[]]$record[308..371])){throw 'Wrong icon signing channel'}
   $sig=$signer.SignData($body)
   if($sig.Length -ne 64 -or !$signer.VerifyData($body,$sig)){throw 'Invalid icon signature'}
 }finally{$signer.Dispose()}
 $text=$tag+[BitConverter]::ToString([byte[]]($sig+$pixels)).Replace('-','')
 [void]$Metadata.DocumentElement.AppendChild($Metadata.CreateComment($text))
}
function Open-LabSigner {
 $name='Civ5ModLoader-local-test-v9'
 if(![Security.Cryptography.CngKey]::Exists($name)){
    $p=[Security.Cryptography.CngKeyCreationParameters]::new()
    $p.ExportPolicy=[Security.Cryptography.CngExportPolicies]::None
    $p.KeyUsage=[Security.Cryptography.CngKeyUsages]::Signing
    $key=[Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256,$name,$p)
 }else{$key=[Security.Cryptography.CngKey]::Open($name)}
 try{$ec=[Security.Cryptography.ECDsaCng]::new($key);$ec.HashAlgorithm=[Security.Cryptography.CngAlgorithm]::Sha256;return $ec}
 finally{$key.Dispose()}
}
function Write-ModuleRecord([string]$Path,[string]$Id,[string]$Name,[int]$Version,[int]$Api=1,[bool]$Enabled=$true,[string]$Method='',[int]$Expected=0,[switch]$Release,[switch]$Managed){
 if($Id -cnotmatch '^[A-Za-z][A-Za-z0-9_]{0,30}$' -or $Name -cnotmatch '^[A-Za-z0-9 ._-]{1,47}$' -or ($Method -and $Method -cnotmatch '^[A-Za-z][A-Za-z0-9_]{0,46}$') -or $Version -lt 1 -or $Api -lt 1 -or $Api -gt 65535){throw 'Invalid metadata'}
 $names=@("Civ5$Id.dll","C5ML$($Id)Session.lua","C5ML$($Id)Session.xml","C5ML$($Id)Lobby.lua","C5ML$($Id)Lobby.xml")
 $body=[byte[]]::new(308)
 $flags=0
 if($Enabled){$flags=8}
 # A signed InGame pair uses the two Session digest slots. Never sign both.
 if((Test-Path -LiteralPath "$Path\C5ML$($Id)InGame.lua") -or (Test-Path -LiteralPath "$Path\C5ML$($Id)InGame.xml")){
    if((Test-Path -LiteralPath "$Path\$($names[1])") -or (Test-Path -LiteralPath "$Path\$($names[2])")){throw 'Session and InGame require separate modules'}
    $names[1]="C5ML$($Id)InGame.lua"
    $names[2]="C5ML$($Id)InGame.xml"
    $flags=$flags -bor 32
 }
 $sha=[Security.Cryptography.SHA256]::Create()
 try{
   for($i=0;$i -lt 5;$i++){
     $file=Join-Path $Path $names[$i]
     if(!(Test-Path -LiteralPath $file)){continue}
     $item=Get-Item -LiteralPath $file
     if($item.Length -lt 1 -or $item.Length -gt 16777216 -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw $file}
     $flags=$flags -bor @(1,2,2,4,4)[$i]
     $sha.ComputeHash([IO.File]::ReadAllBytes($file)).CopyTo($body,(148+32*$i))
   }
 }finally{$sha.Dispose()}
 foreach($i in 1,3){
    if((Test-Path -LiteralPath (Join-Path $Path $names[$i])) -ne (Test-Path -LiteralPath (Join-Path $Path $names[($i+1)]))){throw 'Missing UI pair'}
 }
 if($Managed){
    if(!($flags -band 1)){throw 'Managed modules require a native DLL'}
    $flags=$flags -bor 16
 }
 if($flags -band 32){
    if(($flags -band 1) -and !$Managed){throw 'InGame DLL must be managed'}
    $flags=$flags -band (-bnot 2)
 }
 if(!($flags -band 39) -or ($Method -and !($flags -band 1))){throw 'Missing module files'}
 [Text.Encoding]::ASCII.GetBytes('CML1').CopyTo($body,0)
 [BitConverter]::GetBytes($Version).CopyTo($body,4)
 [BitConverter]::GetBytes($Api).CopyTo($body,8)
 [BitConverter]::GetBytes([int]$flags).CopyTo($body,12)
 [BitConverter]::GetBytes($Expected).CopyTo($body,16)
 [Text.Encoding]::ASCII.GetBytes($Id).CopyTo($body,20)
 [Text.Encoding]::ASCII.GetBytes($Name).CopyTo($body,52)
 [Text.Encoding]::ASCII.GetBytes($Method).CopyTo($body,100)
 $key=if($Release){Open-ReleaseSigner Modules}else{Open-LabSigner}
 $target=Join-Path $Path 'C5ML.module'
 try{
    if(Test-Path -LiteralPath $target){
        $old=[IO.File]::ReadAllBytes($target)
        if($old.Length -eq 372 -and [Convert]::ToBase64String($old,0,308) -ceq [Convert]::ToBase64String($body) -and $key.VerifyData($body,[byte[]]$old[308..371])){return}
    }
    $signature=$key.SignData($body)
    if($signature.Length -ne 64 -or !$key.VerifyData($body,$signature)){throw 'Invalid signature'}
    [IO.File]::WriteAllBytes($target,[byte[]]($body+$signature))
 }finally{$key.Dispose()}
}
