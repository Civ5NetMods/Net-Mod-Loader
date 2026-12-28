# Local test only. Does not install anything, sign updates or edit the release catalog.
param([switch]$InstalledChannel,[string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
. "$root\src\Sign.ps1"
if(!$LLVM){$LLVM=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$channel=if($InstalledChannel){'installed'}else{'lab'}
$stage="$root\out\test-addon\$channel"
$pkg="$stage\MODS\Test Addon (v 1)"
[void][IO.Directory]::CreateDirectory($pkg)
Push-Location -LiteralPath $stage
try{
    @('LIBRARY lua51_Win32.dll','EXPORTS','lua_createtable','lua_pushinteger','lua_pushstring','lua_rawset','lua_pushcclosure') | Set-Content Lua.def -Encoding ASCII
    & "$LLVM\llvm-dlltool.exe" -m i386 -k -d Lua.def -l Lua.lib
    if($LASTEXITCODE){throw 'Lua import library'}
    & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -c "$PSScriptRoot\TestAddon.c" -o TestAddon.o
    if($LASTEXITCODE){throw 'Test Addon compilation'}
    & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro /out:Civ5TestAddon.dll TestAddon.o Lua.lib
    if($LASTEXITCODE){throw 'Test Addon link'}
    Copy-Item -LiteralPath "$stage\Civ5TestAddon.dll","$PSScriptRoot\C5MLTestAddonLobby.lua","$PSScriptRoot\C5MLTestAddonLobby.xml" -Destination $pkg
    [void][xml][IO.File]::ReadAllText("$pkg\C5MLTestAddonLobby.xml")
    Write-ModuleRecord -Path $pkg -Id TestAddon -Name 'Test Addon' -Version 1 -Method TestAddonVersion -Expected 1 -Release:$InstalledChannel
    $doc=[xml]'<Mod id="a44ea003-65dd-45e1-b76b-172e9cc723f0" version="1"><Properties><Name>Test Addon</Name><ModuleVersion>1</ModuleVersion><ReleaseVersion>1.0.0</ReleaseVersion><Civ5NetMods>1</Civ5NetMods><Description>Local lobby activation test</Description><Authors>Civ5NetMods</Authors><AffectsSavedGames>0</AffectsSavedGames><SupportsSinglePlayer>0</SupportsSinglePlayer><SupportsMultiplayer>1</SupportsMultiplayer><SupportsHotSeat>0</SupportsHotSeat><SupportsMac>0</SupportsMac></Properties><Dependencies/><References/><Blocks/><Files/></Mod>'
    foreach($name in 'Civ5TestAddon.dll','C5MLTestAddonLobby.lua','C5MLTestAddonLobby.xml','C5ML.module'){
        $row=$doc.CreateElement('File')
        $row.InnerText=$name
        $row.SetAttribute('import','0')
        $row.SetAttribute('md5',(Get-FileHash -LiteralPath "$pkg\$name" -Algorithm MD5).Hash)
        [void]$doc.SelectSingleNode('/Mod/Files').AppendChild($row)
    }
    Add-ModuleIcon -Metadata $doc -Path $pkg -Source "$PSScriptRoot\Icon.dds" -Release:$InstalledChannel
    [IO.File]::WriteAllText("$pkg\TestAddon.modinfo",$doc.OuterXml,[Text.UTF8Encoding]::new($false))
    if(@(Get-ChildItem -LiteralPath $pkg -Force).Count -ne 5){throw 'Unexpected files in test package'}
    if(!$InstalledChannel){& "$root\src\Compile.ps1" -CatalogDirectory $stage -LLVM $LLVM}
    "Built Test Addon ($channel) in $pkg"
}finally{Pop-Location}
