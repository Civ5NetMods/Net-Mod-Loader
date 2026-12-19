local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
local function exercise(run,hostCode,panelCode,action)
    local source=[====[@MANAGED@]====]
    local body,n=action:gsub('    if not m.problem and entry.enabled and entry.state=="pending" then',function()return source end)
    assert(n==1)
    local function reopen()
        local api,stop=lab.start()
        if not api then return nil,"network" end
        return api,stop
    end
    local prefs={Enabled_HostGuard="0"}
    local r=run{prefs=prefs,reopen=reopen,action=body,menuTick=true}
    local entry=r.slot.items.HostGuard
    local ui=r.ui
    local host,panel=r.load(hostCode),r.load(panelCode)
    local function toggle()
        ui.C5MLOpen.click()
        ui.C5MLToggle1.click()
        ui.C5MLClose.click()
    end
    local function check(state,on,present,active)
        local _,_,_,listening=lab.sourceCounts()
        assert(entry.state==state and entry.enabled==on and entry.next==nil,entry.state.." expected "..state.." next "..tostring(entry.next))
        assert(lab.present()==present and listening==active)
        assert(prefs.Enabled_HostGuard==(on and "1" or "0"))
        assert(ui.C5MLOn1.hidden==not on and ui.C5MLOff1.hidden==on)
    end
    local function noop()end
    local stack={CalculateSize=noop,ReprocessAnchoring=noop}
    local rows={{Root={}}}
    local function room()
        assert(host("room",8) and entry.module.pending)
        assert(lab.attempt(10,1)==1 and lab.attempt(11,1)==0)
        panel("refresh",stack,rows,function(j)return j end)
        assert(entry.module.lobby and not stack.created.HGOpen.hidden)
    end
    check("off",false,0,0)
    toggle()
    check("ready",true,1,1)
    room()
    toggle()
    assert(entry.next==false and lab.attempt(10,1)==1)
    toggle()
    check("ready",true,1,1)
    panel("leave")
    toggle()
    check("off",false,0,0)
    assert(lab.attempt(10,1)==0)
    assert(host("off",8) and lab.attempt(10,1)==0)
    toggle()
    check("ready",true,1,1)
    room()
    assert(lab.beginSlowPeer(10)==1)
    panel("leave")
    toggle()
    check("stopping",false,1,1)
    assert(lab.finishSlowPeer()==0)
    r.menuTick(2)
    check("off",false,0,0)
    lab.setAvailable(0)
    toggle()
    check("network",true,0,0)
    toggle()
    check("off",false,0,0)
    lab.setAvailable(1)
    local watcher,drop=lab.startObserver()
    watcher.publish(0)
    toggle()
    check("ready",true,1,1)
    room()
    assert(watcher.stats()==2)
    panel("leave")
    toggle()
    check("off",false,0,1)
    assert(lab.attempt(10,1)==0 and watcher.stats()==3)
    assert(drop()==1)
    check("off",false,0,0)
    prefs.Enabled_HostGuard="1"
    r=run{prefs=prefs,reopen=reopen,action=body,menuTick=true}
    entry,ui=r.slot.items.HostGuard,r.ui
    host,panel=r.load(hostCode),r.load(panelCode)
    stack={CalculateSize=noop,ReprocessAnchoring=noop}
    rows={{Root={}}}
    check("ready",true,1,1)
    room()
    panel("leave")
    assert(lab.retain()==1)
    toggle()
    check("stopping",false,1,0)
    assert(lab.release()==1)
    r.menuTick(2)
    check("off",false,0,0)
    toggle()
    room()
    panel("leave")
    toggle()
    check("off",false,0,0)
    return "PASS menu switch, cold and warm, admission restored, busy, pending, service failure, second listener"
end
return (function(...)
@SCENARIO@
end)(exercise)
