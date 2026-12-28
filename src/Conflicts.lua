    -- Only main-menu operations may close or reopen a verified controller.
    do
        local c=conflicts
        local function find(id)
            for _,s in ipairs(installed) do if s.id==id then return s end end
        end
        local function name(id)
            local s=find(id)
            return s and s.name or tostring(id)
        end
        local function caption(group)
            return ru and group.ru or group.en or group.ru
        end
        function c.tip(e)
            local lines={}
            for _,group in ipairs(e.blocked or {{owner=e.hookOwner}}) do
                local feature=caption(group)
                lines[#lines+1]=(feature and (feature.." — ") or "")..uiText.hookOwner.." "..name(group.owner)
            end
            if e.retryLater then return uiText.hookWait end
            if e.state=="hookConflict" then lines[#lines+1]=uiText.hookChoose end
            return table.concat(lines,"[NEWLINE]")
        end
        local function clear(e)
            e.enabled,e.state,e.hookOwner,e.blocked,e.retryLater=false,"off",nil,nil,nil
        end
        local function reopen(e)
            reports[e.module or e]=nil
            e.enabled=true
            return openManaged(e)
        end
        local function idle(e)
            return e.reopen and e.stop and not e.locked and e.next==nil and canToggle(e)
        end
        local function close(s)
            local e=entry(s)
            if not idle(e) or stopManaged(s,e,true)==false then return false end
            -- Existing readers can delay release. Resume when pollStops finishes.
            if e.state=="stopping" then e.restoreAfter=true end
            return e.state=="off"
        end
        local function freed(e)
            for _,g in ipairs(e.blocked or {}) do
                local owner=find(g.owner)
                if not owner or (entry(owner).state=="off" and not entry(owner).restoreAfter) then return true end
            end
        end
        function c.recover()
            if not session or c.choice or (applying and applying()) then return false end
            local changed=false
            for _,s in ipairs(installed) do
                local e=entry(s)
                if e.reopen and not e.locked and e.next==nil and not (changing and changing(s)) then
                    if e.restoreAfter and e.state=="off" and
                       (e.restoreAfter==true or e.restoreAfter.state=="off") then
                        e.restoreAfter=nil
                        if not reopen(e) then c.notice=uiText.hookFailed
                        elseif c.notice==uiText.hookWait then c.notice=uiText.hookBack end
                        changed=true
                    elseif visible and e.enabled and e.blocked and freed(e) then
                        if e.state=="hookConflict" or (e.state=="ready" and close(s)) then
                            if not reopen(e) and e.state~="hookConflict" then c.notice=uiText.hookFailed end
                            changed=true
                        elseif e.state=="stopping" or e.locked then
                            changed=true
                        elseif e.state=="ready" and not e.retryLater then
                            e.retryLater=true
                            changed=true
                        end
                    elseif e.retryLater then e.retryLater=nil;changed=true end
                end
            end
            return changed
        end
        function c.ask(s)
            local e=entry(s)
            local owner=find(e.hookOwner)
            if not owner or owner==s or entry(owner).state~="ready" or entry(owner).locked
                or (changing and changing(owner)) or (applying and applying()) then return false end
            local current=entry(owner)
            local later=not idle(current)
            c.choice={spec=s,owner=owner,old=current,new=e,later=later,groups=e.blocked}
            local feature
            for _,g in ipairs(e.blocked or {}) do
                if g.owner==owner.id then feature=caption(g);break end
            end
            local body=string.format(uiText.hookBlocked,s.name,owner.name).."[NEWLINE][NEWLINE]"..
                       (feature and (uiText.hookFeature.." — "..feature) or uiText.hookShared)
            if later then body=body.."[NEWLINE][NEWLINE]"..uiText.hookLater end
            Controls.C5MLChoiceBody:SetText(body)
            Controls.C5MLSwitchLabel:SetText(later and uiText.hookRestart or uiText.hookSwitch)
            Controls.C5MLKeep:SetToolTipString(owner.name)
            Controls.C5MLSwitch:SetToolTipString(s.name)
            Controls.C5MLChoice:SetHide(false)
            return true
        end
        function c.prompt()
            for _,s in ipairs(installed) do
                local e=entry(s)
                if e.state=="hookConflict" and e.enabled and not e.prompted and not e.next and c.ask(s) then
                    e.prompted=true
                    return
                end
            end
        end
        local function dismissChoice()
            c.choice=nil
            Controls.C5MLChoice:SetHide(true)
        end
        function c.cancel()
            local p=c.choice
            if not p then return end
            if not p.new.enabled then clear(p.new) end
            dismissChoice()
            render()
        end
        function c.enable(s)
            local e=entry(s)
            if reopen(e) then
                if not saveSwitch(s,true) then
                    stopManaged(s,e)
                    c.notice=uiText.saveFailed
                end
            elseif e.state=="hookConflict" then
                e.enabled=false
                if not c.ask(s) then c.notice=uiText.hookConflict end
            else
                e.enabled=false
            end
            render()
        end
        local function savePair(p)
            if saveSwitch(p.owner,false) and saveSwitch(p.spec,true) then return true end
            saveSwitch(p.owner,true)
            saveSwitch(p.spec,p.wasOn)
            c.notice=uiText.saveFailed
            return false
        end
        -- A scheduled replacement is a single choice. Reversing either row
        -- must restore both preferences, including a startup conflict.
        function c.undo(p)
            if entry(p.owner)~=p.old or entry(p.spec)~=p.new then return false end
            if not saveSwitch(p.spec,p.wasOn) or not saveSwitch(p.owner,true) then
                saveSwitch(p.owner,false)
                saveSwitch(p.spec,true)
                return false
            end
            p.old.next,p.new.next,p.old.pair,p.new.pair=nil,nil,nil,nil
            if p.wasOn then
                p.new.enabled,p.new.state,p.new.hookOwner,p.new.blocked=true,"hookConflict",p.owner.id,p.groups
            end
            return true
        end
        local function choose(useNew)
            local p=c.choice
            if not p then return end
            local old,e=p.old,p.new
            local valid=find(p.spec.id)==p.spec and find(p.owner.id)==p.owner
                and old==entry(p.owner) and e==entry(p.spec) and old.state=="ready"
                and e.state=="hookConflict" and not old.locked and not e.locked
                and not (changing and (changing(p.spec) or changing(p.owner)))
                and not (applying and applying())
            if not valid then c.cancel();return end
            if not useNew then
                if not saveSwitch(p.spec,false) then c.notice=uiText.saveFailed
                else clear(e) end
            elseif p.later then
                p.wasOn=e.enabled
                if savePair(p) then
                    old.next=false
                    clear(e)
                    e.next=true
                    old.pair,e.pair=p,p
                end
            elseif not close(p.owner) then
                -- An in-flight callback can postpone unloading after the idle check.
                if old.state=="ready" then
                    p.later=true
                    Controls.C5MLSwitchLabel:SetText(uiText.hookRestart)
                    Controls.C5MLChoiceBody:SetText(uiText.hookLater)
                    return
                end
                c.notice=old.restoreAfter and uiText.hookWait or uiText.hookFailed
                if not e.enabled then clear(e) end
            else
                p.wasOn=e.enabled
                local opened=reopen(e)
                if not opened or not savePair(p) then
                    if e.stop then stopManaged(p.spec,e) end
                    if not e.stop then
                        clear(e)
                        if p.wasOn then
                            e.enabled,e.state,e.hookOwner,e.blocked=true,"hookConflict",p.owner.id,p.groups
                        end
                    end
                    if e.state=="stopping" then
                        old.restoreAfter=e
                        c.notice=uiText.hookWait
                    elseif not reopen(old) then c.notice=uiText.hookFailed
                    else c.notice=c.notice or uiText.hookBack end
                end
            end
            dismissChoice()
            c.recover()
            render()
        end
        function c.bind(register)
            Controls.C5MLChoiceTitle:SetText(uiText.hookChoose)
            Controls.C5MLKeepLabel:SetText(uiText.hookKeep)
            Controls.C5MLChoiceCancelLabel:SetText(uiText.cancel)
            register(Controls.C5MLChoiceCancel,c.cancel)
            register(Controls.C5MLKeep,function() choose(false) end)
            register(Controls.C5MLSwitch,function() choose(true) end)
        end
    end
