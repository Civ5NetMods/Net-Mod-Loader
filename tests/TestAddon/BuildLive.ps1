# Local test package only. The signed controller and its fixed Test Addon
# fixture must never be shipped. This step only writes under out/test-addon.
param([string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
. "$root\src\Sign.ps1"
if(!$LLVM){$LLVM=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$source=Join-Path $root 'out\test-addon\installed\MODS\Test Addon (v 1)\Civ5TestAddon.dll'
$target=Join-Path ([Environment]::GetFolderPath('MyDocuments')) "My Games\Sid Meier's Civilization 5\MODS\Test Addon Lab (v 1)\Civ5TestAddon.dll"
if($target -notmatch "^[A-Za-z]:\\[A-Za-z0-9 .'_()\\-]+$"){throw 'Unsupported test path'}
$hash=(Get-FileHash -LiteralPath $source).Hash
if($hash -cne '18688D416D4D0ED1704BB74FD354B604D559984EE0B63346BE2595FA3FC12CB6'){throw 'Use the tested TestAddon build'}
$work=Join-Path $root ('out\test-addon\live-'+[guid]::NewGuid().ToString('N'))
$package=Join-Path $work 'Test Addon Lab (v 1)'
[void](New-Item -ItemType Directory -Path $package)
$escaped=$target.Replace('\','\\')
$bytes=[regex]::Matches($hash,'..') | ForEach-Object {'0x'+$_.Value}
Push-Location -LiteralPath $work
try{
    @('#define TEST_DLL "'+$escaped+'"'
      '#define TEST_WIDE L"'+$escaped+'"'
      '#define TEST_SIZE '+(Get-Item -LiteralPath $source).Length
      '#define TEST_HASH {'+($bytes -join ',')+'}'
    ) | Set-Content Fixture.h -Encoding ASCII
    $code=[IO.File]::ReadAllText("$PSScriptRoot\Isolated.c")
    $imports=[regex]::Matches($code,'\b(luaL?_\w+)\(') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique
    (@('LIBRARY lua51_Win32.dll','EXPORTS')+$imports) | Set-Content Lua.def -Encoding ASCII
    @('LIBRARY KERNEL32.dll','EXPORTS','GetModuleHandleW@4','CreateFileW@28','ReadFile@20','CloseHandle@4') | Set-Content Win.def -Encoding ASCII
    @('LIBRARY bcrypt.dll','EXPORTS','BCryptOpenAlgorithmProvider@16','BCryptHash@28','BCryptCloseAlgorithmProvider@8') | Set-Content Hash.def -Encoding ASCII
    foreach($name in 'Lua','Win','Hash'){
        & "$LLVM\llvm-dlltool.exe" -m i386 -k -d "$name.def" -l "$name.lib"
        if($LASTEXITCODE){throw "Import library $name"}
    }
    & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I $work -Dluaopen_TestAddonLab=luaopen_Civ5TestAddonLab -c "$PSScriptRoot\Isolated.c" -o Isolated.o
    if($LASTEXITCODE){throw 'Compile test host'}
    & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro /out:Civ5TestAddonLab.dll Isolated.o Lua.lib Win.lib Hash.lib
    if($LASTEXITCODE){throw 'Link test host'}
    [void][xml][IO.File]::ReadAllText("$PSScriptRoot\C5MLTestAddonLabLobby.xml")
    Copy-Item -LiteralPath $source,"$work\Civ5TestAddonLab.dll","$PSScriptRoot\C5MLTestAddonLabLobby.xml","$PSScriptRoot\C5MLTestAddonLabLobby.lua" -Destination $package
    Write-ModuleRecord -Path $package -Id TestAddonLab -Name 'Test Addon Lab' -Version 1 -Release
    Write-Output $work
}finally{Pop-Location}
