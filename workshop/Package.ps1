param(
 [Parameter(Mandatory=$true)][string]$GuardRoot
)
# Prepare Workshop v1 archives from the exact assets in the signed release catalog.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$channel=Get-Content "$root\installer\channel.json" -Raw -Encoding UTF8|ConvertFrom-Json
Add-Type -Path "$root\installer\ModulePackage.cs","$root\installer\WorkshopUpdate.cs","$root\installer\VersionCatalog.cs" -ReferencedAssemblies System.dll,System.Core.dll,System.Xml.dll,System.IO.Compression.dll,System.Web.Extensions.dll
$catalog=[VersionCatalog]::Verify([IO.File]::ReadAllBytes("$root\versions.json"),$channel.publicKey,$channel.modulePublicKey)
$build=Join-Path $root 'out\workshop\publication'
$run=Join-Path $build ([Guid]::NewGuid().ToString('N'))
$loader=$catalog['NetModLoader'].version
$guard=$catalog['HostGuard'].releaseVersion
$utf=[Text.UTF8Encoding]::new($false)
function Check-Asset($product,$path) {
 $record=$catalog[$product]
 if((Get-FileHash -LiteralPath $path).Hash -ne $record.sha256 -or (Get-Item -LiteralPath $path).Length -ne $record.size){throw "Wrong release asset: $product"}
}
$exe="$root\out\official\installer\releases\v$loader\NetModLoaderSetup.exe"
$zip="$GuardRoot\releases\official\HostGuard\v$guard\HostGuard.zip"
Check-Asset NetModLoader $exe
Check-Asset HostGuard $zip
if($catalog['HostGuard'].workshopId -ne '3858250185' -or [VersionCatalog]::LoaderPublication -ne 3858250019){throw 'Wrong Workshop ID'}
$setup="$run\loader"
[void][IO.Directory]::CreateDirectory($setup)
Copy-Item -LiteralPath $exe -Destination "$setup\NetModLoaderSetup.exe"
$md5=(Get-FileHash -LiteralPath $exe -Algorithm MD5).Hash
[IO.File]::WriteAllText("$setup\NetModLoaderSetup.modinfo",@"
<?xml version="1.0" encoding="utf-8"?>
<Mod id="cee21563-6b59-45f2-90cf-3fba847c37b1" version="1">
 <Properties>
  <Name>Net Mod Loader</Name>
  <Teaser>Multiplayer mods for Civilization V on Windows</Teaser>
  <Description>NetModLoaderSetup.exe $loader. Закройте игру и запустите установщик из папки мода. Галочку ставить не нужно. / Close the game and run the installer in this folder. Leave this item unchecked.</Description>
  <Authors>spirit-of-wars (Civ5NetMods)</Authors>
  <AffectsSavedGames>0</AffectsSavedGames><SupportsSinglePlayer>1</SupportsSinglePlayer><SupportsMultiplayer>0</SupportsMultiplayer><SupportsHotSeat>0</SupportsHotSeat><SupportsMac>0</SupportsMac>
 </Properties>
 <Dependencies/><References/><Blocks/>
 <Files><File md5="$md5" import="0">NetModLoaderSetup.exe</File></Files>
</Mod>
"@,$utf)
$files=@('C5ML.module','C5MLHostGuardLobby.lua','C5MLHostGuardLobby.xml','C5MLHostGuardSession.lua','C5MLHostGuardSession.xml','Civ5HostGuard.dll','HostGuard.modinfo')
$contents=@(tar.exe -tf $zip)
if($LASTEXITCODE -or (Compare-Object @($files|ForEach-Object {"Host Guard (v 1)/$_"}) $contents)){throw 'Unexpected Host Guard archive layout'}
tar.exe -xf $zip -C $run
if($LASTEXITCODE){throw 'Cannot unpack release'}
function New-WorkshopPackage($name,$id,$src,$inputs,$project,$version) {
 $folder="$run\$id"
 $check="$folder\unpacked"
 [void][IO.Directory]::CreateDirectory($check)
 $file="$folder\$name.civ5mod"
 tar.exe -cf $file --format=7zip -C $src @inputs
 if($LASTEXITCODE){throw 'Cannot create .civ5mod'}
 tar.exe -xf $file -C $check
 if($LASTEXITCODE -or (Compare-Object $inputs @((Get-ChildItem -LiteralPath $check -Force).Name))){throw 'Unexpected archive contents'}
 foreach($f in $inputs){
  if((Get-FileHash -LiteralPath "$check\$f").Hash -ne (Get-FileHash -LiteralPath "$src\$f").Hash){throw "Wrong bytes in $f"}
 }
 $xml=([xml][IO.File]::ReadAllText((Get-ChildItem -LiteralPath $check -Filter '*.modinfo').FullName)).Mod
 if($xml.version -ne '1' -or $xml.Properties.Name -cne $name -or @($xml.Files.File).Count -ne ($inputs.Count-1)){throw "Invalid $name metadata"}
 foreach($f in $xml.Files.File){
  if($inputs -notcontains $f.InnerText -or $f.md5 -ne (Get-FileHash -LiteralPath "$check\$($f.InnerText)" -Algorithm MD5).Hash){throw "File check failed in $name"}
 }
 foreach($f in 'Cover.png','Description.bbcode'){Copy-Item -LiteralPath "$project\workshop\$f" -Destination $folder}
 [IO.File]::WriteAllText("$folder\Version.txt",$version,$utf)
 Write-Host "$name $version v1 $((Get-FileHash -LiteralPath $file).Hash)"
}
New-WorkshopPackage 'Net Mod Loader' '3858250019' $setup @('NetModLoaderSetup.exe','NetModLoaderSetup.modinfo') $root $loader
New-WorkshopPackage 'Host Guard' '3858250185' "$run\Host Guard (v 1)" $files $GuardRoot $guard
Write-Output $run
