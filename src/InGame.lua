-- The stock InGame context owns these subscriptions for one loaded world.
-- No per-frame work. UI callbacks from another world must become inert.
local function cmlWatchGame()
    if not Game.IsNetworkMultiPlayer() then return end
    local key="@KEY@"
    local slot=PopupPriority and PopupPriority[key]
    if type(slot)~="table" or slot.owner~=key or slot.registry~="@REGISTRY@" or slot.status~="done" then
        print("C5ML InGame registry unavailable")
        return
    end
    local token={}
    slot.world=token
    local attached,closed=false,false
    function token.cityStateRefresh(after,...)
        if attached and not closed and slot.world==token and PopupPriority[key]==slot then
            cmlDispatch(after and "cityStateRefreshed" or "cityStateRefreshing",...)
        end
    end
    local subscriptions={}
    local function dispatch(event)
        if closed or slot.world~=token or PopupPriority[key]~=slot then return end
        if not attached then
            attached=true
            cmlDispatch("loaded")
        end
        if event~="loaded" then cmlDispatch(event) end
    end
    local function listen(signal,event)
        if not signal then return end
        local function callback()
            local ok,err=pcall(dispatch,event)
            if not ok then print("C5ML InGame "..event.." failed: "..tostring(err)) end
        end
        signal.Add(callback)
        subscriptions[#subscriptions+1]={signal,callback}
    end
    ContextPtr:SetShutdown(function()
        if closed then return end
        closed=true
        for _,s in ipairs(subscriptions) do
            pcall(function() s[1].Remove(s[2]) end)
        end
        if attached then pcall(cmlDispatch,"unload") end
        if slot.world==token then slot.world=nil end
    end)
    listen(Events.ActivePlayerTurnStart,"turn")
    listen(Events.SequenceGameInitComplete,"loaded")
    listen(Events.MultiplayerGameHostMigration,"hostChanged")
end
local ok,why=pcall(cmlWatchGame)
if not ok then print("C5ML InGame failed: "..tostring(why)) end
