local dir=[==[@OUT@]==]
local function read(path)
    local f=assert(io.open(dir..path,"rb"))
    local s=f:read("*a")
    f:close()
    return s
end
local menu=read("/helper-tests/MainMenu.lua")
local xml=read("/helper-tests/MainMenu.xml")
assert(loadstring(menu))
local section=assert(menu:match("^(.-)%-%-+[\r\n]+%-%- Main Menu"))
local lib=assert(package.loadlib(dir.."/helper-tests/C5MLCatalog.dll","luaopen_C5MLCatalog"))
local real=lib()
assert(type(real.update)=="function","catalogue does not publish worker")
if not section:find("local configured=true",1,true) then
    local status=real.update(1)
    local untilTime=os.clock()+8
    while status.state==0 and os.clock()<untilTime do status=real.update(0) end
    assert(status.state==6,"offline worker state "..status.state)
end
local row=assert(xml:match('<Box ID="C5MLLoaderRow".-</Box>'))
assert(row:find("C5MLLoaderName") and row:find("C5MLUpdateStatus") and row:find("C5MLChanges") and row:find("C5MLUpdateLabel") and row:find("C5MLRemoveLoader"))
assert(not row:find("C5MLToggle") and xml:find("C5MLLoaderRow")<xml:find("C5MLRow1"))
local function run(ru,offline,mode)
    local cmds,requests,closed={},0,0
    local function mock(op)
        if op~=0 then cmds[#cmds+1]=op end
        local x={state=0,op=op,progress=61,version="1.0.0",notes="English",notesRu="Russian"}
        if op==0 then
            local prev=cmds[#cmds]
            if prev==1 or prev==2 then return {state=1,target=0,items={[0]={state=2,version=x.version,notes=x.notes,notesRu=x.notesRu}}} end
            x.state=prev
        end
        return x
    end
    local function control()
        return {SetHide=function(c,v)c.hidden=v end,SetText=function(c,v)c.text=v end,
            SetToolTipString=function(c,v)c.tip=v end,
            SetDisabled=function(c,v)c.disabled=v end,RegisterCallback=function(c,_,f)c.click=f end}
    end
    Controls=setmetatable({},{__index=function(t,id)
        assert(xml:find('ID="'..id..'"',1,true),id)
        local c=control();t[id]=c;return c
    end})
    Mouse={eLClick=1}
    Locale={GetCurrentLanguage=function()return {Type=ru and "ru_RU" or "en_US"} end}
    local key,helper,registry=section:match('local key, helper, registry = "([^"]+)", "([^"]+)", "([^"]+)"')
    assert(key and registry)
    local slot={owner=key,registry=registry,order={},items={},status="done",update=mock}
    PopupPriority={[key]=slot}
    local prefs={}
    Modding={OpenUserData=function()return {SetValue=function(k,v)prefs[k]=v end,GetValue=function(k)return prefs[k] end} end}
    if not offline or (mode and mode~="loader") then
        for i=1,6 do
            local id=i==1 and "HostGuard" or "Sample"..i
            slot.order[i]={id=id,name=i==1 and "Host Guard" or id,version=1}
            slot.items[id]={enabled=true,state="ready"}
        end
    end
    local calls,pending={},nil
    if mode then
        slot.update=function(op,target)
            if op~=0 then
                assert(not pending,"concurrent requests")
                calls[#calls+1]=target..":"..op
                pending={op=op,target=target}
                return {state=0,progress=44,target=target}
            end
            assert(pending and pending.target==target)
            local p=pending.op
            pending=nil
            if p==1 or p==2 then
                assert(target==0)
                if mode=="unavailable" then return {state=5,target=0} end
                local rows={}
                for i=0,#slot.order do
                    local state=i==1 and 2 or 1
                    if mode=="count" and i==0 then state=2 end
                    if mode=="count" and i==6 then state=3 end
                    if mode=="refresh" then state=p==1 and (i==1 and 9 or 1) or (i<2 and 2 or 1) end
                    if mode=="current" and i==1 then state=1 end
                    rows[i]={state=state,version=mode=="current" and "1.0.0" or "2",notes="changes",notesRu="изменения"}
                end
                return {state=1,target=0,items=rows}
            end
            return {state=p>=4 and 4 or 3,target=target,version="2",notes="changes",notesRu="изменения"}
        end
        for i,spec in ipairs(slot.order) do spec.target=i end
        if slot.items.HostGuard then
            slot.items.HostGuard.enabled=false
            slot.items.HostGuard.state="off"
        end
    end
    UI={ExitGame=function()closed=closed+1 end}
    ContextPtr={SetUpdate=function(self,f)self.tick=f end,SetInputHandler=function(self,f)self.key=f end}
    KeyEvents={KeyDown=1};Keys={VK_ESCAPE=27}
    local code=section:gsub("local configured=%a+","local configured="..tostring(not offline))
    assert(loadstring(code))()
    local caption=ru and "Сетевые модификации" or "Multiplayer Mods"
    assert(Controls.C5MLOpen.text==caption)
    local name=Controls.C5MLLoaderName.text
    assert(name:match("^Net Mod Loader  v%d+%.%d+%.%d+$") and not Controls.C5MLTitle.text:find("%d+%.%d+%.%d+"))
    if mode then
        Controls.C5MLOpen.click()
        local tick=function()ContextPtr.tick(2) end
        local function press(name)
            local c=Controls["C5ML"..name]
            assert(c.click and not c.hidden and not c.disabled,name)
            c.click()
        end
        if mode=="current" then
            tick();tick()
            assert(Controls.C5MLName1.text=="Host Guard  v1.0.0" and Controls.C5MLOpen.text==caption)
            return
        end
        if mode=="unavailable" then
            for i=1,16 do tick() end
            assert(Controls.C5MLOpen.text==caption and table.concat(calls,",")=="0:1")
            assert(Controls.C5MLModUpdateLabel1.text==(ru and "Повторить" or "Retry"))
            return
        end
        if mode=="refresh" then
            tick();tick()
            assert(Controls.C5MLModStatus1.text==(ru and "Нет выпуска" or "No release"))
            press("ModUpdate1");tick()
            assert(Controls.C5MLOpen.text==caption.." (2)" and table.concat(calls,",")=="0:1,0:2")
            return
        end
        if mode=="count" then
            tick();tick()
            assert(Controls.C5MLOpen.text==caption.." (3)" and #calls==1)
            press("Next")
            assert(Controls.C5MLOpen.text==caption.." (3)")
            press("Prev");press("ModUpdate1")
            assert(Controls.C5MLModUpdate2.disabled and Controls.C5MLUpdate.disabled)
            assert(Controls.C5MLOpen.text==caption.." (3)")
            tick();press("Dismiss")
            assert(Controls.C5MLOpen.text==caption.." (3)")
            return
        end
        if mode=="loader" then
            if offline then
                assert(Controls.C5MLRow1.hidden and Controls.C5MLUpdate.disabled)
            else
                tick();tick()
                assert(table.concat(calls,",")=="0:1")
            end
            assert(Controls.C5MLRemoveLoaderLabel.text==(ru and "Удалить" or "Remove"))
            press("RemoveLoader")
            assert(Controls.C5MLNotesTitle.text==(ru and "Удалить Net Mod Loader?" or "Remove Net Mod Loader?"))
            assert(Controls.C5MLNotesBody.text:find(ru and "останутся на диске" or "stay on disk",1,true))
            assert(Controls.C5MLInstallLabel.text==(ru and "Удалить и выйти" or "Remove and exit"))
            press("Dismiss")
            press("RemoveLoader");assert(ContextPtr.key(1,27) and Controls.C5MLNotes.hidden)
            assert(closed==0 and not pending)
            press("RemoveLoader");press("Install")
            assert(closed==0 and Controls.C5MLRemoveLoader.disabled and Controls.C5MLClose.disabled)
            tick();tick()
            assert(closed==1 and table.concat(calls,",")==(offline and "0:6" or "0:1,0:6"))
            return
        end
        assert(Controls.C5MLValue1.text==(ru and "Выкл." or "Off"))
        assert(Controls.C5MLRemoveLabel1.text==(ru and "Удалить" or "Remove"))
        if mode=="queued" then
            tick()
            press("Remove1");press("Install")
            assert(Controls.C5MLClose.disabled and Controls.C5MLRemove2.disabled)
            tick();tick();tick()
            assert(closed==1 and table.concat(calls,",")=="0:1,1:5")
            return
        end
        if mode=="offline" then
            assert(Controls.C5MLModUpdate1.disabled)
            press("Remove1");press("Install");tick()
            assert(closed==1 and table.concat(calls,",")=="1:5")
            return
        end
        for i=1,14 do tick() end
        assert(table.concat(calls,",")=="0:1")
        assert(Controls.C5MLOpen.text==caption.." (1)")
        assert(Controls.C5MLModUpdateLabel1.text==(ru and "Скачать" or "Download"))
        press("ModNotes1")
        assert(Controls.C5MLNotesBody.text==(ru and "изменения" or "changes"))
        assert(Controls.C5MLInstall.hidden)
        press("Dismiss")
        press("Next")
        assert(Controls.C5MLModNotes1.hidden)
        press("Remove1")
        assert(Controls.C5MLNotesTitle.text:find("Sample6",1,true))
        assert(Controls.C5MLInstallLabel.text==(ru and "Удалить и выйти" or "Remove and exit"))
        assert(ContextPtr.key(1,27) and Controls.C5MLNotes.hidden and #calls==1)
        if mode=="remove" then
            press("Remove1");press("Install")
            assert(closed==0 and calls[2]=="6:5")
            press("Prev")
            assert(Controls.C5MLRemove1.disabled and Controls.C5MLModUpdate1.disabled and Controls.C5MLClose.disabled)
            assert(ContextPtr.key(1,27) and not Controls.C5MLOverlay.hidden)
            tick();tick();assert(closed==1 and #calls==2)
            return
        end
        press("ModUpdate1");tick();assert(calls[2]=="0:2")
        press("Prev");press("ModUpdate1")
        assert(Controls.C5MLModStatus1.text:find("44%",1,true))
        tick()
        assert(calls[3]=="1:3" and not Controls.C5MLInstall.hidden and closed==0)
        press("Dismiss")
        assert(Controls.C5MLModUpdateLabel1.text==(ru and "Обновить" or "Update"))
        press("ModUpdate1");press("Install")
        assert(closed==0 and calls[4]=="1:4")
        tick();tick();assert(closed==1 and prefs.Enabled_HostGuard==nil)
        return
    end
    if offline then
        Controls.C5MLOpen.click()
        assert(Controls.C5MLRow1.hidden and not Controls.C5MLLoaderRow.hidden and Controls.C5MLNext.hidden)
        assert(Controls.C5MLUpdate.disabled and Controls.C5MLUpdate.tip and Controls.C5MLChanges.hidden)
        assert(Controls.C5MLUpdateStatus.text==(ru and "Работает" or "Running"))
        ContextPtr.tick(2)
        assert(not Controls.C5MLRemoveLoader.disabled and #cmds==0)
        return
    end
    assert(ContextPtr.tick,"panel not bound")
    ContextPtr.tick(0.5); assert(#cmds==0)
    ContextPtr.tick(1.1);ContextPtr.tick(0.3)
    assert(Controls.C5MLOpen.text==caption.." (1)")
    Controls.C5MLOpen.click()
    assert(Controls.C5MLName1.text=="Host Guard  v1" and Controls.C5MLName5.text=="Sample5  v1")
    Controls.C5MLToggle1.click()
    assert(prefs.Enabled_HostGuard=="0" and not prefs.Enabled_NetModLoader)
    Controls.C5MLNext.click()
    assert(Controls.C5MLName1.text=="Sample6  v1" and Controls.C5MLRow2.hidden and Controls.C5MLPage.text=="2 / 2")
    assert(Controls.C5MLLoaderName.text==name and not Controls.C5MLLoaderRow.hidden and not Controls.C5MLChanges.hidden)
    Controls.C5MLPrev.click()
    assert(Controls.C5MLName1.text=="Host Guard  v1" and Controls.C5MLValue1.text==(ru and "Выкл." or "Off"))
    Controls.C5MLToggle1.click()
    assert(prefs.Enabled_HostGuard=="1")
    Controls.C5MLChanges.click()
    assert(Controls.C5MLNotesBody.text==(ru and "Russian" or "English"))
    assert(ContextPtr.key(1,27) and Controls.C5MLNotes.hidden)
    Controls.C5MLUpdate.click()
    assert(Controls.C5MLUpdateStatus.text:find("61%",1,true) and closed==0)
    ContextPtr.tick(0.3)
    assert(Controls.C5MLUpdateLabel.text==(ru and "Обновить и выйти" or "Update and exit"))
    assert(not Controls.C5MLNotes.hidden and not Controls.C5MLInstall.hidden)
    assert(Controls.C5MLDismissLabel.text==(ru and "Позже" or "Later"))
    Controls.C5MLDismiss.click()
    Controls.C5MLClose.click()
    assert(closed==0 and Controls.C5MLOverlay.hidden)
    Controls.C5MLOpen.click();Controls.C5MLUpdate.click()
    assert(closed==0)
    ContextPtr.tick(0.3);ContextPtr.tick(0.3)
    assert(closed==1 and table.concat(cmds,",")=="1,3,4")
end
run(true,true);run(false,true);run(true,false);run(false,false)
for _,ru in ipairs({true,false}) do
    run(ru,true,"loader");run(ru,false,"loader")
end
for _,mode in ipairs({"offline","queued","remove","update","count","refresh","current","unavailable"}) do
    run(true,mode=="offline",mode);run(false,mode=="offline",mode)
end
return "PASS single catalog check, refresh, network failure, update counts 0-3 across pages and downloads, loader removal online/offline, module checks, download, notes, removal, cancel, target paging, fixed loader row, empty list, pagination, Host Guard toggle, offline, progress, notes, exit RU/EN"
