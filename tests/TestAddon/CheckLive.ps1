# Isolated check of the actual test package, from the MODS directory.
param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\LuaVM.ps1" -Game $Game
$dir=Join-Path ([Environment]::GetFolderPath('MyDocuments')) "My Games\Sid Meier's Civilization 5\MODS\Test Addon Lab (v 1)"
$catalog="$Game\Assets\DLC\NetModLoader\C5MLCatalog.dll"
$script=@"
local list=assert(package.loadlib([==[@CATALOG@]==],"luaopen_C5MLCatalog"))()
assert(list.ok==1 and list.rejected==0)
local found={}
for _,m in ipairs(list.items) do
    assert(not found[m.id] and not m.problem)
    found[m.id]=m
end
local m=assert(found.TestAddonLab)
assert(found.HostGuard and not found.TestAddon and m.base==[==[@DIR@\]==] and m.Lobby~=0)
local lab=assert(package.loadlib(m.base.."Civ5TestAddonLab.dll","luaopen_Civ5TestAddonLab"))()
assert(lab.present()==0)
local function control()
    return {SetHide=function(c,x)c.hide=x end,IsHidden=function(c)return c.hide end,
        SetDisabled=function(c,x)c.disabled=x end,SetText=function(c,x)c.text=x end,
        RegisterCallback=function(c,_,f)c.click=f end}
end
local function noop() end
local stack={CalculateSize=noop,ReprocessAnchoring=noop}
local entry={module=lab,enabled=true,state="ready"}
local request={entry=entry,kind="Lobby"}
PopupPriority={__Civ5ModLoader_12b7b28e_4384_4337_bdca_855387c8b75e_attach=request}
Controls={}
local file=assert(io.open(m.base.."C5MLTestAddonLabLobby.xml","rb"))
for name in file:read("*a"):gmatch('ID="(Lab%w+)"') do Controls[name]=control() end
file:close()
ContextPtr={BuildInstanceForControl=function(_,name,items)
    assert(name=="LabAction")
    items.LabButton=Controls.LabButton
end}
Mouse={eLClick=1}
Locale={GetCurrentLanguage=function()return {Type="ru_RU"}end}
Matchmaking={IsHost=function()return true end}
PreGame={IsInternetGame=function()return true end}
assert(loadfile(m.base.."C5MLTestAddonLabLobby.lua"))()
request.events.refresh(stack)
local c=Controls
c.LabButton.click()
assert(lab.present()==1 and not c.LabMessage.hide and c.LabResult.text:match("1$"))
c.LabPing.click()
assert(c.LabResult.text:match("2$"))
local old=lab.current.Ping
c.LabPower.click()
assert(lab.present()==0 and c.LabPing.disabled and old()==nil)
c.LabPower.click()
assert(lab.present()==1 and c.LabResult.text:match("1$") and old()==nil)
c.LabClose.click()
assert(c.LabMessage.hide)
request.events.leave()
assert(c.LabButton.hide)
return "PASS signed MODS controller, load, ping, unload, reload, stale function, exit while active"
"@
[PathVM]::Check($script.Replace('@CATALOG@',$catalog).Replace('@DIR@',$dir))
