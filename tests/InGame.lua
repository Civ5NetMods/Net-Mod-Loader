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
local cityCalls,refreshes=0,0
local controls={}
local function cityBefore(id,c,state)
    assert(id==22 and c==controls and not state.visited)
    state.visited=true
    cityCalls=cityCalls+1
end
local function cityAfter(id,c,state,show)
    assert(id==22 and c==controls and state.visited and type(show)=="function")
    refreshes=refreshes+1
end
local multi,loads,starts,turns,stops,moves=false,0,0,0,0,0
local list=assert(io.open([==[@DIR@\MPList.lua]==],"rb"))
local rowsCode=list:read("*a")
list:close()
assert(loadstring(rowsCode))
local function makeRows(rows)
    local ctx={SetShutdown=function(self,f)self.close=f end}
    local env={ContextPtr=ctx,g_PlayerEntries=rows,Game={IsNetworkMultiPlayer=function()return true end},PopupPriority=priority}
    setfenv(assert(loadstring(assert(rowsCode:match("%-%- C5ML player rows.*")))),setmetatable(env,{__index=_G}))()
    return ctx.close
end
for _,id in ipairs({"Off","Old","Broken","Good"}) do
    slot.order[#slot.order+1]={id=id}
    slot.items[id]={enabled=id~="Off",InGame=id~="Old",base="base/",state="ready"}
end
slot.items.Old.Session=true
slot.order[#slot.order+1]={id="Dual"}
slot.items.Dual={enabled=true,Session=true,base="base/",state="ready",module={C5MLSessionInGame=1}}
local dual=0
local messages={}
local function run()
    local ctx={}
    function ctx:SetShutdown(f) self.close=f end
    function ctx:LoadNewContext(path)
        loads=loads+1
        local link=priority[channel]
        assert(link.kind=="InGame")
        if path=="base/C5MLDualSession" then
            assert(link.playerRows()[2].HostBox)
            link.events={}
            dual=dual+1
        elseif path=="base/C5MLBrokenInGame" then link.events={turn=function()error("fixture")end,
            cityStateRefreshing=function()error("broken observer")end}
        else
            assert(path=="base/C5MLGoodInGame")
            link.events={cityStateRefreshing=cityBefore,cityStateRefreshed=cityAfter,
                loaded=function() starts=starts+1 end,turn=function() turns=turns+1 end,
                unload=function() stops=stops+1 end,hostChanged=function()moves=moves+1 end}
        end
        return {}
    end
    local env={Events=events,PopupPriority=priority,ContextPtr=ctx,print=function(s)messages[#messages+1]=s end,
        Game={IsNetworkMultiPlayer=function()return multi end}}
    setfenv(assert(loadstring(code)),setmetatable(env,{__index=_G}))()
    return ctx.close
end
assert(not run() and events.ActivePlayerTurnStart.empty())
multi=true
local release=makeRows({[2]={HostBox={}}})
local first=run()
local previous=slot.world
previous.cityStateRefresh(false,22,controls,{})
assert(cityCalls==0)
assert(#messages==0, "InGame startup should be silent")
events.SequenceGameInitComplete.fire()
events.SequenceGameInitComplete.fire()
events.ActivePlayerTurnStart.fire()
assert(table.concat(messages,"\n"):find("C5ML Broken turn failed",1,true), "missing callback error")
assert(starts==1 and turns==1 and loads==3 and dual==1 and priority[channel]==nil)
local popup=assert(io.open([==[@DIR@\CityStateDiploPopup.lua]==],"rb"))
local script=popup:read("*a")
popup:close()
assert(loadstring(script))
local redraw,hidden,change,stock=nil,false,false,0
local env={PopupPriority=priority,Game={IsNetworkMultiPlayer=function()return multi end},
    ContextPtr={IsHidden=function()return hidden end},Controls=controls,g_iMinorCivID=22,m_PopupInfo={},
    Events={SerialEventGameDataDirty={Add=function(f)redraw=f end}},OnGiveButtonClicked=function()end}
env.OnGameDataDirty=function() stock=stock+1;if change then env.m_PopupInfo={} end end
local bridge=assert(script:match("(%-%- Both notifications.-Events%.SerialEventGameDataDirty%.Add%(cmlCityStateRefresh%)%s*end)"))
setfenv(assert(loadstring(bridge)),setmetatable(env,{__index=_G}))()
redraw()
assert(cityCalls==1 and stock==1 and refreshes==1)
hidden=true;redraw();hidden=false
change=true;redraw();change=false
assert(cityCalls==2 and stock==2 and refreshes==1)
slot.items.Good.enabled=false;redraw();slot.items.Good.enabled=true
multi=false;redraw();multi=true
assert(cityCalls==2 and stock==4 and refreshes==1)
local last=makeRows({[2]={HostBox={}}})
release()
local nextClose=run()
previous.cityStateRefresh(false,22,controls,{})
assert(cityCalls==2)
events.ActivePlayerTurnStart.fire()
first()
events.MultiplayerGameHostMigration.fire()
assert(turns==2 and moves==1 and starts==2)
nextClose()
last()
assert(dual==2 and not slot.playerRows)
nextClose()
assert(stops==2 and events.ActivePlayerTurnStart.empty() and not slot.world)
redraw()
assert(stock==5 and cityCalls==2)
return "PASS InGame load, isolation, migration, world replacement and teardown"
