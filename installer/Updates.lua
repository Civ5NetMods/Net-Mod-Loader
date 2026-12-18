    -- All network and signature work is outside the UI thread.
    local query=session and session.update
    local configured=@CONFIGURED@
    local state,elapsed,started,exiting,details=0,0,false,false,false
    local latest,summary="",""
    local downloading=false
    local function dialog(open,confirm)
        details=open
        Controls.C5MLNotes:SetHide(not open)
        if open then
            Controls.C5MLInstall:SetHide(not confirm)
            Controls.C5MLDismissLabel:SetText(confirm and tr("Позже","Later") or tr("Назад","Back"))
            Controls.C5MLNotesTitle:SetText(confirm and tr("Обновление готово к установке","Ready to install")
                or (tr("Что нового в ","Changes in ")..latest))
            Controls.C5MLNotesBody:SetText(confirm and tr("Для установки обновления необходимо закрыть игру.","The game needs to close to install the update.") or summary)
        end
    end
    local function refresh(op)
        local ok,s=pcall(query,op)
        if not ok or type(s)~="table" then s={state=5} end
        state=s.state
        latest=s.version or ""
        summary=(ru and s.notesRu or s.notes) or ""
        local available=state==2 or state==3
        Controls.C5MLOpen:SetText(caption..(available and " (!)" or ""))
        Controls.C5MLChanges:SetHide(not available)
        Controls.C5MLUpdate:SetDisabled(state==0 or state==6 or state==4)
        local msg=tr("Проверка не удалась","Update unavailable")
        local action=tr("Повторить","Retry")
        if state==0 then
            msg=s.op==3 and (tr("Скачивание","Downloading").."  "..tostring(s.progress).."%")
                or s.op==4 and tr("Запуск установщика…","Starting setup…")
                or tr("Проверяем обновления…","Checking for updates…")
            action=tr("Подождите","Please wait")
        elseif state==1 then
            msg=tr("Актуальная версия","Up to date")
            action=tr("Проверить","Check for updates")
        elseif state==2 then
            msg=tr("Доступна версия ","Version available: ")..latest
            action=tr("Скачать","Download")
        elseif state==3 then
            msg=tr("Загружена v","Downloaded v")..latest
            action=tr("Обновить и выйти","Update and exit")
        elseif state==4 then
            msg=tr("Закрываем игру…","Closing game…")
            if exiting then
                exiting=false
                local closed=pcall(UI.ExitGame)
                if not closed then msg=tr("Закройте игру через главное меню","Exit via the main menu") end
            end
        elseif state==6 then
            msg=tr("Работает","Running")
            action=tr("Нет источника","No update source")
        elseif state==7 then
            msg=tr("Ошибка проверки файла","Verification failed")
        elseif s.op==nil or s.op==0 then
            msg=tr("Не удалось обновить загрузчик","Could not update loader")
        end
        if state~=0 then
            if state==3 and downloading and visible then dialog(true,true) end
            exiting=false
            downloading=false
        end
        Controls.C5MLClose:SetDisabled(exiting)
        Controls.C5MLUpdateStatus:SetText(msg)
        Controls.C5MLUpdateLabel:SetText(action)
    end
    Controls.C5MLLoaderName:SetText("Civ5 Mod Loader  v@VERSION@")
    Controls.C5MLCurrent:SetText(tr("Статус","Status"))
    Controls.C5MLAfter:SetText(tr("Управление","Actions"))
    Controls.C5MLChangesLabel:SetText(tr("Список изменений","Release notes"))
    Controls.C5MLDismissLabel:SetText(tr("Назад","Back"))
    Controls.C5MLChanges:SetHide(true)
    click(Controls.C5MLChanges,function() dialog(true) end)
    click(Controls.C5MLDismiss,function() dialog(false) end)
    Controls.C5MLInstallLabel:SetText(tr("Обновить и выйти","Update and exit"))
    click(Controls.C5MLInstall,function()
        if state~=3 or not details then return end
        dialog(false)
        exiting=true
        refresh(4)
    end)
    click(Controls.C5MLUpdate,function()
        if state==0 or state==4 or state==6 or details then return end
        downloading=state==2
        exiting=state==3
        refresh(exiting and 4 or state==2 and 3 or 2)
    end)
    if configured and type(query)=="function" then
        Controls.C5MLUpdateStatus:SetText(tr("Проверяем обновления…","Checking for updates…"))
        Controls.C5MLUpdate:SetDisabled(true)
        Controls.C5MLUpdateLabel:SetText(tr("Проверка…","Checking…"))
        ContextPtr:SetUpdate(function(delta)
            elapsed=elapsed+delta
            if elapsed<(started and 0.25 or 1.5) then return end
            elapsed=0
            if not started then started=true;refresh(1)
            elseif state==0 then refresh(0) end
        end)
    else
        query=function() return {state=configured and 5 or 6} end
        refresh(0)
        Controls.C5MLUpdate:SetDisabled(true)
        Controls.C5MLUpdateLabel:SetText(tr("Проверить","Check for updates"))
        Controls.C5MLUpdate:SetToolTipString(configured and tr("Служба обновления недоступна","Updater unavailable")
            or tr("Источник обновлений не настроен","Update source not configured"))
    end
