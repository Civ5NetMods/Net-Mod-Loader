local function bind()
    if not Controls.C5MLOpen then log("panel=missing"); return end
    -- @include Strings.lua
    local labels = {
        incompatible=uiText.incompatible,
        hookConflict=uiText.hookConflict,
        hookInvalid=uiText.hookInvalid,
        catalog=uiText.catalog,
        integrity=uiText.integrity,
        api=uiText.updateLoader,
        path=uiText.path,
        duplicate=uiText.duplicate,
        inactive=uiText.inactive, ready=uiText.running, off=uiText.off,
        stopping=uiText.stopping,
        pending=uiText.loading, storage=uiText.storage,
        missing=uiText.missing,
        version=uiText.updateLoader,
        busy=uiText.busy,
        cleanup=uiText.cleanup,
        handoff=uiText.handoff,
        skipped=uiText.skipped,
        conflict=uiText.conflict,
        unsupported=uiText.unsupported,
        dll=uiText.dll, network=uiText.network,
        error=uiText.error
    }
    local rows,bindRow={},nil
    -- Only the panel includes offers. Session order is reserved for installed modules.
    local installed = catalog
    local catalog = {}
    for i,spec in ipairs(installed) do catalog[i]=spec end
    local visible = false
    local function entry(spec)
        return session and session.items[spec.id] or {state=status}
    end
    local renderUpdates,changing,discover,applying
    local conflicts={}
    -- One query per visible module instance each time the panel is opened.
    -- Redrawing update progress must not poll modules or start network work.
    local reports={}
    local function compatibilityWarning(e)
        if not e.enabled then return end
        if e.state=="hookConflict" then return uiText.hookConflict,conflicts.tip(e) end
        if e.state=="incompatible" then return uiText.incompatible,uiText.incompatibleTip end
        if e.state~="ready" or type(e.module)~="table" then return end
        if e.blocked then return uiText.partial,conflicts.tip(e) end
        local check=e.module.C5MLCompatibility
        if type(check)~="function" then return end
        local code=reports[e.module]
        if code==nil then
            local ok,value=pcall(check)
            code=ok and (value==2 or value==3) and value or 0
            reports[e.module]=code
        end
        if code==3 then return uiText.incompatible,uiText.incompatibleTip end
        if code==2 then return uiText.partial,uiText.partialTip end
    end
    local function switchesChanged()
        for _,s in ipairs(installed) do
            local e=entry(s)
            if e.next~=nil and e.next~=e.enabled then return true end
        end
        return false
    end
    local textures={}
    local function showIcon(row,path)
        local key=path or false
        if textures[row]==key then return end
        textures[row]=key
        if path then
            local ok,result=pcall(function() return row.C5MLIcon:SetTexture(path) end)
            if ok and result~=false then
                row.C5MLIcon:SetTextureOffsetVal(0,0)
                return
            end
        end
        row.C5MLIcon:SetTexture("C5MLPanel.dds")
        row.C5MLIcon:SetTextureOffsetVal(64,0)
    end
    local function position()
        local value=Controls.C5MLScroll:GetScrollValue()
        return value and value>=0 and value<=1 and value or 0
    end
    local function layout(value)
        Controls.C5MLList:CalculateSize()
        Controls.C5MLList:ReprocessAnchoring()
        Controls.C5MLScroll:CalculateInternalSize()
        -- Six visible rows include the loader, which is outside the module catalog.
        Controls.C5MLScroll:SetScrollValue(#catalog+1>6 and value or 0)
    end
    local count=0
    local function render()
        local changed = switchesChanged()
        local rejected=session and (session.rejected or 0)>0
        Controls.C5MLFooter:SetText(status~="done" and (labels[status] or labels.error)
            or rejected and uiText.invalidSignatures
            or #catalog == 0 and uiText.noMods
            or changed and uiText.restart
            or "")
        local sizeChanged=count~=#catalog
        local previous=sizeChanged and visible and position() or 0
        for i=#catalog+1,count do rows[i].C5MLRow:SetHide(true) end
        count=#catalog
        for i,spec in ipairs(catalog) do
            local row=rows[i]
            if not row then
                row={}
                ContextPtr:BuildInstanceForControl("C5MLModuleRow",row,Controls.C5MLList)
                rows[i]=row
                bindRow(i,row)
            end
            row.C5MLRow:SetHide(false)
            showIcon(row,spec.icon or spec.catalogIcon)
            row.C5MLName:SetText(spec.name)
            row.C5MLName:SetToolTipString(spec.name)
            if not spec.offer then
                local e=entry(spec)
                local on=e.next
                if on==nil then on=e.enabled and e.state~="hookConflict" end
                row.C5MLToggle:SetDisabled(not session or e.locked==true or e.state=="stopping")
                row.C5MLOn:SetHide(not on)
                row.C5MLOff:SetHide(not not on)
                row.C5MLToggleLabel:SetText(on and uiText.toggleOn or uiText.toggleOff)
                row.C5MLToggle:SetToolTipString(on and uiText.disable or uiText.enable)
            end
        end
        if sizeChanged and visible then layout(previous) end
        if renderUpdates then renderUpdates() end
        if conflicts.notice then Controls.C5MLFooter:SetText(conflicts.notice) end
    end
    -- Only a ready module may opt into pausing dispatch while keeping its DLL.
    -- A missing or failing readiness check preserves the restart workflow.
    local function canToggle(e)
        if e.state~="ready" and not e.paused then return false end
        local check=e.module and e.module.C5MLCanToggle
        if type(check)~="function" then return false end
        local ok,idle=pcall(check)
        return ok and idle==1
    end
    local function stopManaged(spec,e,changingFiles)
        local ok,code=pcall(e.stop)
        if ok and code==1 then
            e.module,e.stop,e.next,e.enabled,e.state=nil,nil,nil,false,"off"
            log("toggle "..spec.id.."=off unloaded")
        elseif ok and (code==0 or code==-2) then
            -- Existing readers or a background request still hold the image.
            e.module,e.next,e.enabled,e.state=nil,nil,false,"stopping"
        elseif ok and code==-1 and e.state=="ready" then
            if changingFiles then return false end
            e.next=false
        else
            e.locked,e.state=true,"error"
            log("stop failed "..spec.id)
        end
    end
    local function pollStops()
        local changed=false
        for _,spec in ipairs(installed) do
            local e=entry(spec)
            if e.state=="stopping" then
                if e.rollback then
                    rollbackActivation(e,e.rollback)
                else
                    stopManaged(spec,e)
                    if e.state=="off" and e.resumeAfterStop then
                        e.resumeAfterStop=nil
                        e.enabled=true
                        openManaged(e)
                    end
                end
                if e.state~="stopping" then changed=true end
            end
        end
        if conflicts.recover() or changed then render() end
    end
    local function saveSwitch(spec,on)
        local saved,result = pcall(function()
            local db = settings()
            db.SetValue("Enabled_"..spec.id, on and "1" or "0")
            return preference(db,spec) == on
        end)
        return saved and result
    end
    local function setSwitch(spec,on)
        local e=entry(spec)
        if e.pair then return conflicts.undo(e.pair) end
        if saveSwitch(spec,on) then
            if e.reopen then
                if on==e.enabled then
                    e.next=nil
                elseif on then
                    e.enabled=true
                    openManaged(e)
                    log("toggle "..spec.id.."="..e.state.." managed")
                elseif e.stop then
                    stopManaged(spec,e)
                else
                    e.state,e.enabled,e.next="off",false,nil
                end
            elseif e.cold then
                e.enabled,e.state=on,on and "inactive" or "off"
            elseif on==e.enabled then
                e.next=nil
            elseif canToggle(e) then
                e.next,e.enabled,e.paused=nil,on,not on
                e.state=on and "ready" or "off"
                log("toggle "..spec.id.."="..e.state.." resident")
            else e.next=on end
            return true
        end
        return false
    end
    -- @include Conflicts.lua
    local function toggle(i)
        local spec=catalog[i]
        if not spec or spec.offer or not session or (changing and changing(spec)) then return end
        local e=entry(spec)
        if e.locked or e.state=="stopping" or conflicts.choice then return end
        conflicts.notice=nil
        if e.reopen and e.next==nil and e.state=="hookConflict" and conflicts.ask(spec) then return end
        local on=e.next
        if on==nil then on=e.enabled end
        if not on and e.reopen and not e.enabled and e.next==nil then
            conflicts.enable(spec)
        elseif setSwitch(spec,not on) then conflicts.recover();render()
        else Controls.C5MLFooter:SetText(uiText.saveFailed) end
    end
    local function show(value)
        if applying and applying() and not value then return end
        if value and discover then discover() end
        if session and not value then session.returnScroll=nil end
        reports={}
        visible = value
        Controls.C5MLOverlay:SetHide(not value)
        if value then
            local scroll=position()
            conflicts.recover()
            render()
            layout(scroll)
            conflicts.prompt()
        end
    end
    local function click(button,fn) button:RegisterCallback(Mouse.eLClick,fn) end
    conflicts.bind(click)
    local caption = uiText.caption
    Controls.C5MLOpen:SetText(caption)
    Controls.C5MLTitle:SetText(uiText.title)
    Controls.C5MLCloseLabel:SetText(uiText.back)
    Controls.C5MLCurrent:SetText(uiText.current)
    Controls.C5MLAfter:SetText(uiText.status)
    Controls.C5MLHeading:SetText(uiText.module)
    click(Controls.C5MLOpen,function() show(true) end)
    click(Controls.C5MLClose,function() show(false) end)
    ContextPtr:SetInputHandler(function(msg,code)
        if conflicts.choice and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then conflicts.cancel();return true end
        if visible and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then show(false); return true end
        return false
    end)
    Controls.C5MLOpen:SetHide(false)
end
if not pcall(bind) then log("panel=error") end
