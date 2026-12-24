local file=assert(io.open([==[@DIR@\InGame.lua]==],"rb"))
local source=file:read("*a")
file:close()
assert(loadstring(source))
local code=assert(source:match("%-%- C5ML InGame\n.*"))
local key=assert(code:match('local key="([^"]+)"'))
local registry=assert(code:match('slot.registry~="([^"]+)"'))
local slot={owner=key,registry=registry,status="done",order={},items={}}
local function signal()
    local callbacks={}
    return {Add=function(f)callbacks[f]=true end,Remove=function(f)callbacks[f]=nil end,
        fire=function()for f in pairs(callbacks) do f() end end,
        empty=function()return not next(callbacks) end}
end
local events={ActivePlayerTurnStart=signal(),SequenceGameInitComplete=signal(),MultiplayerGameHostMigration=signal()}
local channel=key.."_attach"
local priority={[key]=slot}
local multi,loads,starts,turns,stops,moves=false,0,0,0,0,0
for _,id in ipairs({"Off","Old","Broken","Good"}) do
    slot.order[#slot.order+1]={id=id}
    slot.items[id]={enabled=id~="Off",InGame=id~="Old",base="base/",state="ready"}
end
local function run()
    local ctx={}
    function ctx:SetShutdown(f) self.close=f end
    function ctx:LoadNewContext(path)
        loads=loads+1
        local link=priority[channel]
        assert(link.kind=="InGame")
        if path=="base/C5MLBrokenInGame" then link.events={turn=function()error("fixture")end}
        else
            assert(path=="base/C5MLGoodInGame")
            link.events={loaded=function() starts=starts+1 end,turn=function() turns=turns+1 end,
                unload=function() stops=stops+1 end,hostChanged=function()moves=moves+1 end}
        end
        return {}
    end
    local env={Events=events,PopupPriority=priority,ContextPtr=ctx,print=function()end,
        Game={IsNetworkMultiPlayer=function()return multi end}}
    setfenv(assert(loadstring(code)),setmetatable(env,{__index=_G}))()
    return ctx.close
end
assert(not run() and events.ActivePlayerTurnStart.empty())
multi=true
local first=run()
events.SequenceGameInitComplete.fire()
events.SequenceGameInitComplete.fire()
events.ActivePlayerTurnStart.fire()
assert(starts==1 and turns==1 and loads==2 and priority[channel]==nil)
local nextClose=run()
events.ActivePlayerTurnStart.fire()
first()
events.MultiplayerGameHostMigration.fire()
assert(turns==2 and moves==1 and starts==2)
nextClose()
nextClose()
assert(stops==2 and events.ActivePlayerTurnStart.empty() and not slot.world)
return "PASS InGame load, isolation, migration, world replacement and teardown"
