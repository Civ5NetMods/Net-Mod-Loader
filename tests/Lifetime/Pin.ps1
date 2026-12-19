param([Parameter(Mandatory=$true)][string]$Game,[Parameter(Mandatory=$true)][string]$Lab)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\LuaVM.ps1" -Game $Game
$body=[IO.File]::ReadAllText("$PSScriptRoot\Pin.lua").Replace('@HOST@',$Lab)
foreach($round in 1,2){
    [PathVM]::Check($body)
    $process=Get-Process -Id $PID
    $hostImage=@($process.Modules | Where-Object {$_.FileName -eq $Lab})
    $client=@($process.Modules | Where-Object {$_.ModuleName -eq 'Civ5HostGuard.dll'})
    if($hostImage.Count -ne 1 -or $client.Count){throw 'Incorrect resident image'}
    if($round -eq 1){$address=$hostImage[0].BaseAddress}
    if($hostImage[0].BaseAddress -ne $address){throw 'Test host moved'}
    "PASS VM $round closed, listener remains at $address, Host Guard absent"
}
$lost=@"
local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
assert(lab.pinTestHost()==1)
local api=assert(lab.start())
local t=api.HostGuardBegin()
for i=0,1023 do assert(api.HostGuardSlot(i+1,i,t)==i) end
assert(lab.attempt(1,1)==1)
if slow then assert(lab.beginSlowPeer(1)==1) end
return "PASS closing parent with active lobby"
"@
$recover=@"
local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
assert(lab.pinTestHost()==1 and lab.attempt(1,1)==0)
if slow then
    assert(lab.present()==1 and not lab.start())
    assert(lab.finishSlowPeer()==0)
else
    assert(lab.present()==0)
end
local api,stop=lab.start()
assert(api and api.C5MLCanToggle()==1 and lab.attempt(1,1)==0)
assert(stop()==1 and lab.present()==0)
return "PASS new VM clean after abandoned lobby"
"@
foreach($slow in 'false','true'){
    $setting="local slow=$slow"+[char]10
    [PathVM]::Check($setting+$lost.Replace('@HOST@',$Lab))
    [PathVM]::Check($setting+$recover.Replace('@HOST@',$Lab))
}
