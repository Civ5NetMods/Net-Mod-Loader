# Production slot implementation on read-only data in a standalone x86 test EXE.
param([string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
$work="$root\out\hook-tests"
[void][IO.Directory]::CreateDirectory($work)
Push-Location -LiteralPath $work
try{
@"
LIBRARY kernel32.dll
EXPORTS
LoadLibraryA@4
FreeLibrary@4
GetProcAddress@8
GetModuleHandleA@4
ExitProcess@4
CreateEventA@16
SetEvent@4
WaitForSingleObject@8
CreateThread@24
CloseHandle@4
GetModuleHandleW@4
GetModuleHandleExW@12
VirtualQuery@12
VirtualProtect@16
QueryPerformanceCounter@4
GetStdHandle@4
WriteFile@20
"@ | Set-Content win.def -Encoding ASCII
& "$LLVM\llvm-dlltool.exe" -m i386 -k -d win.def -l win.lib
if($LASTEXITCODE){throw 'Import library'}
$flags=@('--target=i686-pc-windows-msvc','-std=c11','-O2','-ffreestanding','-Wall','-Wextra','-Werror','-I',"$root\src")
$opts=@('-flavor','link','/machine:x86','/nodefaultlib','/dynamicbase','/nxcompat')
foreach($id in 'A','B'){
    $define=if($id -eq 'A'){'-DFIRST'}else{'-DSECOND'}
    & "$LLVM\clang.exe" @flags $define -c "$PSScriptRoot\Client.c" -o "$id.o"
    if($LASTEXITCODE){throw "Compile $id"}
    & "$LLVM\ld.lld.exe" @opts /dll /noentry "/out:$id.dll" "$id.o"
    if($LASTEXITCODE){throw "Link $id"}
}
& "$LLVM\clang.exe" @flags -c "$PSScriptRoot\Host.c" -o Host.o
if($LASTEXITCODE){throw 'Compile host'}
& "$LLVM\ld.lld.exe" @opts /subsystem:console /entry:start /out:Test.exe Host.o win.lib
if($LASTEXITCODE){throw 'Link host'}
$ticks=@(& .\Test.exe)
if($LASTEXITCODE){throw "Host.c check failed at line $LASTEXITCODE"}
if($ticks.Count -ne 20){throw 'Missing timing samples'}
foreach($i in 0..3){
    $sorted=@(0..4 | ForEach-Object {[long]$ticks[$_*4+$i]} | Sort-Object)
    $ns=1000.0*$sorted[2]/[Diagnostics.Stopwatch]::Frequency
    '{0} median {1:F1} ns/call (5 x 1M)' -f @('direct','V1','V2 single','V2 five phases')[$i],$ns
}
'PASS two DLLs, 100 cycles, 1M updates, thread drain, cached pointers, page protection and conflict rollback'
'PASS v2 shared DLLs in both orders, priority, filter, replacement, post-call outcome, optional rollback and v1 exclusivity'
}finally{Pop-Location}
