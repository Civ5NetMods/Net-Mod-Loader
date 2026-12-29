    -- Only the worker knows the trusted publication ID. Civ V may have lost
    -- its Workshop link even when Steam still reports an active subscription.
    local function reportWorkshop(id,result)
        if result==1 then
            log("Workshop subscription absent "..id)
        elseif result==2 then
            log("Workshop unsubscribe confirmed "..id)
        elseif result==3 then
            log("Workshop subscription unconfirmed "..id)
        end
    end

    local function finishRevision(a,spec)
        local id=spec.id
        local updated=session.items[id]
        local fresh,index
        for i,m in ipairs(installed) do
            if m.id==id then fresh,index=m,i;break end
        end
        if not fresh or fresh.version<=spec.version or not updated or updated.locked then
            q.warning="catalog"
            return
        end
        fresh.releaseVersion=fresh.releaseVersion or (a.job.version:find(".",1,true) and a.job.version or nil)
        if a.position and index~=a.position then
            table.remove(installed,index)
            table.insert(installed,math.min(a.position,#installed+1),fresh)
            rebuild()
        end
        -- Preserve the user's switch even if the package default changed.
        if updated.enabled~=a.enabled and not setSwitch(fresh,a.enabled) then
            q.warning="storage"
            return
        end
        if not a.running or not updated.enabled then return end
        session.returnScroll=position()
        local result=activateNew(session,{[id]=fresh})
        local current=session.items[id]
        if result=="done" and (not current or current.state~="ready") then
            result=current and current.state~="inactive" and current.state or "handoff"
        end
        log("live update "..id.."="..result)
        if result~="done" then q.warning=result end
    end
    local function completeLive(a,success,reply)
        local s,spec=a.item,a.item.spec
        local id=spec.id
        local remove=a.job.op==5
        q.active,s.job=nil,nil
        if not success then
            -- The worker rolls file changes back. Only reopen the original
            -- revision through its verified controller, never a stale callback.
            local e=entry(spec)
            if a.running and e.state=="off" and e.reopen then openManaged(e) end
            s.liveError=remove and uiText.removalFailed or uiText.updateFailed
            log("live change failed "..id)
        else
            for i,old in ipairs(installed) do
                if old==spec then a.position=i;table.remove(installed,i);break end
            end
            session.items[id],states[spec]=nil,nil
            if remove then
                if not q.positions then
                    q.positions,q.lastPosition={},#catalog
                    for i,row in ipairs(catalog) do q.positions[row.id]=i end
                end
                if q.inventory then q.inventory[id]=nil end
                if reply.offer then
                    -- Resolve the restored offer's icon from the pinned catalog.
                    q.rescan=true
                    local offer={id=id,name=spec.name,offer=true,target=reply.offer,workshop=reply.listed==1}
                    q.offers[id]=offer
                    init(offer)
                    local item=states[offer]
                    item.state,item.version=2,reply.version
                    item.notes,item.notesRu=s.notes,s.notesRu
                end
                rebuild()
                reportWorkshop(id,reply.workshop)
                log("removed "..id)
            else
                rebuild()
                if discover(id) then finishRevision(a,spec) end
            end
        end
        render()
    end
    local function resumeLive(a)
        local e=entry(a.item.spec)
        if e.state=="stopping" then
            a.waits=(a.waits or 0)+1
            if a.waits>=40 then
                -- A long-running request or an external DLL reference may outlive
                -- the menu. Leave the files untouched and allow normal exit.
                q.active,a.job.live,a.job.installing=nil,false,false
                render()
            end
            return
        end
        a.draining=nil
        if e.cold or e.scripts or e.state=="off" then
            if send(a.job.op==5 and 13 or 12,a.target) then render();return end
        end
        -- A launch failure leaves the operation in the exit queue.
        send(7,a.target)
        completeLive(a,false)
    end
    local function beginLive(s)
        local e=entry(s.spec)
        local a={item=s,job=s.job,target=s.spec.target,live=true,enabled=e.enabled,running=e.state=="ready"}
        if not canLive(s) then s.job.live=false;render();return end
        if e.stop and stopManaged(s.spec,e,true)==false then
            -- An open room cannot lose its filter. Retain the cancellable exit job.
            s.job.live=false
            render()
            return
        end
        q.active,a.draining,a.job.installing=a,true,true
        resumeLive(a)
        render()
    end
