    local query=session and session.update
    local configured=@CONFIGURED@
    local available=type(query)=="function" and type(ContextPtr.SetUpdate)=="function"
    local connect
    -- Session data outlives the overlay and can be rebound after returning from a game.
    local q=session and session.queue
    if not q then
        q={loader={name="Net Mod Loader",target=0,version="@VERSION@"},states={},offers={},seenProducts={},
           initial=available and configured,serial=0}
        if session then session.queue=q end
    end
    local loader,states=q.loader,q.states
    local details,elapsed,started=nil,0,false
    local function init(spec)
        if states[spec] and (states[spec].managed or not available) then return end
        local e=spec~=loader and entry(spec)
        local managed=available and spec.target~=nil and (spec==loader or spec.target>0) and (not e or e.state~="duplicate")
        states[spec]={spec=spec,managed=managed,state=managed and configured and 0 or 6}
    end
    init(loader)
    for _,spec in ipairs(installed) do init(spec) end
    local function displayOrder(a,b)
        if (a.offer==true)~=(b.offer==true) then return not a.offer end
        if Locale and Locale.Compare then
            local order=Locale.Compare(a.name,b.name)
            if order~=0 then return order<0 end
        else
            local left,right=a.name:lower(),b.name:lower()
            if left~=right then return left<right end
        end
        return a.id<b.id
    end
    local function rebuild()
        -- Only reorder the view. The session keeps its module startup order.
        for i,spec in ipairs(installed) do catalog[i]=spec end
        for i=#catalog,#installed+1,-1 do catalog[i]=nil end
        for _,spec in pairs(q.offers) do catalog[#catalog+1]=spec end
        table.sort(catalog,displayOrder)
    end
    local function syncOffers(items)
        local nextOffers={}
        for target,row in pairs(items or {}) do
            if row.id and not session.items[row.id] then
                local spec=q.offers[row.id] or {id=row.id,name=row.id:gsub("([a-z0-9])([A-Z])","%1 %2"),offer=true}
                spec.target=target
                spec.icon=row.icon
                nextOffers[row.id]=spec
                init(spec)
            end
        end
        for id,spec in pairs(q.offers) do
            if not nextOffers[id] then
                if states[spec].job then nextOffers[id]=spec else states[spec]=nil end
            end
        end
        q.offers=nextOffers
        rebuild()
    end
    rebuild()
    local function at(i) return states[catalog[i]] end
    local function hasUpdate(s) return s.state==2 or s.state==3 end
    local function removing(s) return s.job and s.job.op~=4 end
    applying=function() return q.active and (q.active.live or q.active.installing) or false end
    local function canLive(s)
        if not session or not session.live or session.status~="done" or s.spec==loader or s.spec.offer then return false end
        local e=entry(s.spec)
        return not e.locked and e.next==nil and (e.cold or (e.scripts and e.state=="ready") or e.reopen and (e.state=="off" or e.stop and e.state=="ready")) or false
    end
    local function closing() return q.exiting==true end
    -- Only network checks change the set of selectable releases. A local
    -- comparison may run while the user queues another action.
    local rescan=16
    local function checkingCatalog()
        return q.refresh or q.revalidate or (q.active and q.active.check and q.active.op~=rescan) or false
    end
    changing=function(spec) return closing() or details or removing(states[spec]) or (states[spec].job and states[spec].job.live) end
    local function candidates()
        local wanted={}
        if session and session.status=="done" and not removing(states[loader]) then
            for _,spec in ipairs(installed) do
                local e=entry(spec)
                if e.cold and e.enabled and not e.locked and not states[spec].job then wanted[spec.id]=spec end
            end
        end
        return wanted
    end
    -- Capture the iterator before Civ V clears the menu environment.
    local eachState=pairs
    local function pending()
        local count,downloads,onExit=0,0,0
        for _,s in eachState(states) do
            if s.job then
                if not s.job.installing then count=count+1 end
                if (not s.spec.offer and not s.job.live) or s.job.failed then onExit=onExit+1 end
                if s.job.op==4 then downloads=downloads+1 end
            end
        end
        return count,downloads,onExit
    end
    -- Color sets from the Civ V UI atlas. Reset both labels when a row is reused.
    local red,yellow,green,neutral="Red_Black","Gold_Medal","Green_Chat","Beige_Black_Alpha"
    local stateColors={ready=green,inactive=yellow,pending=yellow,api=yellow,version=yellow}
    local function updateColor(s)
        if s.job then
            if removing(s) or s.job.failed then return red end
            return yellow
        end
        if s.liveError or s.installError then return red end
        if hasUpdate(s) then return s.spec.offer and neutral or yellow end
        if s.state==0 or s.state==1 or s.state==6 or s.state==9 then return neutral end
        return red
    end
    local function fields(s)
        local j=s.job
        if j and j.live and j.installing then
            if j.op==5 then return uiText.removing end
            return uiText.updating
        end
        if removing(s) then return uiText.pendingRemoval end
        if j then
            if j.installing then return uiText.installing end
            local cancel=uiText.cancelDownload
            if j.ready and j.live then return uiText.waitingUpdate,cancel end
            if j.ready then
                return uiText.readyUpdate,cancel
            elseif j.failed then return uiText.retryExit,cancel
            elseif j.progress then return uiText.downloading..j.progress.."%",cancel
            else return uiText.waitingDownload,cancel end
        end
        if s.liveError then return s.liveError,hasUpdate(s) and uiText.update or nil end
        if s.installError then return uiText.installFailed,uiText.retry end
        if s.state==0 then return uiText.checking
        elseif s.state==1 then return uiText.upToDate
        elseif hasUpdate(s) then
            if s.spec.offer then return uiText.version..s.version,uiText.install end
            return uiText.available..s.version,uiText.update
        elseif s.state==6 then return s.spec==loader and uiText.running or ""
        elseif s.state==9 then return uiText.noRelease
        elseif s.state==7 then return uiText.verificationFailed
        else return uiText.updateUnavailable end
    end
    local function withSubscription(s)
        return s.spec.offer and s.spec.workshop and session and session.workshopFilter==2
    end
    local function draw(s,status,button,label,remove,restore,downloads)
        local msg,action=fields(s)
        local gone=removing(s) and true or false
        local blocked=removing(states[loader]) or checkingCatalog()
        if s.spec~=loader then status:SetColorByName(updateColor(s)) end
        status:SetText(msg)
        label:SetText(action or "")
        button:SetHide(not action)
        button:SetDisabled(closing() or not action or (not s.job and (not configured or blocked or false)))
        button:SetToolTipString(s.job and msg or
            withSubscription(s) and uiText.subscribe or
            s.spec.offer and uiText.installNow or
            canLive(s) and uiText.updateNow or uiText.onExit)
        remove:SetHide(s.spec.offer==true or s.job~=nil)
        local conflict=s.spec==loader and downloads>0
        remove:SetDisabled(not s.managed or closing() or conflict)
        remove:SetToolTipString(conflict and uiText.cancelFirst or
            canLive(s) and uiText.removeNow or uiText.queueRemoval)
        restore:SetHide(not gone or s.job.installing==true)
        restore:SetDisabled(closing())
    end
    local function centerTitle(stack,label,version)
        local value=version and version~="" and "v"..version or ""
        label:SetText(value)
        label:SetHide(value=="")
        stack:CalculateSize()
        stack:ReprocessAnchoring()
    end
    renderUpdates=function()
        local count=0
        for spec,s in pairs(states) do
            if not spec.offer and not removing(s) and (s.job or hasUpdate(s)) then count=count+1 end
        end
        local jobs,downloads,onExit=pending()
        local changed=onExit>0 or switchesChanged()
        Controls.C5MLOpen:SetText(caption..(count>0 and " ("..count..")" or ""))
        local checking=checkingCatalog()
        Controls.C5MLRefreshLabel:SetText(checking and uiText.checking or uiText.refresh)
        local reason=not configured and "offline-build" or closing() and "exit" or checking and "checking"
            or type(query)~="function" and "no-worker" or not available and "no-callback" or "ready"
        if reason~=q.refreshStatus then
            q.refreshStatus=reason
            log("refresh="..reason)
        end
        Controls.C5MLRefresh:SetDisabled(reason~="ready")
        local activate=next(candidates())~=nil
        Controls.C5MLActivate:SetHide(not activate)
        Controls.C5MLActivate:SetDisabled(closing() or q.active~=nil or q.refresh or false)
        if activate then
            Controls.C5MLActivate:SetOffsetVal(14,changed and 66 or 0)
        end
        Controls.C5MLApply:SetHide(not changed)
        Controls.C5MLUndo:SetHide(not changed and jobs==0)
        Controls.C5MLApply:SetDisabled(closing() or applying())
        Controls.C5MLUndo:SetDisabled(closing() or false)
        Controls.C5MLClose:SetDisabled(closing() or applying())
        if onExit>0 and activate then
            Controls.C5MLFooter:SetText(uiText.changesOnExit..onExit)
        elseif onExit>0 then
            Controls.C5MLFooter:SetText(uiText.queued..onExit..
                uiText.applyOnExit)
        end
        if q.checkError and jobs==0 and not changed then
            Controls.C5MLFooter:SetText(q.checkError==7 and uiText.verificationFailed or uiText.updateUnavailable)
        end
        if q.warning then Controls.C5MLFooter:SetText(labels[q.warning] or labels.error) end
        draw(states[loader],Controls.C5MLUpdateStatus,Controls.C5MLUpdate,Controls.C5MLUpdateLabel,
             Controls.C5MLRemoveLoader,Controls.C5MLRestoreLoader,downloads)
        for i,row in ipairs(rows) do
            local s=at(i)
            local badge=row.C5MLCompat
            badge:SetHide(true)
            if s then
                local spec=s.spec
                local version=spec.offer and (s.job and s.job.version or s.version) or spec.releaseVersion
                centerTitle(row.C5MLTitleStack,row.C5MLVersion,version)
                row.C5MLModNotes:SetHide(not spec.offer or s.job~=nil or not hasUpdate(s))
                -- Rows are reused after catalog changes. Offers have the full width up to the right margin.
                local update=row.C5MLModUpdate
                update:SetOffsetX(spec.offer and 764 or 586)
                local hide=spec.offer==true or removing(s) or false
                if s.job and s.job.live then row.C5MLToggle:SetDisabled(true) end
                row.C5MLToggle:SetHide(hide)
                row.C5MLToggleLabel:SetHide(hide)
                local state=row.C5MLState
                state:SetHide(removing(s) or false)
                state:SetToolTipString("")
                if spec.offer then
                    state:SetColorByName(neutral)
                    state:SetText(uiText.notInstalled)
                elseif not removing(s) then
                    local e=entry(spec)
                    if e.next~=nil and e.next~=e.enabled then
                        state:SetColorByName(e.next and yellow or red)
                        state:SetText(e.next and uiText.enabledOnRestart or uiText.disabledOnRestart)
                    else
                        local warning,tip
                        if visible then warning,tip=compatibilityWarning(e) end
                        if warning then
                            badge:SetHide(false)
                            state:SetText(warning)
                            state:SetToolTipString(tip)
                            state:SetColorByName(yellow)
                        else
                            state:SetText(labels[e.state] or labels.error)
                            state:SetColorByName(stateColors[e.state] or red)
                        end
                    end
                end
                draw(s,row.C5MLModStatus,update,row.C5MLModUpdateLabel,
                    row.C5MLRemove,row.C5MLRestore,downloads)
            end
        end
    end
    local function dismiss()
        details=nil
        Controls.C5MLNotes:SetHide(true)
    end
    local function dialog(s,remove)
        if closing() or details or s.job then return end
        details={item=s,remove=remove}
        local title=s.spec.name.."  v"..tostring(s.version or s.spec.version)
        local body=(ru and s.notesRu or s.notes) or ""
        if remove and s.spec~=loader then
            title=uiText.removePrefix..s.spec.name.."?"
            body=uiText.removeBody
        elseif remove then
            title=uiText.removeLoaderTitle
            body=uiText.removeLoaderBody
        end
        Controls.C5MLNotesTitle:SetText(title)
        Controls.C5MLNotesBody:SetText(body)
        Controls.C5MLInstall:SetHide(not remove)
        Controls.C5MLInstallLabel:SetText(uiText.remove)
        Controls.C5MLDismissLabel:SetText(remove and uiText.cancel or uiText.back)
        Controls.C5MLNotes:SetHide(false)
    end
    local function send(op,target)
        local ok,result=pcall(query,op,target,ru and 1 or 0)
        return ok and result==1
    end
    local function change(s,op)
        if not s or not s.managed or closing() or details then return false end
        if s.job and s.job.installing then return false end
        if op==7 then
            if not s.job then return true end
        elseif s.job then return false
        elseif op==4 then
            if not configured or not hasUpdate(s) or removing(states[loader]) or checkingCatalog() then return false end
        elseif s.spec.offer then return false end
        local request=op==4 and withSubscription(s) and 14 or op
        if not send(request,s.spec.target) then
            Controls.C5MLFooter:SetText(uiText.editFailed)
            return false
        end
        if op==7 then
            s.job=nil
            if s.spec.offer and not s.version then
                q.offers[s.spec.id]=nil
                states[s.spec]=nil
                rebuild()
            end
        else
            q.serial=q.serial+1
            s.installError,s.liveError=nil,nil
            s.job={op=op,live=canLive(s),version=s.version,ready=not s.spec.offer and s.state==3,serial=q.serial}
        end
        return true
    end
    local function readInstalled()
        local found=query(11,0)
        if type(found)~="table" or found.ok~=1 or type(found.items)~="table" then return end
        if found.workshopFilter then
            local stats=found.workshopFilter.." reads="..found.workshopReads..
                " subscribed="..found.workshopPresent.." errors="..found.workshopErrors
            if found.workshopManaged then stats=stats.." managed="..found.workshopManaged end
            if found.workshopIssue then stats=stats.." lastError="..found.workshopIssue end
            if stats~=session.workshopStats then log("Workshop filter="..stats);session.workshopStats=stats end
            session.workshopFilter=found.workshopFilter
        end
        session.live=found.live==1
@SELECT@
        local specs={}
        for _,k in ipairs(list) do
            local m=byId[k]
            specs[#specs+1]={id=m.id,name=m.name,version=m.version,releaseVersion=m.releaseVersion,default=m.enabled~=0,problem=m.problem,target=m.target,workshop=m.workshop==1,icon=not m.problem and m.icon or nil}
        end
        return specs,found.rejected
    end
    -- Merge only new or still-unloaded records. A running entry owns its original
    -- DLL and callbacks for the whole session, even if its folder changes.
    discover=function(appliedId)
        if not available and connect then connect() end
        if not session or session.status~="done" or type(query)~="function" or session.activating or closing() then return end
        local ok,list,rejected=pcall(readInstalled)
        if not ok or not list then q.warning="catalog";return end
        session.rejected=rejected
        q.warning=nil
        local seen,known,changed={},{},false
        for _,spec in ipairs(list) do
            seen[spec.id]=spec
            if q.inventory and (not q.inventory[spec.id] or q.inventory[spec.id].version~=spec.version) then changed=true end
        end
        for id in pairs(q.inventory or {}) do
            if not seen[id] then changed=true end
        end
        q.inventory=seen
        for i=#installed,1,-1 do
            local old=installed[i]
            local current=seen[old.id]
            old.icon=current and current.version==old.version and current.icon or nil
            if not current or current.version~=old.version or current.problem or old.icon then old.catalogIcon=nil end
            if current then
                old.workshop=current.workshop
                if current.version==old.version and current.releaseVersion then old.releaseVersion=current.releaseVersion end
            end
            if entry(old).cold and not states[old].job and (not current or old.version~=current.version or
                old.target~=current.target or old.problem~=current.problem) then
                session.items[old.id],states[old]=nil,nil
                table.remove(installed,i)
                changed=true
            else known[old.id:lower()]=true end
        end
        for _,spec in ipairs(list) do
            local id=spec.id
            local offer=q.offers[id]
            local prior=offer and states[offer]
            if not known[id:lower()] and (not prior or not prior.job or change(prior,7)) then
                if offer then q.offers[id],states[offer]=nil,nil end
                local saved,on=pcall(function() return preference(settings(),spec) end)
                session.items[id]={cold=true,enabled=saved and on or false,locked=spec.problem~=nil or not saved,
                    state=spec.problem or (not saved and "storage" or (on and "inactive" or "off"))}
                installed[#installed+1]=spec
                init(spec)
                -- Signed modules can appear outside the loader (e.g. Workshop).
                -- An unknown product gets at most one lookup per session. A
                -- startup or manual check already in flight covers it too.
                if not q.seenProducts[id] and not spec.problem and states[spec].managed and configured then
                    q.seenProducts[id]=true
                    if id~=appliedId and not offer and q.hasCatalog and not q.initial and not checkingCatalog() then
                        q.revalidate=true
                    end
                end
                log("discovered "..id.."="..entry(spec).state)
                changed=true
            end
        end
        if changed then
            if q.hasCatalog or (q.active and q.active.check) then q.rescan=true end
            rebuild()
        end
        return true
    end
@LIVE@
    -- Shared across UI contexts. Never touch MainMenu globals or controls here.
    local function prepareExit()
        if closing() or applying() then return "busy" end
        local jobs=pending()
        if jobs>0 and not send(8,0) then return "failed" end
        q.exiting=true
        return "ready",function()
            q.exiting=false
            if jobs>0 then send(9,0) end
        end
    end
    if session then session.prepareExit=prepareExit end
    -- Only the loader's Apply button belongs to this menu.
    local function finish()
        local state,cancel=prepareExit()
        if state=="busy" then return end
        if state=="failed" then
            Controls.C5MLFooter:SetText(uiText.submitFailed)
            return
        end
        if not pcall(UI.ExitGame) then
            cancel()
            renderUpdates()
            Controls.C5MLFooter:SetText(uiText.exitHint)
            return
        end
        renderUpdates()
    end
    local function poll(op)
        local a=q.active
        if a.draining then resumeLive(a);return end
        local ok,x=pcall(query,op,a.target)
        if not ok or type(x)~="table" or (x.target and x.target~=a.target) then x={state=5} end
        if a.check then
            if x.state==0 then return end
            log("catalog op="..tostring(a.op).." result="..tostring(x.state).." cached="..tostring(x.cached))
            if a.op~=rescan or x.state~=1 then q.checkError=x.state~=1 and x.state or nil end
            if x.state~=1 and q.hasCatalog then
                -- Preserve the last verified offers and their native handles.
                if a.reconcile and a.op~=rescan then q.rescan=true end
                if a.op==rescan then
                    for _,item in pairs(states) do
                        if item.state==0 then item.state=x.state==7 and 7 or 5 end
                    end
                end
                q.active=nil
                render()
                return
            end
            if x.state~=1 then
                q.rescan=false
            else
                q.hasCatalog=true
                q.icons=x.icons==1
                if a.op==1 and x.cached==1 then q.revalidate=true end
            end
            syncOffers(x.items)
            for spec,item in pairs(states) do
                if item.managed then
                    local row=x.items and x.items[spec.target]
                    if not spec.offer and x.state==1 then
                        spec.catalogIcon=not spec.problem and not spec.icon and row and row.icon or nil
                    end
                    if row and spec.id then q.seenProducts[spec.id]=true end
                    if row and row.workshop~=nil then spec.workshop=row.workshop==1 end
                    item.state=row and row.state or (x.state==7 and 7 or 5)
                    item.version=row and row.version
                    if not spec.releaseVersion and item.state==1 and item.version and item.version:find(".",1,true) then
                        spec.releaseVersion=item.version
                    end
                    item.notes,item.notesRu=row and row.notes,row and row.notesRu
                end
            end
        elseif a.live then
            if x.state~=0 then completeLive(a,x.state==4,x) end
            return
        elseif a.installing then
            if x.state==0 then return end
            a.item.job=nil
            a.item.installError=x.state~=4
            if x.workshop then log("Workshop install "..a.item.spec.id.." result="..x.workshop) end
            discover(x.state==4 and a.item.spec.id or nil)
            if x.state==4 and not session.items[a.item.spec.id] then
                q.warning="catalog"
                q.offers[a.item.spec.id],states[a.item.spec]=nil,nil
                rebuild()
            end
        elseif a.item.job==a.job then
            a.job.progress=x.progress or 0
            if x.state~=0 then
                a.job.ready=x.state==3
                a.job.failed=not a.job.ready
                if a.job.ready and a.job.version==a.item.version then a.item.state=3 end
                if a.job.ready and a.item.spec.offer then
                    if send(10,a.target) then
                        a.installing,a.job.installing=true,true
                        render()
                        return
                    end
                    a.job.ready,a.job.failed=false,true
                end
            end
        end
        if x.state~=0 then q.active=nil end
        render()
    end
    local function advance()
        if q.active or closing() then return end
        started=true
        local first
        local canApply=visible and not details and not conflicts.choice
        for _,s in pairs(states) do
            local j=s.job
            if j and not j.failed and ((canApply and j.live) or (j.op==4 and not j.ready)) and
                (not first or j.serial<first.job.serial) then first=s end
        end
        if q.refresh or ((q.initial or q.revalidate or q.rescan) and not first) then
            -- The automatic check may run before the panel is opened.
            if q.refresh or (q.initial and not q.inventory) then discover() end
            -- A check covers all changes known at launch. Changes observed
            -- while it runs need only another comparison against its result.
            local op=q.initial and 1 or (q.refresh or q.revalidate) and 2 or rescan
            q.active={target=0,check=true,op=op,reconcile=q.rescan}
            q.initial,q.refresh,q.revalidate,q.rescan=false,false,false,false
            renderUpdates()
            poll(op)
        elseif first and first.job.live and (first.job.op==5 or first.job.ready) then
            -- Never stop a running mod from another menu or while entering a room.
            beginLive(first)
        elseif first then
            q.active={target=first.spec.target,item=first,job=first.job}
            poll(3)
        end
    end
    local function action(s)
        if not s or removing(s) then return end
        if change(s,s.job and 7 or 4) then render();advance() end
    end
    Controls.C5MLLoaderName:SetText(loader.name)
    centerTitle(Controls.C5MLLoaderTitleStack,Controls.C5MLLoaderVersion,loader.version)
    Controls.C5MLCurrent:SetText(uiText.status)
    Controls.C5MLAfter:SetText(uiText.actions)
    Controls.C5MLActivateLabel:SetText(uiText.activate)
    click(Controls.C5MLActivate,function()
        if not visible or closing() or details or q.active or q.refresh then return end
        if not discover() then render();return end
        local wanted=candidates()
        if next(wanted) then
            session.returnScroll=position()
            local result=activateNew(session,wanted)
            if result~="done" then q.warning=result end
            log("activation="..result)
        end
        render()
    end)
    Controls.C5MLApplyLabel:SetText(uiText.apply)
    Controls.C5MLUndoLabel:SetText(uiText.undo)
    Controls.C5MLRemoveLoaderLabel:SetText(uiText.remove)
    Controls.C5MLRestoreLoaderLabel:SetText(uiText.restore)
    click(Controls.C5MLApply,function()
        local _,_,onExit=pending()
        if not details and (onExit>0 or switchesChanged()) then finish() end
    end)
    click(Controls.C5MLUndo,function()
        if details or closing() then return end
        local undo={}
        for _,s in pairs(states) do if s.job and not s.job.installing then undo[#undo+1]=s end end
        local ok=true
        for _,s in ipairs(undo) do if not change(s,7) then ok=false end end
        for _,spec in ipairs(installed) do
            local e=entry(spec)
            if e.next~=nil and e.next~=e.enabled and not setSwitch(spec,e.enabled) then ok=false end
        end
        render()
        if not ok then Controls.C5MLFooter:SetText(uiText.undoFailed) end
    end)
    click(Controls.C5MLRemoveLoader,function()
        local _,downloads=pending()
        if available and downloads==0 then dialog(states[loader],true) end
    end)
    click(Controls.C5MLRestoreLoader,function() if change(states[loader],7) then render() end end)
    click(Controls.C5MLDismiss,dismiss)
    click(Controls.C5MLInstall,function()
        if not details or not details.remove then return end
        local s=details.item
        dismiss()
        if states[s.spec]~=s then return end
        if s.spec==loader then
            if change(s,6) then render() end
        elseif canLive(s) and change(s,5) then render();advance() end
    end)
    click(Controls.C5MLRefresh,function()
        if not available or not configured or details or closing() or checkingCatalog() then return end
        q.refresh=true
        renderUpdates()
        advance()
    end)
    click(Controls.C5MLUpdate,function() action(states[loader]) end)
    bindRow=function(index,row)
        click(row.C5MLToggle,function() toggle(index) end)
        row.C5MLRemoveLabel:SetText(uiText.remove)
        row.C5MLRestoreLabel:SetText(uiText.restore)
        row.C5MLModNotesLabel:SetText(uiText.about)
        click(row.C5MLModNotes,function()
            local s=at(index)
            if s and s.spec.offer and hasUpdate(s) then dialog(s) end
        end)
        click(row.C5MLModUpdate,function() action(at(index)) end)
        click(row.C5MLRemove,function()
            local s=at(index)
            if not s or s.job or s.spec.offer then return end
            if canLive(s) then
                dialog(s,true)
            elseif change(s,5) then render() end
        end)
        click(row.C5MLRestore,function() if change(at(index),7) then render() end end)
    end
    if session and session.returnScroll then
        show(true)
        layout(session.returnScroll)
    else render() end
    local function tick(delta)
        elapsed=elapsed+delta
        if closing() or elapsed<(started and 0.25 or 1.5) then return end
        elapsed=0
        pollStops()
        if q.icons then
            local ok,state=pcall(query,17,0)
            q.icons=ok and state==0
            if ok and state==1 then q.rescan=true end
        end
        if q.active then
            local live=q.active.live
            poll(0)
            if live and not q.active then advance() end
        else advance() end
    end
    -- The first menu may be transient. Retry missing bindings when the
    -- panel opens and rebuild previously unmanaged rows in the shared queue.
    connect=function()
        query=session and session.update
        available=type(query)=="function" and type(ContextPtr.SetUpdate)=="function"
        if available then
            ContextPtr:SetUpdate(tick)
            if configured and not q.connected then q.initial=true;q.connected=true end
            init(loader)
            for _,spec in ipairs(installed) do init(spec) end
        elseif type(ContextPtr.SetUpdate)=="function" then
            ContextPtr:SetUpdate(pollStops)
        end
    end
    connect()
