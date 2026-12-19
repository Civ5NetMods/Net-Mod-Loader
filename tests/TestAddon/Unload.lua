-- Run twice in disposable VMs in one 32-bit test process. No game process involved.
local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_TestAddonLab"))()
local dll=[==[@COPY@]==]
assert(lab.present()==0,"DLL unexpectedly present before test")
if baseline then
    do
        local open=assert(package.loadlib(dll,"luaopen_Civ5TestAddon"))
        local entry={enabled=true,module=open()}
        assert(entry.module.Ping()==1 and lab.present()==1)
        entry.enabled,entry.module=false,nil
    end
    package.loaded.Civ5TestAddon=nil
    for i=1,3 do collectgarbage("collect") end
    assert(lab.present()==1,"recheck baseline: Lua released the DLL")
    local again=assert(package.loadlib(dll,"luaopen_Civ5TestAddon"))()
    assert(again.Ping()==2,"original native state was lost")
    return "PASS shared VM retains DLL and counter after clearing references and GC"
end

-- Keep the menu, previous lobby callbacks and other Lua state alive throughout.
local key="__Civ5ModLoader_12b7b28e_4384_4337_bdca_855387c8b75e_attach"
local attached=assert(loadfile([==[@LOBBY@]==]))
local function noop() end
local function control()
    return {SetHide=function(c,v)c.hidden=v end,SetText=function(c,v)c.text=v end,
            RegisterCallback=function(c,_,f)c.click=f end}
end
Mouse={eLClick=1}
Locale={GetCurrentLanguage=function()return {Type="en_US"} end}
Matchmaking={IsHost=function()return true end}
PreGame={IsInternetGame=function()return true end}
local stack={CalculateSize=noop,ReprocessAnchoring=noop}
local old={}
local function readCopy()
    local f=assert(io.open(dll,"rb"))
    local bytes=f:read("*a")
    f:close()
    return bytes
end
-- Another owner of the same DLL keeps the image resident. Stopping a wrapper
-- must retire it, even when Windows cannot release the file yet.
local first=assert(lab.start())
local second=assert(lab.start())
assert(first.Ping()==1 and second.Ping()==2)
first.Stop()
assert(first.Ping()==nil and lab.present()==1 and second.Ping()==3)
second.Stop()
assert(lab.present()==0)

local bytes=readCopy()
for i=1,25 do
    local api=assert(lab.start(),"private VM did not load Test Addon")
    assert(lab.present()==1 and api.TestAddonVersion()==1)
    local button=control()
    local ui={TestAddonClose=control(),TestAddonMessage=control(),TestAddonResult=control()}
    local request={kind="Lobby",entry={enabled=true,state="ready",module=api}}
    local context={Controls=ui,PopupPriority={[key]=request},ContextPtr={
        BuildInstanceForControl=function(_,_,items)items.TestAddonButton=button end
    },print=function(line)ui.last=line end}
    setfenv(attached,setmetatable(context,{__index=_G}))()
    request.events.refresh(stack)
    for _,previous in ipairs(old) do
        previous.click()
        assert(previous.ping()==nil,"a retired function reached a new instance")
    end
    button.click()
    assert(ui.last=="C5ML TestAddon ping=1" and ui.TestAddonResult.text=="Test Addon is working")
    request.events.leave()
    request.entry.enabled,request.entry.state,request.entry.module=false,"off",nil
    old[i]={click=button.click,ping=api.Ping}
    api.Stop()
    api.Stop()
    assert(lab.present()==0 and api.Ping()==nil and api.TestAddonVersion()==nil)
    button.click()
    assert(button.hidden and ui.TestAddonMessage.hidden)
    if i==1 then
        -- Only this test's newly created, disposable file is removed.
        assert(dll:match("\\unload%-%x+\\Civ5TestAddon%.dll$"))
        assert(os.remove(dll))
        assert(not io.open(dll,"rb") and not lab.start())
        local f=assert(io.open(dll,"wb"))
        assert(f:write(bytes))
        assert(f:close())
        assert(readCopy()==bytes)
    end
end
-- Explicit stop is the normal path. Dropping the last handle also releases the private VM.
do
    local api=assert(lab.start())
    assert(api.Ping()==1)
end
collectgarbage("collect")
collectgarbage("collect")
assert(lab.present()==0)
return "PASS two owners, 25 private VM cycles, lobby ping, stale callbacks, delete and restore, failed start, finalizer"
