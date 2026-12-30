-- This prefix runs during initial MainMenu construction, before the legal popup.
-- Only this namespaced slot is shared between Civ V's Lua contexts.
do
local key, helper, registry = "@KEY@", "@ID@", "@REGISTRY@"
-- Action can call back while Civ V is rebuilding the menu environment.
local pcall,type = pcall,type
local catalog = {}
local function log(s) print("C5ML "..s) end
local function active()
    local mods = Modding.GetActivatedMods()
    if type(mods) ~= "table" then return "unknown" end
    local result = "empty"
    for _,m in pairs(mods) do
        if type(m) ~= "table" or tostring(m.ID or m.ModID or ""):lower():gsub("[{}]","") ~= helper
            or tonumber(m.Version or m.ModVersion or 1) ~= 1 then return "other" end
        result = "ours"
    end
    return result
end
local function settings()
    return Modding.OpenUserData("Civ5ModLoader", 1)
end
local function preference(db, spec)
    local v = db.GetValue("Enabled_"..spec.id)
    if v == nil or v == "" then return spec.default end
    if tostring(v) == "1" then return true end
    if tostring(v) == "0" then return false end
    error("invalid preference")
end
-- A loader-owned controller rechecks the verified image on every open.
-- Only native modules with an explicit close handle can use this path.
local function openManaged(e)
    local ok,api,stop,other,groups=pcall(e.reopen)
    e.hookOwner,e.blocked,e.retryLater=nil,nil,nil
    if not ok or type(api)~="table" or type(stop)~="function" then
        local errors={network=true,integrity=true,api=true,busy=true,incompatible=true,hookConflict=true,hookInvalid=true}
        e.state=ok and errors[stop] and stop or "dll"
        if e.state=="hookConflict" then
            e.hookOwner=other
            e.blocked=groups or {{owner=other}}
            log("hook conflict "..tostring(e.id).." / "..tostring(other))
        end
        return false
    end
    local ready,actual=true,e.expected
    if e.method and e.method~="" then ready,actual=pcall(api[e.method]) end
    if not ready or actual~=e.expected then
        local closed,code=pcall(stop)
        if not closed or code~=1 then e.stop=stop end
        e.state="network"
        return false
    end
    if type(other)=="table" then e.blocked=other end
    e.module,e.stop,e.state,e.enabled,e.next,e.cold=api,stop,"ready",true,nil,nil
    return true
end
-- An activation can fail after the helper opened a managed DLL. Keep its
-- generation-specific stop handle until outstanding calls have drained.
local function rollbackActivation(e,reason)
    e.module,e.locked,e.state=nil,true,reason
    if not e.stop then return end
    local ok,code=pcall(e.stop)
    if ok and code==1 then
        e.stop,e.rollback=nil,nil
    elseif ok and (code==0 or code==-2 or code==-1) then
        e.rollback,e.state=reason,"stopping"
    else
        e.state="error"
    end
end
-- The shared Action.lua stays identical across game installations. The current
-- catalog supplies a short-lived controller for its own verified target only.
local function prepareController(slot,e,spec)
    if e.locked or not spec.target or type(slot.update)~="function" then return end
    local ok,info=pcall(slot.update,15,spec.target)
    if not ok or type(info)~="table" or info.version~=spec.version then return end
    e.InGame=info.InGame==32
    if info.scripts==1 then e.scripts=true;return end
    if type(info.reopen)~="function" then return end
    e.base,e.Session,e.Lobby=info.base,info.Session~=0,info.Lobby~=0
    e.reopen,e.method,e.expected=info.reopen,info.method,info.expected
    if e.enabled then openManaged(e) end
