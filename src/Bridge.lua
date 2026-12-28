-- Screen-local contexts. Only a synchronous handoff is shared with the child.
local cmlChildren={}
local function cmlLoad(entry,kind,moduleId)
    local cached=cmlChildren[entry]
    if cached~=nil then return cached end
    local channel="@KEY@_attach"
    if PopupPriority[channel]~=nil then return end
    -- Keep context names unique across game assets and modules.
    local stem="C5ML"..moduleId..(kind=="InGame" and entry.Session and "Session" or kind)
    local request={kind=kind,entry=entry,stage="load",launchScope=kind=="Lobby"}
    if kind=="InGame" then
        local slot=PopupPriority["@KEY@"]
        request.playerRows=function() return slot.playerRows end
    end
    PopupPriority[channel]=request
    local ok,child=pcall(function()
        return ContextPtr:LoadNewContext(entry.base..stem)
    end)
    if PopupPriority[channel]==request then PopupPriority[channel]=nil end
    local events=request.events
    if not ok or not child or type(events)~="table" or (kind=="Lobby" and type(events.refresh)~="function") then
        cmlChildren[entry]=false
        local hidden=false
        if ok and child then hidden=pcall(function() child:SetHide(true) end) end
        local reason=request.problem or (not ok and tostring(child)) or "missing callbacks"
        print("C5ML "..stem.." failed stage="..tostring(request.stage).." hidden="..tostring(hidden).." "..reason)
        return
    end
    local item={context=child,events=events}
    cmlChildren[entry]=item
    print("C5ML "..kind.." attached "..stem)
    return item
end

local function cmlDispatch(event,...)
    local key="@KEY@"
    local slot=type(PopupPriority)=="table" and PopupPriority[key]
    if type(slot)~="table" or slot.owner~=key or slot.registry~="@REGISTRY@" or slot.status~="done" then return false end
    local kind="@KIND@"
    local handled=false
    for _,spec in ipairs(slot.order) do
        local entry=slot.items[spec.id]
        -- A managed Session pair can opt into a second, independent UI context.
        -- Always load the signed Session files, never an unsigned sibling.
        local shared=kind=="InGame" and entry and entry.Session and type(entry.module)=="table"
            and entry.module.C5MLSessionInGame==1
        -- A saved preference is not a successful activation. Only a verified
        -- legacy lobby may display its own DLL/network diagnostic UI.
        local diagnostic=kind=="Lobby" and entry and not entry.reopen and not entry.locked
            and (entry.state=="dll" or entry.state=="network")
        if entry and entry.enabled and (entry[kind] or shared) and entry.base and (entry.state=="ready" or diagnostic) then
            local item=cmlChildren[entry]
            if item==nil and (kind=="Session" or (kind=="InGame" and event=="loaded") or
                (kind=="Lobby" and event=="refresh" and Matchmaking.IsHost() and PreGame.IsInternetGame())) then
                item=cmlLoad(entry,kind,spec.id)
            end
            local f=item and item.events[event]
            if f then
                local ok,v=pcall(f,...)
                if not ok then
                    if not item.reported then print("C5ML "..spec.id.." "..event.." failed: "..tostring(v)) end
                    item.reported=true
                    if event=="beforeLaunch" then handled=true end
                elseif v==true then handled=true end
            end
        end
    end
    return handled
end

-- A launch is synchronous in the front end. Keep cleanup callbacks independent
-- of the lobby context, which may be hidden or reset during the stock call.
local cmlLaunching=false
local function cmlLaunch()
    if cmlLaunching then return end
    if not PreGame.IsInternetGame() or not Matchmaking.IsHost()
        or PreGame.GameStarted() or PreGame.GetLoadFileName()~="" then
        return Matchmaking.LaunchMultiplayerGame()
    end
    cmlLaunching=true
    local cleanup={}
    local function defer(f)
        assert(type(f)=="function")
        cleanup[#cleanup+1]=f
    end
    local ok,blocked=pcall(cmlDispatch,"beforeLaunch",defer)
    local launched,result=false,nil
    if ok and not blocked then
        launched,result=pcall(Matchmaking.LaunchMultiplayerGame)
    end
    for i=#cleanup,1,-1 do
        local done,err=pcall(cleanup[i],launched)
        if not done then print("C5ML launch cleanup failed "..tostring(err)) end
    end
    cmlLaunching=false
    if not launched then
        if not ok or not blocked then print("C5ML launch failed "..tostring(result or blocked)) end
        if Matchmaking.IsHost() and not PreGame.GameStarted() and PreGame.IsReady(Matchmaking.GetLocalID()) then
            PreGame.SetReady(Matchmaking.GetLocalID(),false)
            Network.BroadcastPlayerInfo()
        end
        return
    end
    return result
end
