local lab=assert(package.loadlib([==[@HOST@]==],"luaopen_LifetimeLab"))()
local function exercise(run,hostCode,panelCode)
    local names={}
    local opt={nameDB=names,playerName="First"}
    local r=run(opt)
    local host,panel=r.load(hostCode),r.load(panelCode)
    local entry=r.slot.items.HostGuard
    local function noop()end
    local stack={CalculateSize=noop,ReprocessAnchoring=noop}
    local rows={{Root={}}}
    local old
    for i=1,3 do
        local api,stop=lab.start()
        if managed then
            assert(api and not api.C5MLFailure and api.HostGuardNetwork()==6)
        else
            assert(api and api.C5MLFailure=="incompatible" and api.HostGuardNetwork()==7)
            api.HostGuardNetwork=function()return 6 end
        end
        api.HostGuardAliases=function()return 0 end
        api.HostGuardOpenProfile=function()return 0 end
        entry.module,entry.state,entry.enabled=api,"ready",true
        if i==2 then opt.playerName="Renamed" end
        assert(host("room",8) and api.pending and stop()==-1)
        assert(lab.attempt(10,1)==1 and lab.attempt(11,1)==(i==2 and 1 or 0))
        panel("refresh",stack,rows,function(j)return j end)
        panel("slot",rows[1],1)
        assert(api.lobby and api.HostGuardReady(api.lobby)==1 and stop()==-1)
        local ui=r.overlay
        if old then
            local before=r.writes
            assert(old.finish(api.lobby)==nil)
            old.late(1)
            assert(r.writes==before and not r.update and api.HostGuardReady(api.lobby)==1)
        end
        local buttons=rows[1].Root.created
        if i==1 then
            buttons.HGBan.click(1)
            ui.HGYes.click()
            assert(r.kicks==1 and r.bans.Ban2:match("^76561197960265739 ") and lab.attempt(11,1)==1)
        elseif i==2 then
            stack.created.HGOpen.click()
            local j=ui.HGID1.text=="76561197960265739" and 1 or 2
            ui["HGAction"..j].click()
            ui.HGYes.click()
            assert(r.bans.Ban2=="" and lab.attempt(11,1)==0)
        else
            assert(r.kicks==1 and r.writes==2 and r.nameWrites==2)
            assert(names.Names_76561197960265739=="HG1\nFirst\nRenamed")
        end
        buttons.HGInfo.click(1)
        old={finish=api.HostGuardEnd,late=assert(r.update)}
        panel("leave")
        assert(not r.update and not api.lobby and stop()==1 and lab.present()==0)
        entry.module,entry.state,entry.enabled=nil,"off",false
    end
    assert(r.children==2 and r.created==2)
    return "PASS reused lobby across 3 DLLs, ban, unban, rename, late profile callback"
end
return (function(...)
@SCENARIO@
end)(exercise)
