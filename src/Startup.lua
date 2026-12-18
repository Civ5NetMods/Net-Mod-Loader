-- This prefix runs during initial MainMenu construction, before the legal popup.
-- Only this namespaced slot is shared between Civ V's Lua contexts.
do
local key, helper, registry = "@KEY@", "@ID@", "@REGISTRY@"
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
    slot.waiting = true
    local ok = pcall(Modding.ActivateSpecificMod, helper, 1)
    slot.waiting = false
    local after = active()
    if after == "ours" then
        if not pcall(Modding.DeactivateMods) or active() ~= "empty" then return "cleanup" end
    elseif after ~= "empty" then return "busy" end
    if not ok or not slot.ran or PopupPriority[key] ~= slot then return "handoff" end
    return slot.issue or "done"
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
        local spec={id=id,name=name,version=version,default=default,target=target}
        local ok,on=pcall(preference,dbOK and db or nil,spec)
        local entry={enabled=ok and on or false,locked=problem~=nil or not ok,
                     state=problem or (not ok and "storage" or (on and "pending" or "off"))}
        catalog[#catalog+1]=spec
        slot.items[id]=entry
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
            entry.module,entry.state = nil,state
        elseif entry.state == "pending" then entry.state = "handoff" end
        log(spec.id.."="..entry.state.." version="..tostring(spec.version))
    end
    return slot,state
end
local success,session,status = pcall(start)
if not success then session,status = nil,"error" end
log("startup="..tostring(status))
@PANEL@
end
