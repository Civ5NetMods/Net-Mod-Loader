-- Test-only, inside the existing menu context. The unchanged helper reads the signed catalog.
local function addTestModule(session)
    local guard=session.items.HostGuard
    if not guard or guard.state~="ready" or not guard.enabled then return "guard-not-ready" end
    if session.items.TestAddon or session.probing or session.status~="done" then return "unavailable" end
    local original=guard.module
    local savedUpdate,savedRejected,savedIssue=session.update,session.rejected,session.issue
    local spec,entry
    session.probing=true
    session.ran=false
    session.prepare=function(id,name,version,default,problem,target)
        if id~="TestAddon" or problem or session.items[id] or entry then
            log("second-test skipped="..tostring(id).." reason="..tostring(problem or "already-loaded-or-unrelated"))
            return {enabled=false}
        end
        spec={id=id,name=name,version=version,default=default,target=target}
        if not preference(settings(),spec) then return {enabled=false} end
        entry={enabled=true,state="pending"}
        log("second-test initializing="..id)
        return entry
    end
    log("second-test=begin")
    local ok,result=pcall(activate,session)
    session.waiting=false
    session.prepare=nil
    session.ran=true
    session.probing=false
    session.update,session.rejected,session.issue=savedUpdate,savedRejected,savedIssue
    if not ok then log("second-test failure="..tostring(result));return "error" end
    if result~="done" then return result end
    if session.items.HostGuard~=guard or guard.module~=original or guard.state~="ready" then return "guard-changed" end
    if not entry then return "missing" end
    if entry.state~="ready" then return entry.state end
    session.items[spec.id]=entry
    session.order[#session.order+1]=spec
    log("second-test=ready HostGuard=same TestAddon=ready")
    return "ready",spec
end
