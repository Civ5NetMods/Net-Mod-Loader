local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
local function exercise(run,hostCode,panelCode,action,main)
    local source=[====[@MANAGED@]====]
    local body,n=action:gsub('    if not m.problem and entry.enabled and entry.state=="pending" then',function()return source end)
    assert(n==1)
    local function reopen()
        local api,stop=lab.start()
        if not api then return nil,"network" end
        return api,stop
    end
    -- Only the transport and package worker are simulated. Move the lab copy
    -- into place at install completion, then exercise the actual DLL and menu.
    local dll=[==[@COPY@]==]
    assert(dll:match("\\out\\lifetime%-%x+\\Civ5HostGuard%.dll$"),dll)
    local function install(workshop,disabled)
        assert(os.rename(dll,dll..".stage"))
        local opt={none=true,target=1,revision=1,menuTick=true,reopen=reopen,action=body,
            main=main:gsub("local configured=false","local configured=true"),
            prefs=disabled and {Enabled_HostGuard="0"} or {}}
        local phase="empty"
        local fail,upgrade=false,false
        local requests={}
        local function publish()
            assert(os.rename(dll..".stage",dll))
            opt.none,phase=false,"installed"
        end
        function opt.query(op,target)
            if op==11 then
                local items=opt.none and {} or {{id="HostGuard",name="Host Guard",version=opt.revision,enabled=1,api=1,target=1}}
                return {ok=1,rejected=0,live=1,items=items,workshopFilter=2,workshopReads=0,workshopPresent=0,workshopErrors=0}
            elseif op==1 or op==2 or op==16 then
                requests[#requests+1]=op
                local items={[0]={state=1}}
                items[opt.none and 129 or 1]={id="HostGuard",workshop=1,state=(opt.none or upgrade) and 2 or 1,version=upgrade and "1.0.1" or "1.0.0"}
                return {state=1,target=0,items=items}
            end
            if target==1 then
                if op==4 or op==5 then return 1 end
                if op==3 then return {state=3,target=target} end
                if op==12 or op==13 then
                    assert(lab.present()==0 and phase=="installed")
                    phase=op==12 and "updating" or "removing"
                    return 1
                end
                if op==0 then
                    assert(lab.present()==0)
                    local remove=phase=="removing"
                    assert(remove or phase=="updating")
                    phase="installed"
                    if fail then return {state=5,target=target} end
                    assert(os.rename(dll,dll..".stage"))
                    if remove then opt.none=true;phase="empty"
                    else opt.revision=2;upgrade=false;publish() end
                    return {state=4,target=target,offer=remove and 129 or nil,version="1.0.1",listed=1,workshop=remove and (disabled and 3 or workshop and 2 or 1) or nil}
                end
            end
            assert(target==129)
            if op==14 and phase=="empty" then phase="queued";return 1 end
            if op==3 and phase=="queued" then phase="downloaded";return {state=3,target=target} end
            if op==10 and phase=="downloaded" then phase="installing";return 1 end
            if op==0 and phase=="installing" then publish();return {state=4,target=target} end
            error("unexpected operation "..op)
        end
        local r=run(opt)
        local ui=r.ui
        local function idle()
            local _,_,_,listening=lab.sourceCounts()
            assert(lab.present()==0 and listening==0,"premature load or stale subscription")
        end
        idle()
        assert(not r.slot.items.HostGuard and r.activations==1)
        -- Civ V builds MainMenu twice. Retire the first context's globals
        -- while keeping PopupPriority and its session, just as the game does.
        local old=getfenv(ui.C5MLOpen.click)
        assert(old~=_G and old.pcall and old.type)
        setmetatable(old,nil)
        assert(not old.pcall and not old.type)
        r.reload()
        assert(r.activations==1 and not r.slot.openManaged)
        r.menuTick(2)
        if workshop then publish() end
        ui.C5MLOpen.click()
        if not workshop then
            assert(ui.C5MLModUpdate1.hidden==false and not ui.C5MLModUpdate1.disabled,"install unavailable")
            ui.C5MLModUpdate1.click()
            assert(ui.C5MLNotes.hidden~=false and phase=="installing",phase)
            idle()
            r.menuTick(2)
        end
        r.menuTick(2)
        local e=assert(r.slot.items.HostGuard,phase)
        if disabled then
            assert(e.state=="off" and not e.enabled and ui.C5MLActivate.hidden)
            ui.C5MLToggle1.click()
        end
        assert(e.cold and e.enabled and e.state=="inactive",e.state)
        assert(not ui.C5MLActivate.hidden and not ui.C5MLActivate.disabled)
        idle()
        ui.C5MLActivate.click()
        e=r.slot.items.HostGuard
        assert(not r.slot.openManaged)
        assert(r.activations==2 and e.state=="ready" and ui.C5MLActivate.hidden,e.state)
        local _,_,_,listening=lab.sourceCounts()
        assert(lab.present()==1 and listening==1 and r.loads==0)
        local host,panel=r.load(hostCode),r.load(panelCode)
        assert(host("room",8) and e.module.pending)
        assert(lab.attempt(10,1)==1 and lab.attempt(11,1)==0)
        local function noop()end
        local stack={CalculateSize=noop,ReprocessAnchoring=noop}
        panel("refresh",stack,{{Root={}}},function(j)return j end)
        assert(e.module.lobby and not stack.created.HGOpen.hidden)
        panel("leave")
        ui.C5MLToggle1.click()
        assert(e.state=="off" and lab.attempt(10,1)==0)
        idle()
        ui.C5MLToggle1.click()
        assert(e.state=="ready" and lab.present()==1)
        local _,_,_,again=lab.sourceCounts()
        assert(again==1)
        upgrade=true
        ui.C5MLRefresh.click()
        if disabled then ui.C5MLToggle1.click() end
        ui.C5MLModUpdate1.click()
        for i=1,4 do r.menuTick(2) end
        assert(phase=="installed" and opt.revision==2,phase)
        e=r.slot.items.HostGuard
        assert(r.slot.order[1].version==2 and ui.C5MLApply.hidden)
        if disabled then
            assert(e.state=="off" and not e.enabled)
            idle()
        else
            assert(e.state=="ready" and lab.present()==1 and r.activations==3,e.state)
            assert(host("room",8) and lab.attempt(10,1)==1 and lab.attempt(11,1)==0)
            local refreshed={CalculateSize=noop,ReprocessAnchoring=noop}
            panel("refresh",refreshed,{{Root={}}},function(j)return j end)
            panel("leave")
        end
        ui.C5MLRemove1.click()
        assert(not ui.C5MLNotes.hidden and not ui.C5MLInstall.hidden)
        assert(ui.C5MLNotesBody.text=="Все файлы мода будут удалены с компьютера. Удалить?",ui.C5MLNotesBody.text)
        ui.C5MLDismiss.click()
        assert(phase=="installed" and not opt.none)
        fail=true
        ui.C5MLRemove1.click()
        ui.C5MLInstall.click()
        assert(phase=="removing" and ui.C5MLApply.hidden,phase)
        r.menuTick(2)
        assert(not opt.none and e.state==(disabled and "off" or "ready"),e.state)
        assert(ui.C5MLModStatus1.color=="Red_Black")
        assert(ui.C5MLModStatus1.text=="Ошибка удаления",ui.C5MLModStatus1.text)
        fail=false
        ui.C5MLRemove1.click()
        ui.C5MLInstall.click()
        for i=1,3 do r.menuTick(2) end
        assert(opt.none and #r.slot.order==0 and not r.slot.items.HostGuard,phase)
        assert(ui.C5MLFooter.text=="",ui.C5MLFooter.text)
        ui.C5MLClose.click()
        ui.C5MLOpen.click()
        assert(ui.C5MLFooter.text=="",ui.C5MLFooter.text)
        assert(not ui.C5MLModUpdate1.hidden and ui.C5MLApply.hidden)
        assert(table.concat(requests,",")=="1,16,2,16,16",table.concat(requests,","))
        idle()
        assert(os.rename(dll..".stage",dll))
    end
    install(false,false)
    install(true,false)
    install(false,true)
    return "PASS rebuilt menu, install, activation, hot update, admission, removal, rollback and Workshop checks"
end
return (function(...)
@SCENARIO@
end)(exercise)
