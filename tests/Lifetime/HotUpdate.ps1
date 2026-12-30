# Windows PowerShell x86. Two different signed DLLs, one Lua state, no game process.
param([Parameter(Mandatory=$true)][string]$Game,[string]$LLVM=$env:CIV5_LLVM)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
. "$root\tests\LuaVM.ps1" -Game $Game
. "$root\src\Sign.ps1"
$lab=Join-Path $root ('out\reload-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($lab)
$worker=Join-Path $lab 'dummy.bin'
[IO.File]::WriteAllText($worker,'No worker runs in this test')
& "$root\src\Compile.ps1" -Worker $worker -LLVM $LLVM
$native="$lab\native"
Push-Location -LiteralPath $native
try{
 $flags=@('--target=i686-pc-windows-msvc','-std=c11','-O2','-ffreestanding','-Wall','-Wextra','-Werror')
 & "$LLVM\clang.exe" @flags -DCML_TEST -DCML_UPDATES -DCML_MANAGED -I $native -c "$root\src\Catalog.c" -o Reload.o
 if($LASTEXITCODE){throw 'Compile reload fixture'}
 & "$LLVM\ld.lld.exe" -flavor link /dll /machine:x86 /nodefaultlib /dynamicbase /nxcompat /noentry /out:Reload.dll Reload.o Win.lib Lua.lib Hash.lib Shell.lib
 if($LASTEXITCODE){throw 'Link reload fixture'}
 $module=[IO.File]::ReadAllText("$root\tests\TestAddon\TestAddon.c")
 $module=$module.Replace('lua_pushinteger(L, 1);','lua_pushinteger(L, REVISION);')
 $module=$module.Replace('static int calls;', 'static int calls; static int idle(VM *L){lua_pushinteger(L,1);return 1;}')
 $module=$module.Replace('lua_createtable(L, 0, 2);','lua_createtable(L,0,3); lua_pushstring(L,"C5MLCanToggle"); lua_pushcclosure(L,idle,0); lua_rawset(L,-3);')
 [IO.File]::WriteAllText("$native\Addon.c",$module)
 foreach($i in 1,2){
  $pkg=if($i -eq 1){"$native\MODS\Test Addon"}else{"$native\Next"}
  [void][IO.Directory]::CreateDirectory($pkg)
  & "$LLVM\clang.exe" @flags "-DREVISION=$i" -c Addon.c -o Addon.o
  if($LASTEXITCODE){throw 'Compile addon'}
  & "$LLVM\ld.lld.exe" -flavor link /dll /noentry /machine:x86 /nodefaultlib "/out:$pkg\Civ5TestAddon.dll" Addon.o Lua.lib
  if($LASTEXITCODE){throw 'Link addon'}
  Move-Item -LiteralPath "$pkg\Civ5TestAddon.lib" -Destination "$native\Addon$i.lib"
  Write-ModuleRecord -Path $pkg -Id TestAddon -Name 'Test Addon' -Version $i -Method TestAddonVersion -Expected $i -Managed
 }
 $action=[IO.File]::ReadAllText("$root\src\Action.lua").Replace('@LIB@',"[==[$native\Reload.dll]==]")
 $startup=[IO.File]::ReadAllText("$root\src\Startup.lua").Replace('@ID@','testaddon').Replace('@PANEL@','published=session;activateAgain=activateNew')
 $lua=@"
local key="@KEY@"
PopupPriority={}
Network={IsDedicatedServer=function() return false end}
ContextPtr={IsHotLoad=function()return false end}
Modding={GetActivatedMods=function()return {} end,GetLatestInstalledModVersion=function()return 1 end,
 DeactivateMods=function()end,OpenUserData=function()return {GetValue=function()end} end,
 ActivateSpecificMod=function()
$action
 end}
$startup
local slot=assert(published)
local e=assert(slot.items.TestAddon,slot.status)
assert(e.state=="ready" and e.reopen and e.stop,e.state)
local retired=e.module
assert(retired.TestAddonVersion()==1 and retired.Ping()==1)
assert(e.stop()==1 and retired.Ping()==nil)
assert(slot.update(11,0).items[1].version==1)
local api,stop=e.reopen()
assert(api.TestAddonVersion()==1 and api.Ping()==1 and e.stop()==-3 and stop()==1)
local function replace(file)
 local path=[==[$native\MODS\Test Addon\]==]..file
 local f=assert(io.open([==[$native\Next\]==]..file,"rb"))
 local dest=assert(io.open(path,"wb"))
 assert(dest:write(f:read("*a")))
 f:close(); dest:close()
end
replace("Civ5TestAddon.dll")
local invalid,why=e.reopen()
assert(not invalid and why=="integrity",why)
replace("C5ML.module")
local m=slot.update(11,0).items[1]
assert(m.version==2 and not m.problem)
assert(activateAgain(slot,{TestAddon=m})=="done")
local next=slot.items.TestAddon
assert(next.state=="ready" and next.module.TestAddonVersion()==2,next.state)
assert(retired.Ping()==nil and api.Ping()==nil and next.module.Ping()==1)
assert(next.stop()==1)
local active=false
Modding.GetActivatedMods=function()return active and {{ID="testaddon",Version=1}} or {} end
local helper=Modding.ActivateSpecificMod
Modding.ActivateSpecificMod=function(...)active=true;helper(...)end
Modding.DeactivateMods=function()error("simulated cleanup failure")end
local untouched={state="ready",stop=function()error("unrelated")end}
slot.items.Other=untouched
assert(activateAgain(slot,{TestAddon=m})=="cleanup")
local failed=slot.items.TestAddon
assert(failed.state=="cleanup" and failed.locked and not failed.stop and not failed.module)
assert(slot.items.Other==untouched and untouched.state=="ready")
collectgarbage("collect")
local retry,close=slot.update(15,m.target).reopen()
assert(retry and retry.TestAddonVersion()==2 and close()==1)
return "PASS managed DLL v1, close, reopen, reject unverified replacement, activate DLL v2, reject stale calls, rollback cleanup failure"
"@
 try{[PathVM]::Check($lua)}catch{$msg=$_.Exception.Message;throw $msg.Substring([Math]::Max(0,$msg.Length-260))}
}finally{Pop-Location}
