local request=PopupPriority["__Civ5ModLoader_12b7b28e_4384_4337_bdca_855387c8b75e_attach"]
if not request or request.kind~="Lobby" then return end
local entry=request.entry
local action={}
local function close()
    Controls.TestAddonMessage:SetHide(true)
end
local function reset()
    close()
    if action.TestAddonButton then action.TestAddonButton:SetHide(true) end
end
local function click()
    if entry.state~="ready" or not entry.enabled then return end
    local ok,count=pcall(entry.module.Ping)
    local success=ok and type(count)=="number" and count>0
    local ru=Locale.GetCurrentLanguage().Type=="ru_RU"
    local message=success and (ru and "Тестовый мод работает" or "Test Addon is working")
        or (ru and "Ошибка проверки DLL" or "DLL check failed")
    Controls.TestAddonResult:SetText(message)
    Controls.TestAddonMessage:SetHide(false)
    print("C5ML TestAddon ping="..tostring(success and count or "error"))
end
local function refresh(stack)
    if not action.TestAddonButton then
        ContextPtr:BuildInstanceForControl("TestAddonAction",action,stack)
        action.TestAddonButton:RegisterCallback(Mouse.eLClick,click)
        Controls.TestAddonClose:RegisterCallback(Mouse.eLClick,close)
        print("C5ML TestAddon lobby=attached")
    end
    action.TestAddonButton:SetHide(not entry.enabled or entry.state~="ready" or not Matchmaking.IsHost() or not PreGame.IsInternetGame())
    stack:CalculateSize()
    stack:ReprocessAnchoring()
end
local function input(msg,key)
    if not Controls.TestAddonMessage:IsHidden() and msg==KeyEvents.KeyDown and key==Keys.VK_ESCAPE then
        close()
        return true
    end
    return false
end
request.events={refresh=refresh,reset=reset,suspend=reset,leave=reset,input=input}
