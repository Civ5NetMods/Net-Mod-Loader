# Windows PowerShell x86. Run Build.ps1 first to create the signed lab fixture.
param([Parameter(Mandatory=$true)][string]$Game,[string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\LuaVM.ps1" -Game $Game
if(!$LLVM){$LLVM=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$root=Split-Path (Split-Path $PSScriptRoot)
$lab=Join-Path $root 'out\test-addon\lab'
$source=Join-Path $lab 'MODS\Test Addon (v 1)'
$fixture=Join-Path $source 'Civ5TestAddon.dll'
$work=Join-Path $lab ('unload-'+[guid]::NewGuid().ToString('N'))
if($work -notmatch '^[A-Za-z]:\\[A-Za-z0-9 ._()\\-]+$'){throw 'Use an ASCII lab path'}
if(!(Test-Path -LiteralPath $fixture)){throw 'Build tests\TestAddon\Build.ps1 first'}
$verify=@"
local found=assert(package.loadlib([==[@LAB@\FixtureCatalog.dll]==],"luaopen_C5MLCatalog"))()
assert(found.ok==1 and #found.items==1 and found.rejected==0)
local spec=found.items[1]
assert(spec.id=="TestAddon" and spec.native==1 and spec.Lobby~=0 and not spec.problem)
assert(spec.base==[==[@SOURCE@\]==])
return "PASS signed Test Addon fixture"
"@
[PathVM]::Check($verify.Replace('@LAB@',$lab).Replace('@SOURCE@',$source))
[void](New-Item -ItemType Directory -Path $work)
$copy=Join-Path $work 'Civ5TestAddon.dll'
Copy-Item -LiteralPath $fixture -Destination $copy
$hash=(Get-FileHash -LiteralPath $fixture).Hash
if((Get-FileHash -LiteralPath $copy).Hash -ne $hash){throw 'DLL copy mismatch'}
$done=$false
Push-Location -LiteralPath $work
try{
    ('#define TEST_DLL "'+$copy.Replace('\','\\')+'"') | Set-Content Fixture.h -Encoding ASCII
    $code=[IO.File]::ReadAllText("$PSScriptRoot\Isolated.c")
    $imports=[regex]::Matches($code,'\b(luaL?_\w+)\(') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique
    (@('LIBRARY lua51_Win32.dll','EXPORTS')+$imports) | Set-Content Lua.def -Encoding ASCII
    @('LIBRARY KERNEL32.dll','EXPORTS','GetModuleHandleW@4') | Set-Content Win.def -Encoding ASCII
    foreach($name in 'Lua','Win'){
        & "$LLVM\llvm-dlltool.exe" -m i386 -k -d "$name.def" -l "$name.lib"
        if($LASTEXITCODE){throw "Import library $name"}
    }
    & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I $work -c "$PSScriptRoot\Isolated.c" -o Isolated.o
    if($LASTEXITCODE){throw 'Compile test host'}
    & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro /out:TestAddonLab.dll Isolated.o Lua.lib Win.lib
    if($LASTEXITCODE){throw 'Link test host'}
    $script=[IO.File]::ReadAllText("$PSScriptRoot\Unload.lua").Replace('@HOST@',"$work\TestAddonLab.dll").Replace('@COPY@',$copy).Replace('@LOBBY@',"$source\C5MLTestAddonLobby.lua")
    [PathVM]::Check("local baseline=true"+[char]10+$script)
    [PathVM]::Check("local baseline=false"+[char]10+$script)
    if((Get-FileHash -LiteralPath $copy).Hash -ne $hash){throw 'Restored DLL mismatch'}
    'PASS restored bytes match signed fixture'
    $done=$true
}finally{
    Pop-Location
    # Keep a failed build for diagnosis. Clean only known, disposable test outputs.
    if($done -and (Resolve-Path -LiteralPath $work).ProviderPath -eq $work -and
       (Split-Path $work) -eq $lab -and (Split-Path $work -Leaf) -match '^unload-[0-9a-f]{32}$' -and
       !((Get-Item -LiteralPath $work).Attributes -band [IO.FileAttributes]::ReparsePoint)){
        foreach($file in 'Civ5TestAddon.dll','TestAddonLab.dll','TestAddonLab.lib','Fixture.h','Isolated.o','Lua.def','Lua.lib','Win.def','Win.lib'){
            $path=Join-Path $work $file
            if(Test-Path -LiteralPath $path -PathType Leaf){Remove-Item -LiteralPath $path}
        }
        [IO.Directory]::Delete($work,$false)
    }
}
