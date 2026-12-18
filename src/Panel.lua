local function bind()
    if not Controls.C5MLOpen then log("panel=missing"); return end
    local ok,lang = pcall(function() return Locale.GetCurrentLanguage().Type end)
    local ru = not ok or not lang or tostring(lang):lower():find("ru") ~= nil
    local function tr(r,e) if ru then return r else return e end end
    local labels = {
        incompatible=tr("Версия игры не поддерживается","Unsupported game version"),
        catalog=tr("Ошибка чтения папки MODS","Cannot read MODS"),
        integrity=tr("Файлы модуля изменены","Module files changed"),
        api=tr("Обновите загрузчик","Update loader"),
        path=tr("Путь не поддерживается","Unsupported path"),
        duplicate=tr("Две копии одной версии","Duplicate version"),
        ready=tr("Работает","Running"), off=tr("Выключен","Off"),
        pending=tr("Загружается","Loading"), storage=tr("Ошибка настроек","Settings error"),
        missing=tr("Нет служебного мода","Helper missing"),
        version=tr("Обновите загрузчик","Update loader"),
        busy=tr("Есть активные моды","Other mods active"),
        cleanup=tr("Сбой деактивации","Deactivation failed"),
        handoff=tr("Нет связи с модулем","Module unavailable"),
        skipped=tr("Загрузка пропущена","Skipped"),
        conflict=tr("Конфликт версий","Version conflict"),
        unsupported=tr("Нет поддержки","Unsupported"),
        dll=tr("Ошибка DLL","DLL error"), network=tr("Сеть недоступна","Network unavailable"),
        error=tr("Ошибка загрузки","Load error")
    }
    local page,rows = 1,@ROWS@
    -- Only the panel includes offers. Session order is reserved for installed modules.
    local installed = catalog
    local catalog = {}
    for i,spec in ipairs(installed) do catalog[i]=spec end
    local pages = 1
    local visible = false
    local function entry(spec)
        return session and session.items[spec.id] or {state=status}
    end
    local renderUpdates,changing
    local function switchesChanged()
        for _,s in ipairs(installed) do
            local e=entry(s)
            if e.next~=nil and e.next~=e.enabled then return true end
        end
        return false
    end
    local function render()
        pages = math.max(1,math.ceil(#catalog/rows))
        page = math.min(page,pages)
        Controls.C5MLPrev:SetHide(pages == 1)
        Controls.C5MLPage:SetHide(pages == 1)
        Controls.C5MLNext:SetHide(pages == 1)
        local changed = switchesChanged()
        Controls.C5MLPage:SetText(page.." / "..pages)
        Controls.C5MLPrev:SetDisabled(page == 1)
        Controls.C5MLNext:SetDisabled(page == pages)
        local rejected=session and (session.rejected or 0)>0
        Controls.C5MLFooter:SetText(status~="done" and (labels[status] or labels.error)
            or rejected and tr("Есть модули без действительной подписи","Some module signatures are invalid")
            or #catalog == 0 and tr("Другие модули не установлены","No other modules installed")
            or changed and tr("Перезапустите игру, чтобы применить изменения.","Restart the game to apply changes.")
            or "")
        for i=1,rows do
            local spec = catalog[(page-1)*rows+i]
            Controls["C5MLRow"..i]:SetHide(not spec)
            if spec then
                Controls["C5MLToggle"..i]:SetHide(spec.offer==true)
                Controls["C5MLToggleLabel"..i]:SetHide(spec.offer==true)
                Controls["C5MLRemove"..i]:SetHide(spec.offer==true)
            end
            if spec and not spec.offer then
                local e = entry(spec)
                local on = e.next
                if on == nil then on = e.enabled end
                Controls["C5MLName"..i]:SetText(spec.name.."  v"..tostring(spec.version))
                Controls["C5MLState"..i]:SetText(labels[e.state] or labels.error)
                Controls["C5MLToggle"..i]:SetDisabled(not session or e.locked==true)
                Controls["C5MLOn"..i]:SetHide(not on)
                Controls["C5MLOff"..i]:SetHide(not not on)
                Controls["C5MLToggleLabel"..i]:SetText(on and tr("Вкл","On") or tr("Выкл","Off"))
                Controls["C5MLToggle"..i]:SetToolTipString(on and tr("Выключить","Disable") or tr("Включить","Enable"))
            end
        end
        if renderUpdates then renderUpdates() end
    end
    local function setSwitch(spec,on)
        local e=entry(spec)
        local saved,result = pcall(function()
            local db = settings()
            db.SetValue("Enabled_"..spec.id, on and "1" or "0")
            return preference(db,spec) == on
        end)
        if saved and result then e.next=on;return true end
        return false
    end
    local function toggle(i)
        local spec=catalog[(page-1)*rows+i]
        if not spec or spec.offer or not session or (changing and changing(spec)) then return end
        local e=entry(spec)
        if e.locked then return end
        local on=e.next
        if on==nil then on=e.enabled end
        if setSwitch(spec,not on) then render()
        else Controls.C5MLFooter:SetText(tr("Не удалось сохранить настройку.","Could not save setting.")) end
    end
    local function show(value)
        visible = value
        Controls.C5MLOverlay:SetHide(not value)
        if value then render() end
    end
    local function click(button,fn) button:RegisterCallback(Mouse.eLClick,fn) end
    local caption = tr("Сетевые модификации","Multiplayer Mods")
    Controls.C5MLOpen:SetText(caption)
    Controls.C5MLTitle:SetText(tr("Сетевые модификации от Civ5NetMods","Multiplayer Mods by Civ5NetMods"))
    Controls.C5MLCloseLabel:SetText(tr("Назад","Back"))
    Controls.C5MLCurrent:SetText(tr("Сейчас","Current"))
    Controls.C5MLAfter:SetText(tr("Статус","Status"))
    Controls.C5MLHeading:SetText(tr("Модуль","Module"))
    click(Controls.C5MLOpen,function() show(true) end)
    click(Controls.C5MLClose,function() show(false) end)
    click(Controls.C5MLPrev,function() page=math.max(1,page-1); render() end)
    click(Controls.C5MLNext,function() page=math.min(pages,page+1); render() end)
    for i=1,rows do
        local row=i
        click(Controls["C5MLToggle"..i],function() toggle(row) end)
    end
    ContextPtr:SetInputHandler(function(msg,code)
        if visible and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then show(false); return true end
        return false
    end)
    Controls.C5MLOpen:SetHide(false)
end
if not pcall(bind) then log("panel=error") end
