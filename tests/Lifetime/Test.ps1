# Windows PowerShell x86. Use the existing local development packages.
param([Parameter(Mandatory=$true)][string]$Game,
      [Parameter(Mandatory=$true)][string]$Guard,
      [string]$LLVM=$env:CIV5_LLVM,[switch]$Managed=$true)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
. "$root\tests\LuaVM.ps1" -Game $Game
if(!$LLVM){$LLVM=Split-Path (Get-Command llvm-dlltool.exe -ErrorAction Stop).Source}
$work=Join-Path $root ('out\lifetime-'+[guid]::NewGuid().ToString('N'))
if($work -notmatch '^[A-Za-z]:\\[A-Za-z0-9 ._()\\-]+$'){throw 'Use an ASCII lab path'}
[void](New-Item -ItemType Directory -Path $work)
$code=[IO.File]::ReadAllText("$PSScriptRoot\Host.c")+[IO.File]::ReadAllText("$PSScriptRoot\Peer.h")
$code+=[IO.File]::ReadAllText("$root\src\ModuleRuntime.h")
$imports=[regex]::Matches($code,'\b(luaL?_\w+)\(') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique
Push-Location -LiteralPath $work
try{
    (@('LIBRARY lua51_Win32.dll','EXPORTS')+$imports) | Set-Content Lua.def -Encoding ASCII
    @('LIBRARY KERNEL32.dll','EXPORTS','GetModuleHandleW@4','GetModuleHandleExW@12','CreateFileW@28','ReadFile@20','CloseHandle@4',
      'LoadLibraryW@4','FreeLibrary@4','GetProcAddress@8','CreateEventW@16','CreateThread@24',
      'SetEvent@4','WaitForSingleObject@8','GetExitCodeThread@8') | Set-Content Win.def -Encoding ASCII
    @('LIBRARY bcrypt.dll','EXPORTS','BCryptOpenAlgorithmProvider@16','BCryptHash@28','BCryptCloseAlgorithmProvider@8') | Set-Content Hash.def -Encoding ASCII
    foreach($name in 'Lua','Win','Hash'){
        & "$LLVM\llvm-dlltool.exe" -m i386 -k -d "$name.def" -l "$name.lib"
        if($LASTEXITCODE){throw "Import library $name"}
    }
    foreach($id in 'TestAddon','HostGuard'){
        $hg=$id -eq 'HostGuard'
        $src=if($hg){"$Guard\out\package\Host Guard"}else{"$root\out\test-addon\lab\MODS\Test Addon (v 1)"}
        $dll="$work\Civ5$id.dll"
        $record=[IO.File]::ReadAllBytes("$src\C5ML.module")
        $split=$hg -and $Managed
        $original="$src\Civ5$id.dll"
        if($record.Length -ne 372 -or [BitConverter]::ToString($record,148,32).Replace('-','') -cne (Get-FileHash -LiteralPath $original).Hash){throw "$id manifest mismatch"}
        if($split){
            & "$Guard\tests\BuildManaged.ps1" -Loader $root -Work $work -LLVM $LLVM
            $opts=@('--target=i686-pc-windows-msvc','-std=c11','-O2','-ffreestanding','-Wall','-Wextra','-Werror','-I',$work,'-I',"$root\src",'-I',"$root\tests\TestAddon")
            & "$LLVM\clang.exe" @opts -c "$PSScriptRoot\Observer.c" -o Observer.o
            if($LASTEXITCODE){throw 'Compile observer'}
            & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro /out:Observer.dll Observer.o Lua.lib
            if($LASTEXITCODE){throw 'Link observer'}
            $probe="$work\Observer.dll"
            $hash=(Get-FileHash -LiteralPath $probe).Hash
            $values=[regex]::Matches($hash,'..') | ForEach-Object {'0x'+$_.Value}
            @('#define TEST_WIDE L"'+$probe.Replace('\','\\')+'"'
              '#define TEST_SIZE '+(Get-Item -LiteralPath $probe).Length
              '#define TEST_HASH {'+($values -join ',')+'}'
            ) | Set-Content ObserverFixture.h -Encoding ASCII
            & "$LLVM\clang.exe" @opts -c "$PSScriptRoot\ObserverHost.c" -o ObserverHost.o
            if($LASTEXITCODE){throw 'Compile observer controller'}
            & "$LLVM\clang.exe" @opts -I $PSScriptRoot -I "$Guard\src\native" -c "$Guard\tests\ProviderTest.c" -o ProviderTest.o
            if($LASTEXITCODE){throw 'Compile provider scenario'}
            $original="$work\Managed.bin"
            Copy-Item -LiteralPath $dll -Destination $original
        }else{Copy-Item -LiteralPath $original -Destination $dll}
        $digest=(Get-FileHash -LiteralPath $dll).Hash

        $session="$src\C5MLHostGuardSession.lua"
        if($hg -and [BitConverter]::ToString($record,180,32).Replace('-','') -cne (Get-FileHash -LiteralPath $session).Hash){throw 'Session mismatch'}
        $bytes=[regex]::Matches($digest,'..') | ForEach-Object {'0x'+$_.Value}
        @('#define TEST_WIDE L"'+$dll.Replace('\','\\')+'"'
          '#define TEST_SIZE '+(Get-Item -LiteralPath $dll).Length
          '#define TEST_HASH {'+($bytes -join ',')+'}'
          '#define TEST_OPEN "luaopen_Civ5'+$id+'"'
          '#define REQUIRE_IDLE '+[int]$hg
          if($hg){'#define GUARD_TEST'}
          if($split){'#define MANAGED'}
        ) | Set-Content Fixture.h -Encoding ASCII
        & "$LLVM\clang.exe" --target=i686-pc-windows-msvc -std=c11 -O2 -ffreestanding -Wall -Wextra -Werror -I $work -I "$root\src" -I "$root\tests\TestAddon" -I "$Guard\src\native" -c "$PSScriptRoot\Host.c" -o Host.o
        if($LASTEXITCODE){throw 'Compile lifetime test'}
        $adapter=@()
        if($split){$adapter=@('ObserverHost.o','Resident.o','ProviderTest.o')}
        $hostDll="$work\Lab$id.dll"
        & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro "/out:$hostDll" Host.o @adapter Win.lib Lua.lib Hash.lib
        if($LASTEXITCODE){throw 'Link lifetime test'}
        if($split){
            # Link-only compatibility check with the existing provider. Never
            # install or invoke this target, all requests use the lab source.
            $libs="$Guard\out\native"
            & "$LLVM\ld.lld.exe" -flavor link /dll /machine:x86 /nodefaultlib /dynamicbase /nxcompat /Brepro /entry:DllMain@12 /out:Contract.dll Host.o @adapter Gate.o Win.lib Lua.lib Hash.lib "$libs\Win.lib" "$libs\Lua.lib" "$libs\Hash.lib"
            if($LASTEXITCODE){throw 'Provider ABI mismatch'}
            $report=& "$LLVM\llvm-readobj.exe" --coff-imports Contract.dll
            if($LASTEXITCODE -or ($report -match 'Civ5HostGuard\.dll')){throw 'Static dependency on Host Guard'}
            'PASS linked with original Gate.o without a static Host Guard dependency'
        }
        $body=[IO.File]::ReadAllText("$PSScriptRoot\Exercise.lua").Replace('@HOST@',$hostDll).Replace('@SESSION@',$session)
        [PathVM]::Check("local guard,managed="+$hg.ToString().ToLowerInvariant()+","+$split.ToString().ToLowerInvariant()+[char]10+$body)
        if($hg){
            $encoded=node "$Guard\tests\Assemble.cjs" $root $Game
            if($LASTEXITCODE){throw 'Run the Host Guard scenario tests first'}
            $scenario=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded))
            $modeScripts=@('Lobby')
            if($split){$modeScripts+=@('Toggle','Install')}
            foreach($test in $modeScripts){
                $template=[IO.File]::ReadAllText("$PSScriptRoot\$test.lua")
                $template=$template.Replace('@MANAGED@',[IO.File]::ReadAllText("$PSScriptRoot\ManagedAction.lua"))
                $script=$template.Replace('@HOST@',$hostDll).Replace('@COPY@',$dll).Replace('@SCENARIO@',$scenario)
                foreach($mode in 'DX9','DX11','Tablet'){
                    $touch=($mode -eq 'Tablet').ToString().ToLowerInvariant()
                    $managedFlag=$split.ToString().ToLowerInvariant()
                    try{$result=[PathVM]::Check("local managed=$managedFlag local mode='$mode';local touch=$touch"+[char]10+$script)}
                    catch{
                        $msg=$_.Exception.Message
                        throw $msg.Substring([Math]::Max(0,$msg.Length-150))
                    }
                    if($result -notlike 'PASS *'){throw $result}
                    "$mode $result"
                }
            }
        }
        if($split){
            $bus=[IO.File]::ReadAllText("$PSScriptRoot\Bus.lua").Replace('@HOST@',$hostDll)
            try{[PathVM]::Check($bus)}
            catch{$msg=$_.Exception.Message;throw $msg.Substring([Math]::Max(0,$msg.Length-200))}
            & "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "$PSScriptRoot\Pin.ps1" -Game $Game -Lab $hostDll
            if($LASTEXITCODE){throw 'Pinned test failed'}
        }
        # Verify the actual Windows file lock independently of the lab's own report.
        $stream=[IO.File]::Open($dll,'Open','ReadWrite','None')
        try{$stream.SetLength(0)}finally{$stream.Dispose()}
        Copy-Item -LiteralPath $original -Destination $dll -Force
        if((Get-FileHash -LiteralPath $dll).Hash -cne $digest){throw "$id restore failed"}
        "PASS $id disposable file rewritten after unloading"
    }
    $together=[IO.File]::ReadAllText("$PSScriptRoot\Together.lua")
    [PathVM]::Check("local managed="+$Managed.ToString().ToLowerInvariant()+[char]10+$together.Replace('@GUARD@',"$work\LabHostGuard.dll").Replace('@ADDON@',"$work\LabTestAddon.dll"))
}finally{Pop-Location}
if((Split-Path $work) -ne "$root\out" -or (Split-Path $work -Leaf) -cnotmatch '^lifetime-[0-9a-f]{32}$' -or
   (Resolve-Path -LiteralPath $work).ProviderPath -ne $work){throw 'Unexpected lab path'}
foreach($folder in "$root\out",$work){
    if((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected lab link'}
}
$outputs=@('Civ5HostGuard.dll','Civ5TestAddon.dll','Fixture.h','Hash.def','Hash.lib','Host.o',
                 'LabHostGuard.dll','LabHostGuard.lib','LabTestAddon.dll','LabTestAddon.lib','Lua.def','Lua.lib','Win.def','Win.lib')
if($Managed){$outputs+=@('Gate.o','HostGuard.o','Managed.o','Filter.o','Aliases.o','Resident.o','Civ5HostGuard.lib','Managed.bin','Contract.dll','Contract.lib','Observer.o','Observer.dll','Observer.lib','ObserverFixture.h','ObserverHost.o','ProviderTest.o')}
foreach($file in $outputs){
    $item=Get-Item -LiteralPath (Join-Path $work $file)
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid test output'}
    Remove-Item -LiteralPath $item.FullName
}
[IO.Directory]::Delete($work,$false)
