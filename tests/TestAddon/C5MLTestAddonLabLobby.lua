local request=PopupPriority["__Civ5ModLoader_12b7b28e_4384_4337_bdca_855387c8b75e_attach"]
if not request or request.kind~="Lobby" then return end
local entry=request.entry
local lab=entry.module
local action={}
local ru=Locale.GetCurrentLanguage().Type=="ru_RU"
local function tr(r,e) if ru then return r else return e end end
local function report(event,text)
    local present=lab.present()
    print("C5ML TestAddonLab "..event.." present="..tostring(present))
    Controls.LabResult:SetText(text)
    Controls.LabPowerLabel:SetText(lab.current and tr("Выгрузить DLL","Unload DLL") or tr("Загрузить DLL","Load DLL"))
    Controls.LabPower:SetDisabled(not lab.current and present~=0)
    Controls.LabPing:SetDisabled(not lab.current)
end
local function ping()
    if not lab.current then return end
    local n=lab.current.Ping()
    if not n or lab.present()~=1 then
        report("ping-error",tr("Ошибка ответа DLL","DLL check failed"))
        return
    end
    report("ping="..tostring(n),tr("DLL загружена. Ответ №","DLL loaded. Reply #")..tostring(n))
end
local function power()
    if lab.current then
        local old=lab.current
        lab.current=nil
        old.Stop()
        if lab.present()==0 and old.Ping()==nil then
            report("stopped",tr("DLL выгружена","DLL unloaded"))
        else
            report("still-loaded",tr("DLL осталась в памяти","DLL still loaded"))
        end
    elseif lab.present()~=0 then
        report("busy",tr("DLL уже используется","DLL already in use"))
    else
        local instance=lab.start()
        if not instance or instance.TestAddonVersion()~=1 then
            if instance then instance.Stop() end
            report("failed",tr("Ошибка загрузки DLL","DLL load failed"))
            return
        end
        lab.current=instance
        ping()
    end
end
local function open()
    if not entry.enabled or entry.state~="ready" then return end
    if lab.current then ping() else power() end
    Controls.LabMessage:SetHide(false)
end
local function close()
    Controls.LabMessage:SetHide(true)
end
local function reset()
    close()
    if action.LabButton then action.LabButton:SetHide(true) end
end
local function refresh(stack)
    if not action.LabButton then
        ContextPtr:BuildInstanceForControl("LabAction",action,stack)
        action.LabButton:RegisterCallback(Mouse.eLClick,open)
        Controls.LabPower:RegisterCallback(Mouse.eLClick,power)
        Controls.LabPing:RegisterCallback(Mouse.eLClick,ping)
        Controls.LabClose:RegisterCallback(Mouse.eLClick,close)
        Controls.LabPingLabel:SetText(tr("Проверить","Check"))
        Controls.LabCloseLabel:SetText(tr("Закрыть","Close"))
        print("C5ML TestAddonLab attached present="..tostring(lab.present()))
    end
    action.LabButton:SetHide(not entry.enabled or entry.state~="ready" or not Matchmaking.IsHost() or not PreGame.IsInternetGame())
    stack:CalculateSize()
    stack:ReprocessAnchoring()
end
local function input(msg,key)
    if not Controls.LabMessage:IsHidden() and msg==KeyEvents.KeyDown and key==Keys.VK_ESCAPE then
        close()
        return true
    end
    return false
end
request.events={refresh=refresh,reset=reset,suspend=reset,leave=reset,input=input}
