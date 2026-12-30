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
local listed=real.update(11,0)
assert(listed.ok==1 and not listed.update and #listed.items==#real.items)
for _,m in ipairs(listed.items) do assert(not m.base) end
assert(real.live==1 and listed.live==1)
assert(real.update(10,0)==nil and real.update(12,0)==nil and real.update(13,0)==nil)
assert(real.update(6,0)==1 and real.update(6,0)==0 and real.update(7,0)==1)
assert(real.update(8,0)==1) -- emptied queue cannot launch a worker
if not section:find("local configured=true",1,true) then
    local status=real.update(1)
    local untilTime=os.clock()+8
    while status.state==0 and os.clock()<untilTime do status=real.update(0) end
    assert(status.state==6,"offline worker state "..status.state)
end
local row=assert(xml:match('<Box ID="C5MLLoaderRow".-</Box>'))
assert(row:find("C5MLLoaderName") and row:find("C5MLUpdateStatus") and not row:find("C5MLChanges") and row:find("C5MLUpdateLabel") and row:find("C5MLRemoveLoader"))
assert(not row:find("C5MLToggle") and row:find("C5MLLoaderIcon"))
local template=assert(xml:match('<Instance Name="C5MLModuleRow">(.-)</Instance>'))
assert(template:find('ID="C5MLIcon"') and template:find('ID="C5MLOn"') and template:find('ID="C5MLOff"'))
local scroll=assert(xml:match('<ScrollPanel ID="C5MLScroll".-</ScrollPanel>'))
assert(scroll:find('Size="904,408"') and scroll:find('<Stack ID="C5MLList"[^>]*>%s*<Box ID="C5MLLoaderRow"'))
assert(scroll:find('</Box>%s*</Stack>%s*</ScrollPanel>'))
local centered='Anchor="L,C" Offset="21,0" Size="43,43"'
assert(row:find('ID="C5MLLoaderIcon" '..centered,1,true) and template:find('ID="C5MLIcon" '..centered,1,true))
local function checkTitle(source,prefix)
    local stack=assert(source:match('<Stack ID="'..prefix..'TitleStack".-</Stack>'))
    assert(stack:find('Anchor="L,C" Offset="85,0" StackGrowth="Bottom" Padding="6"',1,true))
    for _,field in ipairs({"Name","Version"}) do
        assert(stack:find('ID="'..prefix..field..'" Anchor="L,T" Offset="0,0" TruncateWidth="221"',1,true))
    end
end
checkTitle(row,"C5MLLoader")
checkTitle(template,"C5ML")
assert(not xml:find('ID="C5MLNext"') and not xml:find('ID="C5MLPage"') and not xml:find('ID="C5MLPrev"'))
local activate=assert(xml:match('ID="C5MLActivate">(.-)</GridButton>'))
assert(activate:find('Texture="C5MLPanel.dds".-Color="223,227,255,215"'))
assert(activate:find('<ShowOnMouseOver>.-Size="220,24".-ConsumeMouse="0".-</ShowOnMouseOver>.-ID="C5MLActivateLabel"'))
local function run(ru,offline,mode,language)
    local closed=0
    local function control()
        return {SetHide=function(c,v)c.hidden=v end,SetText=function(c,v)c.text=v end,
            SetOffsetVal=function(c,x,y)c.x=x;c.y=y end,SetOffsetX=function(c,v)c.x=v end,SetToolTipString=function(c,v)c.tip=v end,
            SetColorByName=function(c,v)c.color=v end,
            GetScrollValue=function(c)return c.scroll or 0 end,
            SetScrollValue=function(c,v)assert(v>=0 and v<=1);c.scroll=v end,
            CalculateInternalSize=function(c)c.scroll=0 end, ReprocessAnchoring=function(c)c.anchored=c.count~=nil end,
            CalculateSize=function(c)
                c.count=0
                for _,item in ipairs(c.items or {}) do
                    if not item.C5MLRow.hidden then c.count=c.count+1 end
                end
            end,
            SetTexture=function(c,path)c.texture=path;return path~="invalid" end,
            SetTextureOffsetVal=function(c,x,y)c.u=x;c.v=y end,
            SetDisabled=function(c,v)c.disabled=v end,RegisterCallback=function(c,_,f)c.click=f end}
    end
    Controls=setmetatable({},{__index=function(t,id)
        assert(xml:find('ID="'..id..'"',1,true),id)
        local c=control();t[id]=c;return c
    end})
    local function build(_,name,items,stack)
        assert(name=="C5MLModuleRow" and stack==Controls.C5MLList)
        stack.items=stack.items or {}
        table.insert(stack.items,items)
        for id in template:gmatch('ID="(%w+)"') do
            items[id]=control()
            Controls[id..#stack.items]=items[id]
        end
    end
    Mouse={eLClick=1}
    Locale={GetCurrentLanguage=function()return {Type=language or (ru and "ru_RU" or "en_US")} end}
    if ru then
        Locale.Compare=function(a,b)
            a,b=a:lower(),b:lower()
            return a==b and 0 or a<b and -1 or 1
        end
    end
    local key,helper,registry=section:match('local key, helper, registry = "([^"]+)", "([^"]+)", "([^"]+)"')
    assert(key and registry)
    local slot={owner=key,registry=registry,order={},items={},status="done"}
    PopupPriority={[key]=slot}
    local prefs={}
    Modding={OpenUserData=function()return {SetValue=function(k,v)prefs[k]=v end,GetValue=function(k)return prefs[k] end} end}
    if mode~="install" and (not offline or (mode and mode~="loader")) then
        for i=1,6 do
            local id=i==1 and "HostGuard" or "Sample"..i
            slot.order[i]={id=id,name=i==1 and "Host Guard" or id,version=1}
            slot.items[id]={enabled=true,state="ready"}
        end
    end
    local calls,pending={},nil
    local additions,activations={},0
    if mode=="cached" then
        slot.order[1].version=7
        additions[1]={id="HostGuard",name="Host Guard",version=7,releaseVersion="1.0.6",target=1,api=1}
    end
    if mode=="install" or mode=="workshop" then
        Modding.GetActivatedMods=function() return {} end
        Modding.GetLatestInstalledModVersion=function() return 1 end
        Modding.DeactivateMods=function() end
        Modding.ActivateSpecificMod=function()
            activations=activations+1
            slot.ran=true
            for _,spec in ipairs(additions) do
                local e=slot.prepare(spec.id,spec.name,1,true,nil,spec.target)
                assert(e.enabled and e.state=="pending")
                e.state="ready"
            end
        end
    end
    if mode then
        slot.update=function(op,target)
            if op==11 then return {ok=1,items=additions,rejected=0,workshopFilter=2,workshopReads=0,workshopPresent=0,workshopErrors=0} end
            if op==10 then
                assert(not pending)
                calls[#calls+1]=target..":"..op
                pending={op=op,target=target}
                return 1
            end
            if op>=4 and op~=16 then
                calls[#calls+1]=target..":"..op
                if op==8 and mode=="gameFailure" then return 0 end
                return 1
            end
            if op~=0 then
                assert(not pending,"concurrent requests")
                calls[#calls+1]=target..":"..op
                pending={op=op,target=target}
                return {state=0,progress=44,target=target}
            end
            assert(pending and pending.target==target)
            local p=pending.op
            pending=nil
            if p==10 then
                local id=target==129 and "SecondMod" or "AnotherMod"
                additions[#additions+1]={id=id,name=id=="SecondMod" and "Second Mod" or "Another Mod",workshop=target==129 and 1 or 0,target=#additions+1,version=1,enabled=8,api=1}
                return {state=4,target=target}
            end
            if p==1 or p==2 or p==16 then
                assert(target==0)
                if mode=="sequence" and p==16 then
                    local ready=#calls>6
                    return {state=1,target=0,icons=not ready and 1 or nil,items={[0]={state=1},
                        [129]={id="HostGuard",state=2,version="1.0.6",icon=ready and "cached.dds" or nil},
                        [130]={id="NetSystemFixes",state=2,version="0.2.0"}}}
                end
                if mode=="unavailable" then return {state=5,target=0} end
                if mode=="inventory" then
                    if p==2 and #calls>3 then return {state=5,target=0} end
                    local rows={[0]={state=1}}
                    if #additions==0 then rows[129]={id="Listed",state=2,version="1.0.0"} end
                    for _,m in ipairs(additions) do rows[m.target]={state=m.id=="Listed" and 1 or 9} end
                    return {state=1,target=0,cached=p==1 and 1 or 0,items=rows}
                end
                if mode=="cached" then
                    if #calls==2 then return {state=5,target=0} end
                    local rows={[0]={state=1,version="0.9.9"},[1]={state=1,version=p==1 and "" or "1.0.6",icon="catalog.dds"},
                        [129]={id="OtherMod",state=2,version="1.0.0"}}
                    if p==2 then rows[130]={id="NetSystemFixes",state=2,version="0.2.0"} end
                    return {state=1,target=0,cached=p==1 and 1 or 0,items=rows}
                end
                local rows={}
                for i=0,#slot.order do
                    local state=(i==1 or i==6 and mode=="hidden") and 2 or 1
                    if (mode=="count" or mode=="loader") and i==0 then state=2 end
                    if mode=="count" and i==6 then state=3 end
                    if mode=="refresh" then state=p==1 and (i==1 and 9 or 1) or (i<2 and 2 or 1) end
                    if mode=="install" or mode=="current" and i==1 then state=1 end
                    rows[i]={state=state,version=mode=="current" and "1.0.0" or "2",notes="changes",notesRu="изменения"}
                end
                if mode=="install" or (mode=="offers" and p==1) then
                    rows[129]={id="SecondMod",workshop=1,state=2,version="1.0.0",notes="Manages the lobby",notesRu="Управляет лобби"}
                    if mode=="offers" then
                        rows[129].id="OtherMod"
                        for j=130,133 do rows[j]={id="Other"..j,state=3,version="1.0.0"} end
                    end
                end
                if mode=="install" then
                    rows[130]={id="AnotherMod",workshop=0,state=2,version="1.0.1"}
                    if p==2 then rows[129]=nil end
                end
                return {state=1,target=0,items=rows}
            end
            return {state=p>=4 and 4 or 3,target=target,version=mode=="install" and "1.0.0" or "2",notes="changes",notesRu="изменения"}
        end
        for i,spec in ipairs(slot.order) do spec.target=i end
        if slot.items.HostGuard then
            slot.items.HostGuard.enabled=false
            slot.items.HostGuard.state="off"
        end
    end
    local report,queries=2,0
    if mode=="compatibility" then
        slot.items.HostGuard={enabled=true,state="ready",module={
            C5MLCompatibility=function()queries=queries+1;return report end,
            C5MLCanToggle=function()return 1 end}}
        slot.items.Sample2.state="incompatible"
        slot.items.Sample3.module={C5MLCompatibility=function()error("unknown")end}
        slot.items.Sample4.module={C5MLCompatibility=function()return 42 end}
        slot.items.Sample5.state="integrity"
    end
    if mode=="sequence" then
        slot.order,slot.items,slot.live={},{},true
        for i,id in ipairs({"HostGuard","NetSystemFixes"}) do
            local spec={id=id,name=i==1 and "Host Guard" or "Net System Fixes",version=1,
                        releaseVersion=i==1 and "1.0.6" or "0.2.0",target=i,api=1}
            slot.order[i],additions[i]=spec,spec
            slot.items[id]={enabled=true,cold=true,state="inactive"}
        end
        local update=slot.update
        slot.update=function(op,target)
            if op==17 then return 1 end
            if op==11 then local r=update(op,target);r.live=1;return r end
            if op==13 then
                assert(not pending and additions[1].target==target)
                pending={op=op,target=target}
            elseif op==0 and pending.op==13 then
                assert(pending.target==target)
                pending=nil
                local spec=table.remove(additions,1)
                return {state=4,workshop=2,offer=128+target,listed=1,version=spec.releaseVersion,target=target}
            end
            return update(op,target)
        end
    end
    UI={ExitGame=function()closed=closed+1 end}
    ContextPtr={BuildInstanceForControl=build,SetUpdate=function(self,f)self.tick=f end,SetInputHandler=function(self,f)self.key=f end}
    KeyEvents={KeyDown=1};Keys={VK_ESCAPE=27}
    local code=section:gsub("local configured=%a+","local configured="..tostring(not offline))
    local menuEnv=setmetatable({},{__index=_G})
    local setUpdate=ContextPtr.SetUpdate
    if mode=="reconnect" then ContextPtr.SetUpdate=nil end
    setfenv(assert(loadstring(code)),menuEnv)()
    if mode=="reconnect" then
        assert(Controls.C5MLRefresh.disabled and Controls.C5MLRemoveLoader.disabled)
        ContextPtr.SetUpdate=setUpdate
    end
    local caption=ru and "Сетевые модификации" or "Multiplayer Mods"
    assert(Controls.C5MLOpen.text==caption)
    assert(Controls.C5MLUpdateStatus.color==nil)
    local name=Controls.C5MLLoaderName.text
    assert(Controls.C5MLLoaderTitleStack.anchored and Controls.C5MLLoaderVersion.hidden==false)
    assert(name=="Net Mod Loader" and Controls.C5MLLoaderVersion.text:match("^v%d+%.%d+%.%d+$") and not Controls.C5MLTitle.text:find("%d+%.%d+%.%d+"))
    assert(Controls.C5MLTitle.text==(ru and "Сетевые модификации от Civ5NetMods" or "Multiplayer Mods by Civ5NetMods"))
    if mode then
        local background=mode=="cached" and ru
        if not background then Controls.C5MLOpen.click() end
        local tick=function()ContextPtr.tick(2) end
        local function press(name)
            local c=Controls["C5ML"..name]
            assert(c.click and not c.hidden and not c.disabled,name)
            c.click()
        end
        assert(Controls.C5MLApply.hidden and Controls.C5MLUndo.hidden)
        if mode=="hookChoice" then
            local a,b=slot.items.HostGuard,slot.items.Sample2
            local idle,fail,partial=true,false,false
            local used,opens=true,0
            local groups={{owner="HostGuard",group=2,ru="Обработка шага",en="Step processing"}}
            local function api() return {C5MLCanToggle=function()return idle and 1 or 0 end} end
            local function stopA() used=false;return 1 end
            a.reopen=function() used=true;return api(),stopA end
            a.module,a.stop,a.enabled,a.state=api(),stopA,true,"ready"
            b.enabled,b.state=false,"off"
            local bad=false
            b.reopen=function()
                opens=opens+1
                if bad then return nil,"hookInvalid" end
                if used and not partial then return nil,"hookConflict","HostGuard",groups end
                if fail then return nil,"api" end
                return api(),function()return 1 end,used and groups or nil
            end
            bad=true;press("Toggle2")
            assert(b.state=="hookInvalid" and not b.enabled and used and Controls.C5MLChoice.hidden~=false)
            assert(Controls.C5MLState2.text==(ru and "Ошибка подключения мода" or "Mod binding failed"))
            bad=false;press("Toggle2")
            assert(Controls.C5MLChoice.hidden==false and Controls.C5MLOn2.hidden and used)
            assert(Controls.C5MLChoiceBody.text:find("Host Guard",1,true))
            assert(Controls.C5MLChoiceBody.text:find(ru and groups[1].ru or groups[1].en,1,true))
            assert(ContextPtr.key(1,27) and Controls.C5MLChoice.hidden and not b.enabled)
            press("Toggle2");press("Keep")
            assert(used and b.state=="off" and prefs.Enabled_Sample2=="0")
            press("Toggle2");fail=true;press("Switch")
            assert(used and a.state=="ready" and b.state=="off" and prefs.Enabled_Sample2=="0")
            fail=false;press("Toggle2");press("Switch")
            assert(not used and a.state=="off" and b.state=="ready")
            assert(prefs.Enabled_HostGuard=="0" and prefs.Enabled_Sample2=="1")
            press("Toggle2");press("Toggle1");idle=false;press("Toggle2");press("Switch")
            assert(used and a.next==false and b.next and b.state=="off")
            assert(prefs.Enabled_HostGuard=="0" and prefs.Enabled_Sample2=="1")
            press("Undo")
            assert(used and not b.enabled and a.next==nil and b.next==nil)
            assert(prefs.Enabled_HostGuard=="1" and prefs.Enabled_Sample2=="0")
            for _,row in ipairs({"Toggle1","Toggle2"}) do
                press("Toggle2");press("Switch")
                assert(a.next==false and b.next==true)
                press(row)
                assert(a.next==nil and b.next==nil,"half of a deferred conflict switch survived")
                assert(prefs.Enabled_HostGuard=="1" and prefs.Enabled_Sample2=="0")
            end
            idle=true;partial=true;press("Toggle2")
            assert(b.state=="ready" and b.blocked and Controls.C5MLState2.tip:find("Host Guard",1,true))
            assert(Controls.C5MLState2.text==(ru and "Работает частично" or "Partially supported"))
            local before=opens
            idle=false;press("Toggle1")
            assert(not used and b.retryLater and opens==before)
            idle=true;tick();tick()
            assert(b.state=="ready" and not b.blocked and opens==before+1)
            assert(Controls.C5MLCompat2.hidden and prefs.Enabled_Sample2=="1")
            press("Toggle2");press("Toggle1")
            b.enabled,b.state,b.blocked,b.hookOwner=true,"hookConflict",groups,"HostGuard"
            press("Close");press("Open")
            assert(not Controls.C5MLChoice.hidden and Controls.C5MLOn2.hidden)
            press("ChoiceCancel")
            idle=false;press("Toggle2");press("Switch");press("Undo")
            assert(b.enabled and b.state=="hookConflict" and prefs.Enabled_Sample2=="1")
            idle=true;press("Toggle1")
            assert(b.state=="ready" and b.enabled and not b.blocked)
            return
        end
        if mode=="compatibility" then
            assert(Controls.C5MLTitleStack2.anchored and Controls.C5MLVersion2.hidden==true)
            local one,two=Controls.C5MLState1,Controls.C5MLState2
            assert(queries==1 and one.color=="Gold_Medal" and not Controls.C5MLCompat1.hidden)
            assert(one.text==(ru and "Работает частично" or "Partially supported") and #one.tip>0)
            assert(two.text==(ru and "Мод несовместим с игрой" or "Incompatible with this game"))
            assert(two.color=="Gold_Medal" and not Controls.C5MLCompat2.hidden and #two.tip>0)
            assert(Controls.C5MLCompat3.hidden and Controls.C5MLCompat4.hidden and Controls.C5MLCompat5.hidden)
            assert(Controls.C5MLState3.color=="Green_Chat" and Controls.C5MLState5.color=="Red_Black")
            slot.items.Sample4.state,slot.items.Sample4.hookOwner="hookConflict","OtherModule"
            press("Toggle3");press("Toggle3")
            assert(Controls.C5MLState4.text==(ru and "Конфликт модов" or "Mod conflict"))
            assert(Controls.C5MLState4.tip:find("OtherModule",1,true))
            slot.items.Sample4.state,slot.items.Sample4.hookOwner="ready",nil
            tick();tick()
            assert(queries==1 and not Controls.C5MLModUpdate1.hidden and not Controls.C5MLCompat1.hidden)
            Controls.C5MLScroll:SetScrollValue(1)
            assert(Controls.C5MLCompat6.hidden and Controls.C5MLState6.tip=="" and Controls.C5MLState6.color=="Green_Chat")
            assert(not Controls.C5MLCompat1.hidden and queries==1)
            press("Toggle1");assert(Controls.C5MLCompat1.hidden and one.tip=="")
            press("Toggle1");assert(not Controls.C5MLCompat1.hidden)
            report=1;press("Close");press("Open")
            assert(queries==2 and Controls.C5MLCompat1.hidden and one.color=="Green_Chat")
            report=3;press("Close");press("Open")
            assert(queries==3 and one.text==two.text and #calls==1)
            return
        end
        if mode=="gameExit" or mode=="gameQueue" or mode=="gameFailure" then
            local queued=mode~="gameExit"
            if queued then press("Remove1") end
            -- Civ V drops the MainMenu globals after starting a match.
            -- ExitConfirm survives in a different context, sharing PopupPriority.
            setmetatable(menuEnv,nil)
            local prompt,open,attempts,warning=false,nil,0,nil
            local stock={
                Controls={Yes=control(),No=control()},
                Events={UserRequestClose={Add=function(f) open=f end}},
                ContextPtr={SetShowHideHandler=function() end,SetInputHandler=function() end},
                UIManager={PushModal=function() prompt=true end,PopModal=function() prompt=false end},
                print=function(msg)warning=msg end,
                UI={ExitGame=function()
                    attempts=attempts+1
                    if mode=="gameQueue" and attempts==1 then error("exit rejected",0) end
                    closed=closed+1
                end}
            }
            setmetatable(stock,{__index=_G})
            setfenv(assert(loadstring(read("/helper-tests/ExitConfirm.lua"))),stock)()
            local function confirm()
                open();assert(prompt)
                stock.Controls.Yes.click()
                assert(not prompt)
            end
            open();stock.Controls.No.click()
            assert(not prompt and closed==0)
            slot.queue.active={live=true}
            confirm();assert(attempts==0)
            slot.queue.active=nil
            confirm()
            if mode=="gameQueue" then
                assert(warning=="C5ML exit failed")
                assert(closed==0 and not slot.queue.exiting and table.concat(calls,",")=="1:5,0:8,0:9")
                confirm()
                assert(table.concat(calls,",")=="1:5,0:8,0:9,0:8")
            elseif queued then
                assert(warning=="C5ML queue handoff failed")
                assert(table.concat(calls,",")=="1:5,0:8")
            else
                assert(#calls==0)
            end
            assert(closed==1 and attempts==(mode=="gameQueue" and 2 or 1))
            if mode~="gameFailure" then confirm();assert(closed==1) end
            return
        end
        if mode=="workshop" then
            local earlier=slot.items.Sample6
            press("Close")
            additions[1]={id="Late",name="Late",target=7,version=1,enabled=8,api=1,problem="integrity",icon="Verified.dds"}
            press("Open");Controls.C5MLScroll:SetScrollValue(1)
            assert(Controls.C5MLToggle2.disabled and Controls.C5MLActivate.hidden)
            assert(Controls.C5MLIcon2.u==64)
            assert(Controls.C5MLState2.color=="Red_Black")
            assert(Controls.C5MLState2.text==(ru and "Файлы модуля изменены" or "Module files changed"))
            press("Close")
            additions[1].problem=nil
            press("Open");tick();tick()
            assert(not Controls.C5MLActivate.hidden and Controls.C5MLList.count==7 and Controls.C5MLScroll.scroll==1)
            assert(activations==0 and #slot.order==7 and not Controls.C5MLOn2.hidden)
            assert(Controls.C5MLIcon2.texture=="Verified.dds" and Controls.C5MLIcon2.u==0)
            press("Close");additions[1].icon="invalid";press("Open")
            assert(Controls.C5MLIcon2.texture=="C5MLPanel.dds" and Controls.C5MLIcon2.u==64)
            press("Close");additions[1].icon=nil;press("Open")
            assert(Controls.C5MLIcon2.u==64)
            press("Activate")
            assert(activations==1 and closed==0 and slot.items.Sample6==earlier)
            Controls.C5MLOverlay.hidden=true
            Controls.C5MLList=control();Controls.C5MLScroll=control()
            assert(loadstring(code))()
            assert(not Controls.C5MLOverlay.hidden and Controls.C5MLList.count==7 and Controls.C5MLScroll.scroll==1)
            assert(Controls.C5MLActivate.hidden and Controls.C5MLState2.text==(ru and "Работает" or "Running"))
            assert(Controls.C5MLState2.color=="Green_Chat")
            assert(#slot.order==7)
            press("Close")
            assert(loadstring(code))()
            assert(Controls.C5MLOverlay.hidden)
            return
        end
        if mode=="queued" then
            tick();press("Remove1");tick()
            assert(Controls.C5MLToggle1.hidden and not Controls.C5MLRestore1.hidden)
            press("Remove2");press("Close");press("Open")
            assert(closed==0 and not Controls.C5MLApply.hidden)
            assert(loadstring(code))()
            press("Open");press("Restore1")
            assert(not Controls.C5MLToggle1.hidden and Controls.C5MLRestore1.hidden)
            press("Apply")
            assert(closed==1 and table.concat(calls,",")=="0:1,1:5,2:5,1:7,0:8")
            return
        end
        tick()
        if background then
            assert(slot.queue.inventory and slot.queue.inventory.HostGuard)
            Controls.C5MLOpen.click()
        end
        tick()
        if mode=="hidden" or mode=="drain" then
            local e=slot.items.HostGuard
            slot.live=true
            e.enabled,e.state,e.module=true,"ready",{}
            local stops,opens=0,0
            local function stop()stops=stops+1;return stops<45 and 0 or 1 end
            e.stop=stop
            e.reopen=function()opens=opens+1;return {},stop end
            press("ModUpdate1")
            if mode=="hidden" then
                press("ModUpdate6");press("Close")
                for i=1,10 do tick() end
                assert(table.concat(calls,","):find("6:3",1,true) and stops==0)
                return
            end
            for i=1,42 do tick() end
            local s=slot.queue.states[slot.order[1]]
            assert(s.job and not s.job.live and e.state=="stopping")
            if ru then press("Undo") end
            for i=1,10 do tick() end
            if not ru then press("Undo") end
            assert(not s.job and e.state=="ready" and e.enabled and opens==1 and stops==45)
            return
        end
        if mode=="inventory" then
            local function change(list)
                press("Close")
                additions=list
                press("Open")
                for i=1,10 do tick() end
            end
            tick() -- startup network request in flight
            local known={id="Listed",name="Listed",version=1,api=1,target=7}
            local late={id="Late",name="Late",version=1,api=1,target=8}
            change({known,late})
            assert(table.concat(calls,",")=="0:1,0:2,0:16",table.concat(calls,","))
            change({})
            change({known})
            assert(table.concat(calls,",")=="0:1,0:2,0:16,0:16,0:16",table.concat(calls,","))
            local newer={id="Listed",name="Listed",version=2,api=1,target=7}
            change({newer})
            assert(#calls==6 and calls[6]=="0:16","known version change must stay local")
            known=newer
            local unknown={id="NewMod",name="New Mod",version=1,api=1,target=9}
            change({known,unknown}) -- one failed network lookup, then local fallback
            assert(calls[7]=="0:2" and calls[8]=="0:16" and #calls==8)
            change({known,unknown})
            change({known})
            change({known,unknown})
            assert(#calls==10 and calls[9]=="0:16" and calls[10]=="0:16")
            press("Refresh");tick()
            assert(#calls==11 and calls[11]=="0:2")
            return
        end
        if mode=="sequence" then
            local missing=ru and "Не установлен" or "Not installed"
            press("Remove1");press("Install")
            press("Toggle2");assert(not slot.items.NetSystemFixes.enabled)
            press("Remove2");press("Install")
            assert(table.concat(calls,",")=="0:1,1:5,1:13,2:5")
            tick()
            assert(Controls.C5MLName1.text=="Net System Fixes" and Controls.C5MLToggle2.hidden)
            assert(Controls.C5MLName2.text=="Host Guard" and Controls.C5MLVersion2.text=="v1.0.6" and Controls.C5MLState2.text==missing)
            assert(not Controls.C5MLModUpdate2.hidden and not Controls.C5MLModUpdate2.disabled)
            assert(Controls.C5MLClose.disabled and pending.target==2)
            tick()
            assert(Controls.C5MLName1.text=="Host Guard" and Controls.C5MLState1.text==missing)
            assert(Controls.C5MLName2.text=="Net System Fixes" and Controls.C5MLVersion2.text=="v0.2.0" and Controls.C5MLState2.text==missing)
            press("Close");press("Open")
            for i=1,5 do
                tick()
                assert(not Controls.C5MLRefresh.disabled and not Controls.C5MLModUpdate1.disabled and not Controls.C5MLModUpdate2.disabled)
            end
            assert(table.concat(calls,",")=="0:1,1:5,1:13,2:5,2:13,0:16,0:16")
            assert(Controls.C5MLIcon1.texture=="cached.dds" and Controls.C5MLIcon2.u==64)
            press("ModUpdate1")
            assert(calls[8]=="129:14" and calls[9]=="129:3")
            return
        end
        if mode=="reconnect" then
            assert(calls[1]=="0:1" and not Controls.C5MLRefresh.disabled and not Controls.C5MLRemoveLoader.disabled)
            press("Refresh");tick()
            assert(calls[2]=="0:2" and not Controls.C5MLRefresh.disabled)
            return
        end
        if mode=="cached" then
            assert(Controls.C5MLRefresh.disabled)
            assert(Controls.C5MLName1.text=="Host Guard" and Controls.C5MLVersion1.text=="v1.0.6" and calls[1]=="0:1")
            tick()
            assert(Controls.C5MLRefresh.disabled and calls[2]=="0:2")
            assert(Controls.C5MLIcon1.texture=="catalog.dds" and Controls.C5MLIcon1.u==0)
            tick()
            assert(not Controls.C5MLRefresh.disabled and slot.queue.offers.OtherMod)
            assert(Controls.C5MLIcon1.texture=="catalog.dds")
            press("Close");additions[1].icon="package.dds";press("Open")
            press("Refresh");tick();tick()
            assert(Controls.C5MLIcon1.texture=="package.dds" and Controls.C5MLIcon1.u==0)
            assert(#calls==3 and slot.queue.offers.NetSystemFixes and not Controls.C5MLRefresh.disabled)
            assert(Controls.C5MLName1.text=="Host Guard" and Controls.C5MLVersion1.text=="v1.0.6")
            return
        end
        if mode=="install" then
            local missing=ru and "Не установлен" or "Not installed"
            local inactive=ru and "Неактивен" or "Inactive"
            assert(Controls.C5MLName2.text=="Second Mod" and Controls.C5MLVersion2.text=="v1.0.0" and #slot.order==0)
            assert(Controls.C5MLState2.text==missing)
            assert(Controls.C5MLState2.color=="Beige_Black_Alpha" and Controls.C5MLModStatus2.color=="Beige_Black_Alpha")
            assert(Controls.C5MLToggle2.hidden and Controls.C5MLToggleLabel2.hidden and Controls.C5MLRemove2.hidden)
            assert(Controls.C5MLModUpdate2.x==764 and not Controls.C5MLModNotes2.hidden)
            assert(Controls.C5MLModNotesLabel2.text==(ru and "О моде" or "About"))
            press("ModNotes2");assert(Controls.C5MLInstall.hidden)
            assert(Controls.C5MLNotesBody.text==(ru and "Управляет лобби" or "Manages the lobby"))
            press("Dismiss")
            assert(Controls.C5MLModUpdate2.tip==(ru and "Установить и подписаться в Steam" or "Install and subscribe on Steam"))
            press("ModUpdate2")
            assert(Controls.C5MLNotes.hidden)
            assert(table.concat(calls,","):find("129:14",1,true))
            assert(not Controls.C5MLModUpdate1.tip:find("Steam",1,true))
            press("ModUpdate1")
            assert(Controls.C5MLNotes.hidden and table.concat(calls,","):find("130:4",1,true))
            assert(Controls.C5MLModStatus2.color=="Gold_Medal")
            assert(Controls.C5MLModStatus2.text:find("44%",1,true) and Controls.C5MLApply.hidden)
            assert(Controls.C5MLModUpdate2.x==764 and Controls.C5MLModNotes2.hidden)
            assert(Controls.C5MLRemoveLoader.disabled and Controls.C5MLOpen.text==caption)
            assert(Controls.C5MLState2.text==missing)
            tick()
            assert(Controls.C5MLModUpdate2.hidden and Controls.C5MLModStatus2.text==(ru and "Установка…" or "Installing…"))
            assert(Controls.C5MLClose.disabled and slot.prepareExit()=="busy" and not slot.queue.exiting)
            for i=1,12 do tick() end
            assert(Controls.C5MLState1.text==inactive and Controls.C5MLState2.text==inactive)
            assert(Controls.C5MLState1.color=="Gold_Medal" and Controls.C5MLState2.color=="Gold_Medal")
            assert(#slot.order==2 and #additions==2 and Controls.C5MLList.count==2)
            assert(slot.order[1].id=="SecondMod" and slot.order[2].id=="AnotherMod")
            assert(Controls.C5MLName1.text=="Another Mod" and Controls.C5MLName2.text=="Second Mod")
            assert(table.concat(calls,",")=="0:1,129:14,129:3,130:4,129:10,130:3,130:10,0:16",table.concat(calls,","))
            assert(Controls.C5MLApply.hidden and not Controls.C5MLActivate.hidden and not Controls.C5MLOn2.hidden)
            assert(activations==0 and closed==0)
            press("Remove1")
            assert(not Controls.C5MLApply.hidden and Controls.C5MLActivate.y==66)
            press("Restore1")
            assert(Controls.C5MLActivate.y==0 and Controls.C5MLApply.hidden)
            press("Activate")
            assert(activations==1 and closed==0 and Controls.C5MLActivate.hidden)
            Controls.C5MLOverlay.hidden=true
            assert(loadstring(code))()
            assert(not Controls.C5MLOverlay.hidden and Controls.C5MLState2.text==(ru and "Работает" or "Running"))
            press("Close")
            assert(slot.returnScroll==nil)
            return
        end
        if mode=="loader" then
            if offline then assert(Controls.C5MLList.count==0 and Controls.C5MLUpdate.hidden)
            else
                press("Update")
                assert(Controls.C5MLUpdateStatus.text:find("44%",1,true))
                tick();press("Update")
            end
            press("RemoveLoader")
            assert(Controls.C5MLNotesTitle.text==(ru and "Удалить Net Mod Loader?" or "Remove Net Mod Loader?"))
            assert(not Controls.C5MLNotesBody.text:find("Steam",1,true))
            assert(Controls.C5MLNotesBody.text:find(ru and "останутся на диске" or "stay on disk",1,true))
            assert(Controls.C5MLInstallLabel.text==(ru and "Удалить" or "Remove"))
            assert(ContextPtr.key(1,27) and Controls.C5MLNotes.hidden and Controls.C5MLApply.hidden)
            press("RemoveLoader");press("Install")
            assert(closed==0 and not Controls.C5MLRestoreLoader.hidden)
            if not offline then assert(Controls.C5MLModUpdate1.disabled);press("Remove1") end
            press("RestoreLoader")
            if not offline then assert(not Controls.C5MLApply.hidden);press("Undo") end
            assert(Controls.C5MLApply.hidden)
            press("RemoveLoader");press("Install");press("Apply")
            assert(closed==1 and calls[#calls]=="0:8")
            return
        end
        if mode=="offline" then
            assert(Controls.C5MLModUpdate1.hidden and Controls.C5MLRefresh.disabled)
            press("Remove1");press("Remove2")
            assert(Controls.C5MLToggle1.hidden and Controls.C5MLToggleLabel1.hidden and Controls.C5MLRemove1.hidden)
            assert(Controls.C5MLModStatus1.text:find(ru and "На удалении" or "Pending removal",1,true))
            local exit=read("/helper-tests/ExitConfirm.lua")
            assert(loadstring(exit) and loadstring(read("/helper-tests/GameMenu.lua")))
            local prompt,open=false,nil
            local stock={
                Controls={Yes=control(),No=control()},
                Events={UserRequestClose={Add=function(f) open=f end}},
                ContextPtr={SetShowHideHandler=function() end,SetInputHandler=function() end},
                UIManager={PushModal=function() prompt=true end,PopModal=function() prompt=false end}
            }
            setmetatable(stock,{__index=_G})
            setfenv(assert(loadstring(exit)),stock)()
            open();assert(prompt and closed==0)
            stock.Controls.No.click()
            assert(not prompt and closed==0 and #calls==2 and not Controls.C5MLApply.hidden)
            open();stock.Controls.Yes.click()
            assert(not prompt)
            assert(closed==1 and table.concat(calls,",")=="1:5,2:5,0:8")
            return
        end
        if mode=="toggle" then
            assert(Controls.C5MLState1.color=="Red_Black")
            assert(Controls.C5MLOn1.hidden and not Controls.C5MLOff1.hidden)
            Controls.C5MLScroll:SetScrollValue(0.7)
            press("Toggle1")
            assert(Controls.C5MLScroll.scroll==0.7 and not Controls.C5MLApply.hidden)
            assert(Controls.C5MLState1.color=="Gold_Medal")
            assert(prefs.Enabled_HostGuard=="1" and Controls.C5MLToggleLabel1.text==(ru and "Вкл" or "On"))
            press("Undo")
            assert(Controls.C5MLState1.color=="Red_Black")
            assert(prefs.Enabled_HostGuard=="0" and Controls.C5MLApply.hidden)
            press("Toggle1");press("Toggle1");assert(Controls.C5MLApply.hidden)
            press("Toggle1");press("Apply")
            assert(closed==1 and #calls==1)
            return
        end
        if mode=="count" then
            assert(Controls.C5MLOpen.text==caption.." (3)")
            local update=ru and "Обновить" or "Update"
            assert(Controls.C5MLUpdateLabel.text==update and Controls.C5MLModUpdateLabel1.text==update)
            assert(Controls.C5MLModNotes1.hidden)
            assert(Controls.C5MLState1.color=="Red_Black" and Controls.C5MLModStatus1.color=="Gold_Medal")
            assert(Controls.C5MLState2.color=="Green_Chat" and Controls.C5MLModStatus2.color=="Beige_Black_Alpha")
            Controls.C5MLScroll:SetScrollValue(1);press("ModUpdate6")
            assert(Controls.C5MLState6.color=="Green_Chat" and Controls.C5MLModStatus6.color=="Gold_Medal")
            assert(Controls.C5MLModStatus6.text==(ru and "Готов к обновлению" or "Ready to update"))
            Controls.C5MLScroll:SetScrollValue(0);press("ModUpdate1");press("Update")
            assert(Controls.C5MLOpen.text==caption.." (3)" and not Controls.C5MLModUpdate1.disabled)
            press("Apply")
            assert(closed==1 and table.concat(calls,",")=="0:1,6:4,1:4,1:3,0:4,0:8")
            return
        end
        if mode=="cancel" then
            press("ModUpdate1");press("ModUpdate1");tick()
            assert(Controls.C5MLApply.hidden and not Controls.C5MLRemove1.hidden and closed==0)
            press("Remove1");press("Restore1")
            assert(Controls.C5MLApply.hidden and not Controls.C5MLModUpdate1.hidden)
            return
        end
        if mode=="refresh" then
            assert(Controls.C5MLModStatus1.text==(ru and "Нет выпуска" or "No release"))
            press("Refresh");tick()
            assert(Controls.C5MLOpen.text==caption.." (2)" and #calls==2)
            return
        end
        if mode=="unavailable" then
            assert(Controls.C5MLModStatus1.color=="Red_Black")
            assert(Controls.C5MLModUpdate1.hidden and not Controls.C5MLRefresh.disabled)
            press("Remove1");press("Undo");assert(Controls.C5MLApply.hidden)
            return
        end
        if mode=="current" then
            assert(Controls.C5MLTitleStack1.anchored and Controls.C5MLVersion1.hidden==false)
            assert(Controls.C5MLName1.text=="Host Guard" and Controls.C5MLVersion1.text=="v1.0.0" and Controls.C5MLOpen.text==caption)
            return
        end
        assert(mode=="offers" and Controls.C5MLOpen.text==caption.." (1)")
        assert(Controls.C5MLName6.text=="Sample6" and Controls.C5MLName7.text=="Other Mod")
        assert(Controls.C5MLList.count==11 and Controls.C5MLToggle11.hidden)
        assert(Controls.C5MLIcon1.u==64 and Controls.C5MLIcon1.v==0)
        assert(Controls.C5MLIcon11.u==64 and Controls.C5MLIcon11.v==0)
        assert(Controls.C5MLState11.color=="Beige_Black_Alpha" and Controls.C5MLModStatus11.color=="Beige_Black_Alpha")
        assert(Controls.C5MLModUpdate11.x==764 and not Controls.C5MLModNotes11.hidden)
        Controls.C5MLScroll:SetScrollValue(1)
        press("Refresh");tick()
        assert(Controls.C5MLList.count==6 and Controls.C5MLRow7.hidden and Controls.C5MLRow11.hidden)
        assert(Controls.C5MLScroll.scroll==1 and not Controls.C5MLToggle6.hidden and not Controls.C5MLRemove6.hidden)
        assert(Controls.C5MLModNotes6.hidden and Controls.C5MLModUpdate6.x==586)
    end
end
run(false,false,"install","de_DE")
run(true,false,"current","ru-RU")
for _,ru in ipairs({true,false}) do
    run(ru,false,"hidden")
    run(ru,false,"drain")
    run(ru,false,"hookChoice")
    run(ru,true,"gameExit")
    run(ru,true,"gameQueue")
    run(ru,true,"gameFailure")
    run(ru,true,"loader")
    for _,mode in ipairs({"compatibility","inventory","sequence","reconnect","cached","offline","queued","toggle","cancel","loader","count","refresh","current","unavailable","install","workshop","offers"}) do
        run(ru,mode=="offline",mode)
    end
end
return "PASS RU/EN compatibility badges, Workshop discovery, integrity errors, scroll restoration, live batch install, updates, queued removal, undo, toggle, progress, mid-download exit, in-game exit after menu teardown, stock exit, loader warning, dynamic rows, icons, refresh"
