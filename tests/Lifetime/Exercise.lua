local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
local old,stale
local function start()
    local api,stop=lab.start()
    assert(api and stop and lab.present()==1 and not lab.start())
    if stale then assert(stale()==-3 and old()==nil) end
    return api,stop
end
local function release(stop,i)
    if i==1 then
        assert(lab.retain()==1)
        assert(stop()==-2 and lab.present()==1 and not lab.start())
        assert(old()==nil and lab.release()==1)
    end
    assert(stop()==1 and lab.present()==0 and old()==nil)
    stale=stop
end
if not guard then
    for i=1,25 do
        local api,stop=start()
        assert(api.Ping()==1 and api.Ping()==2 and api.TestAddonVersion()==1)
        old=api.Ping
        release(stop,i)
    end
    return "PASS Test Addon: 25 loads, stale owners, extra Windows reference"
end
local attach=assert(loadfile([==[@SESSION@]==]))
local key="__Civ5ModLoader_12b7b28e_4384_4337_bdca_855387c8b75e_attach"
for i=1,25 do
    local api,stop=start()
    local state,seen,resolved,declined=api.HostGuardNetwork()
    if managed then
        assert(not api.C5MLFailure and state==6)
    else
        assert(api.C5MLFailure=="incompatible" and state==7 and seen==0 and resolved==0 and declined==0)
    end
    assert(api.HostGuardCachedAliases("76561197960265729")==-4)
    assert(api.HostGuardOpenProfile("invalid")==-1)
    assert(api.HostGuardAliases("invalid")==-3 and api.HostGuardAliases({})==nil)
    assert(api.C5MLCanToggle()==1 and lab.attempt(1,1)==0)
    local t=api.HostGuardBegin()
    assert(stop()==-1 and api.HostGuardSlot(123,0,t)==0 and lab.attempt(123,1)==0)
    assert(api.HostGuardEnd(t)==1)

    -- Only the standalone legacy build needs a substitute for the status probe.
    local g=managed and api or setmetatable({HostGuardNetwork=function()return 6 end},{__index=api})
    local r={kind="Session",entry={state="ready",module=g}}
    local rows={Ban1="76561197960265729 first",Ban1024="76561202255233023 last"}
    local db={GetValue=function(k)return rows[k] end}
    local env={PopupPriority={[key]=r},Modding={OpenUserData=function(s,v)
        assert(s=="Civ5HostGuard" and v==1)
        return db
    end},print=function()end}
    setfenv(attach,setmetatable(env,{__index=_G}))()
    r.events.beforeHost()
    assert(g.pending and api.HostGuardReady(g.pending)==1 and stop()==-1)
    assert(lab.attempt(1,1)==1 and lab.attempt(-1,1)==1 and lab.attempt(2,1)==0)
    assert(lab.attempt(1,0)==0 and api.HostGuardEnd(t)==0)
    assert(api.HostGuardSlot(0,0,g.pending)==0 and lab.attempt(1,1)==0)
    assert(api.HostGuardSlot(1,0,g.pending)==0 and lab.attempt(1,1)==1)
    assert(lab.beginSlowPeer(1)==1)
    r.events.leave()
    assert(not g.pending and api.C5MLCanToggle()==1)
    old=api.HostGuardBegin
    assert(stop()==0 and lab.present()==1 and old()==nil and lab.attempt(1,1)==(managed and 0 or 2))
    assert(lab.finishSlowPeer()==0)
    release(stop,i)
    r.events.leave()
end
return "PASS Host Guard: 25 loads, pre-host script, real filter, slow peer, stale calls, extra Windows reference"
