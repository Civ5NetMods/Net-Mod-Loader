# Offline regression for signed, dual-ABI module archives. Pass an ordered map of ID to ZIP.
param([Parameter(Mandatory)][string]$Game,
      [Parameter(Mandatory)][System.Collections.IDictionary]$Archives,
      [string]$LLVM=$env:CIV5_LLVM,[switch]$LegacyOnly)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
. "$root\src\Sign.ps1"
Add-Type -AssemblyName System.IO.Compression
Add-Type -Path "$root\installer\ModulePackage.cs","$root\installer\WorkshopUpdate.cs","$root\installer\VersionCatalog.cs" -ReferencedAssemblies System.dll,System.Core.dll,System.Xml.dll,System.IO.Compression.dll,System.Web.Extensions.dll
$pin=(Get-ReleaseChannel).modulePublicKey
if(!$Archives.Count){throw 'No modules'}
$game=(Resolve-Path -LiteralPath $game).Path
$work="$root\out\hook-tests\modules"
[void][IO.Directory]::CreateDirectory($work)
$names=@()
$vars=@()
foreach($id in $Archives.Keys){
    $data=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Archives[$id]).Path)
    $version=[ModulePackage]::ValidateArchive($id,$data,$pin)
    $pkg=[ModulePackage]::new($id,0,$pin,$work,$work)
    $stream=[IO.MemoryStream]::new($data)
    try{$files=$pkg.Unpack($stream,$version)}finally{$stream.Dispose()}
    $dll="Civ5$id.dll"
    if(!$files.ContainsKey($dll)){throw "No DLL for $id"}
    [IO.File]::WriteAllBytes("$work\$dll",$files[$dll])
    $names+='"'+$id+'"'
    $vars+='L"TEST_'+$id+'"'
}
$lua="$game\lua51_Win32.dll"
if((Get-FileHash -LiteralPath $lua).Hash -ne 'B310EE97D2C847E9D48E50DC4147471DC4D8714767586CBE2C1B8CCDF397A212'){throw 'Lua test runtime mismatch'}
Push-Location -LiteralPath $work
$old=@{}
try{
    foreach($id in $Archives.Keys){
        $old["TEST_$id"]=[Environment]::GetEnvironmentVariable("TEST_$id")
        [Environment]::SetEnvironmentVariable("TEST_$id","$work\Civ5$id.dll")
    }
    $old['TEST_LUA']=$env:TEST_LUA
    $old['TEST_PROFILE']=$env:TEST_PROFILE
    $env:TEST_LUA=$lua
    "enum {legacyOnly=$([int]$LegacyOnly.IsPresent)};","static const char *names[]={$($names -join ',')};","static const W *files[]={$($vars -join ',')};" | Set-Content Modules.inc -Encoding ASCII
    @('LIBRARY KERNEL32.dll','EXPORTS','ExitProcess@4','GetEnvironmentVariableW@12','LoadLibraryW@4','FreeLibrary@4',
      'GetProcAddress@8','CreateFileW@28','CreateFileMappingW@24','MapViewOfFileEx@24','VirtualProtect@16','UnmapViewOfFile@4','CloseHandle@4') | Set-Content Win.def -Encoding ASCII
    & "$LLVM\llvm-dlltool.exe" -m i386 -k -d Win.def -l Win.lib
    if($LASTEXITCODE){throw 'Import library'}
    & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I "$root\src" -I "$work" -c "$PSScriptRoot\Modules.c" -o Modules.o
    if($LASTEXITCODE){throw 'Compile profile test'}
    & "$LLVM\ld.lld.exe" -flavor link /subsystem:console /machine:x86 /nodefaultlib /nxcompat /base:0x35000000 /entry:start /out:Modules.exe Modules.o Win.lib
    if($LASTEXITCODE){throw 'Link profile test'}
    foreach($exe in 'CivilizationV.exe','CivilizationV_DX11.exe','CivilizationV_Tablet.exe'){
        $env:TEST_PROFILE="$game\$exe"
        & .\Modules.exe
        if($LASTEXITCODE){throw "$exe failed check at Modules.c line $LASTEXITCODE"}
        $mode=if($LegacyOnly){'legacy DLLs without ABI 2'}else{'ABI 1, all slots shared via ABI 2'}
        "PASS $exe $mode, both orders, independent reload, restoration ($($Archives.Keys -join ', '))"
    }
}finally{
    foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}
    Pop-Location
}
