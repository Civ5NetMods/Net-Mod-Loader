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
assert(row:find("C5MLLoaderName") and row:find("C5MLUpdateStatus") and row:find("C5MLChanges") and row:find("C5MLUpdateLabel"))
assert(not row:find("C5MLToggle") and xml:find("C5MLLoaderRow")<xml:find("C5MLRow1"))
local function run(ru,offline)
    local cmds,requests,closed={},0,0
    local function mock(op)
        if op~=0 then cmds[#cmds+1]=op end
        local x={state=0,op=op,progress=61,version="1.0.0",notes="English",notesRu="Russian"}
        if op==0 then
            local prev=cmds[#cmds]
            x.state=prev==1 and 2 or prev==2 and 2 or prev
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
    if not offline then
        for i=1,6 do
            local id=i==1 and "HostGuard" or "Sample"..i
            slot.order[i]={id=id,name=i==1 and "Host Guard" or id,version=1}
            slot.items[id]={enabled=true,state="ready"}
        end
    end
    UI={ExitGame=function()closed=closed+1 end}
    ContextPtr={SetUpdate=function(self,f)self.tick=f end,SetInputHandler=function(self,f)self.key=f end}
    KeyEvents={KeyDown=1};Keys={VK_ESCAPE=27}
    local code=section:gsub("local configured=%a+","local configured="..tostring(not offline))
    assert(loadstring(code))()
    local name=Controls.C5MLLoaderName.text
    assert(name:match("^Civ5 Mod Loader  v%d+%.%d+%.%d+$") and not Controls.C5MLTitle.text:find("%d+%.%d+%.%d+"))
    if offline then
        Controls.C5MLOpen.click()
        assert(Controls.C5MLRow1.hidden and not Controls.C5MLLoaderRow.hidden and Controls.C5MLNext.hidden)
        assert(Controls.C5MLUpdate.disabled and Controls.C5MLUpdate.tip and Controls.C5MLChanges.hidden)
        assert(Controls.C5MLUpdateStatus.text==(ru and "Работает" or "Running"))
        assert(not ContextPtr.tick and #cmds==0)
        return
    end
    assert(ContextPtr.tick,"panel not bound")
    ContextPtr.tick(0.5); assert(#cmds==0)
    ContextPtr.tick(1.1);ContextPtr.tick(0.3)
    assert(Controls.C5MLOpen.text:find("!",1,true))
    Controls.C5MLOpen.click()
    assert(Controls.C5MLName1.text=="Host Guard  v1" and Controls.C5MLName5.text=="Sample5  v1")
    Controls.C5MLToggle1.click()
    assert(prefs.Enabled_HostGuard=="0" and not prefs.Enabled_Civ5ModLoader)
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
return "PASS fixed loader row, empty list, pagination, Host Guard toggle, offline, progress, notes, exit RU/EN"