end
local function activate(slot)
    if active() ~= "empty" then return "busy" end
    local function version()
        return tonumber((Modding.GetLatestInstalledModVersion(helper))) or 0
    end
    local v = version()
    if v < 1 and type(Modding.DiscoverMods) == "function" then
        Modding.DiscoverMods()
        v = version()
    end
    if v < 1 then return "missing" end
    if v ~= 1 then return "version" end
    if active() ~= "empty" then return "busy" end
    if type(Modding.DeactivateMods) ~= "function" or type(Modding.ActivateSpecificMod) ~= "function" then
        return "unsupported"
    end
    -- A rebuilt MainMenu shares the slot but the previous Lua globals are gone.
    -- Expose only this activation callback, and release it before cleanup.
    slot.prepared=nil
    slot.openManaged=openManaged
    slot.waiting = true
    local ok = pcall(Modding.ActivateSpecificMod, helper, 1)
    slot.waiting = false
    slot.openManaged=nil
    local after = active()
    if after == "ours" then
        if not pcall(Modding.DeactivateMods) or active() ~= "empty" then return "cleanup" end
    elseif after ~= "empty" then return "busy" end
    if not ok or not slot.ran or PopupPriority[key] ~= slot then return "handoff" end
    -- Reaching prepare proves the catalogue was already read successfully.
    if slot.issue=="catalog" and slot.prepared then return "handoff" end
    return slot.issue or "done"
end
-- Each activation uses a fresh verified scan in the helper. Only selected, unloaded
-- modules of the displayed revision can enter init. Never touch the live entries.
local function activateNew(slot,wanted)
    if slot.activating or slot.status~="done" then return "busy" end
    local staged={}
    local update,issue=slot.update,slot.issue
    slot.activating,slot.ran=true,false
    slot.prepare=function(id,name,version,default,problem,target)
        slot.prepared=true
        local spec=wanted[id]
        if not spec or staged[id] or spec.version~=version or spec.target~=target or problem then
            return {enabled=false}
        end
        local item={id=id,enabled=true,state="pending"}
        staged[id]=item
        prepareController(slot,item,spec)
        return item
    end
    local ok,result=pcall(activate,slot)
    slot.prepare,slot.waiting,slot.activating,slot.ran=nil,false,false,true
    slot.update,slot.issue=update,issue
    if not ok then result="error" end
    for id in pairs(wanted) do
        local item=staged[id]
        if item then
            if result~="done" or item.state=="pending" then
                rollbackActivation(item,result=="done" and "handoff" or result)
            end
            slot.items[id]=item
            log("activation "..id.."="..item.state)
        elseif result=="done" then
            log("activation skipped "..id.." (changed or unavailable)")
        end
    end
    return result
end
local function start()
    if type(PopupPriority) ~= "table" then return nil, "unsupported" end
    local previous = PopupPriority[key]
    if previous ~= nil then
        if type(previous) == "table" and previous.owner == key and previous.registry == registry then
            catalog = previous.order or {}
            return previous, previous.status
        end
        return nil, "conflict"
    end
    if ContextPtr:IsHotLoad() or Network.IsDedicatedServer() then return nil, "skipped" end
    local slot = {owner=key, registry=registry, items={}, order=catalog, status="starting"}
    PopupPriority[key] = slot
    if PopupPriority[key] ~= slot then return nil, "conflict" end
    local dbOK,db = pcall(settings)
    -- Only pass display data to the UI. Native paths come from the verified catalogue.
    slot.prepare = function(id,name,version,default,problem,target)
        slot.prepared=true
        local spec={id=id,name=name,version=version,default=default,target=target}
        local ok,on=pcall(preference,dbOK and db or nil,spec)
        local entry={id=id,enabled=ok and on or false,locked=problem~=nil or not ok,
                     state=problem or (not ok and "storage" or (on and "pending" or "off"))}
        catalog[#catalog+1]=spec
        slot.items[id]=entry
        prepareController(slot,entry,spec)
        return entry
    end
    local ok,result = pcall(activate,slot)
    slot.prepare = nil
    local state = ok and result or "error"
    slot.waiting = false
    slot.status = state
    for _,spec in ipairs(catalog) do
        local entry = slot.items[spec.id]
        if entry.enabled and state ~= "done" then
            rollbackActivation(entry,state)
        elseif entry.state == "pending" then entry.state = "handoff"
        elseif entry.state=="off" and not entry.reopen and state=="done" and type(slot.update)=="function" then
            -- Disabled at launch: nothing has been initialized, so it is safe to
            -- offer the same verified first activation as a newly installed mod.
            entry.cold=true
        end
        log(spec.id.."="..entry.state.." version="..tostring(spec.version))
    end
    return slot,state
end
local success,session,status = pcall(start)
if not success then session,status = nil,"error" end
log("startup="..tostring(status))
@PANEL@
end
