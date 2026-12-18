-- ExecuteScript for the single loader helper. Never execute a manifest as Lua.
local key,registry="@KEY@","@REGISTRY@"
local slot=type(PopupPriority)=="table" and PopupPriority[key]
if type(slot)~="table" or slot.owner~=key or slot.registry~=registry or
   slot.waiting~=true or slot.ran or type(slot.prepare)~="function" then return end
slot.ran=true
slot.issue="catalog"
if type(package)~="table" or type(package.loadlib)~="function" then return end
local scan=package.loadlib(@LIB@,"luaopen_C5MLCatalog")
if type(scan)~="function" then return end
local found=scan()
if type(found)~="table" or found.ok~=1 or type(found.items)~="table" then return end
slot.rejected=found.rejected
slot.update=found.update
local list,byId={},{}
for _,m in ipairs(found.items) do
    local k=string.lower(m.id)
    local prior=byId[k]
    -- Prefer the newest compatible API. Never downgrade past a damaged candidate.
    if not prior then
        list[#list+1]=k
        byId[k]=m
    elseif (m.api==1 and prior.api~=1) or ((m.api==1)==(prior.api==1) and m.version>prior.version) then
        byId[k]=m
    elseif m.api==prior.api and m.version==prior.version then
        prior.problem="duplicate"
    end
end
table.sort(list)
local function init(m)
    if m.native==0 then return {} end
    local fn=package.loadlib(m.base.."Civ5"..m.id..".dll","luaopen_Civ5"..m.id)
    if type(fn)~="function" then return nil,"dll" end
    local api=fn()
    if type(api)~="table" then return nil,"error" end
    if api.C5MLFailure=="incompatible" or api.C5MLFailure=="conflict" then return nil,api.C5MLFailure end
    if m.check~="" and (type(api[m.check])~="function" or api[m.check]()~=m.expected) then return nil,"network" end
    return api
end
for _,k in ipairs(list) do
    local m=byId[k]
    local entry=slot.prepare(m.id,m.name,m.version,m.enabled~=0,m.problem,m.target)
    if not m.problem and entry.enabled and entry.state=="pending" then
        entry.Session,entry.Lobby=m.Session~=0,m.Lobby~=0
        entry.base=m.base
        local ok,api,reason=pcall(init,m)
        if ok and type(api)=="table" then
            entry.module,entry.state=api,"ready"
        else
            entry.state=ok and reason or "error"
        end
    end
end
slot.issue=nil
