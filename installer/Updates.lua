    local query=session and session.update
    local configured=@CONFIGURED@
    local loader={name="Net Mod Loader",target=0,version="@VERSION@"}
    local available=type(query)=="function" and type(ContextPtr.SetUpdate)=="function"
    local states={}
    local initial=available and configured
    local active,requested,details,exiting=nil,nil,nil,false
    local elapsed,started=0,false
    local function init(spec)
        local e=spec~=loader and entry(spec)
        local managed=available and spec.target~=nil and (spec==loader or spec.target>0)
            and (not e or e.state~="duplicate")
        local s={spec=spec,managed=managed,state=managed and configured and 0 or 6}
        states[spec]=s
    end
    init(loader)
    for _,spec in ipairs(catalog) do init(spec) end
    local function at(i) return states[catalog[(page-1)*rows+i]] end
    local function hasUpdate(s) return s.state==2 or s.state==3 end
    local function removal(op) return op==5 or op==6 end
    local function fields(s)
        local mod=s.spec~=loader
        if s.state==0 then
            local msg=tr("Проверяем…","Checking…")
            if s.op==3 then msg=tr("Скачивание","Downloading").."  "..tostring(s.progress or 0).."%"
            elseif s.op==4 or removal(s.op) then msg=tr("Подготовка…","Preparing…") end
            return msg,tr("Ждите","Wait")
        elseif s.state==1 then return tr("Актуальная версия","Up to date"),tr("Проверить","Check")
        elseif s.state==2 then return tr("Доступна v","Available v")..s.version,tr("Скачать","Download")
        elseif s.state==3 then return tr("Загружена v","Downloaded v")..s.version,
            mod and tr("Обновить","Update") or tr("Обновить и выйти","Update and exit")
        elseif s.state==4 then return tr("Закрываем игру…","Closing game…"),tr("Ждите","Wait")
        elseif s.state==6 then return mod and "" or tr("Работает","Running"),tr("Проверить","Check")
        elseif s.state==9 then return tr("Нет выпуска","No release"),tr("Проверить","Check")
        elseif s.state==8 then return tr("Закройте вторую игру","Close other game"),tr("Повторить","Retry")
        elseif removal(s.op) then return tr("Не удалось удалить","Removal failed"),tr("Проверить","Check")
        elseif s.state==7 then return tr("Ошибка проверки","Verification failed"),tr("Повторить","Retry")
        else return tr("Ошибка обновления","Update unavailable"),tr("Повторить","Retry") end
    end
    local function closing()
        local pending=requested or active
        return exiting or (pending~=nil and (pending.op==4 or removal(pending.op)))
    end
    local function draw(s,statusLabel,actionLabel,button,notes)
        local msg,action=fields(s)
        statusLabel:SetText(msg)
        actionLabel:SetText(action)
        button:SetDisabled(not configured or active~=nil or closing() or requested~=nil or s.state==0 or s.state==6 or s.state==4)
        button:SetToolTipString(s.state==6 and tr("Источник обновлений не настроен","No update source") or msg)
        notes:SetHide(not hasUpdate(s))
    end
    renderUpdates=function()
        local count=0
        for _,s in pairs(states) do
            if hasUpdate(s) or (s.state==0 and s.op==3) then count=count+1 end
        end
        Controls.C5MLOpen:SetText(caption..(count>0 and " ("..count..")" or ""))
        draw(states[loader],Controls.C5MLUpdateStatus,Controls.C5MLUpdateLabel,Controls.C5MLUpdate,Controls.C5MLChanges)
        Controls.C5MLRemoveLoader:SetDisabled(not available or closing() or requested~=nil or active==states[loader])
        Controls.C5MLClose:SetDisabled(closing())
        for i=1,rows do
            local s=at(i)
            if s then
                Controls["C5MLName"..i]:SetText(s.spec.name.."  v"..tostring(s.spec.releaseVersion or s.spec.version))
                draw(s,Controls["C5MLModStatus"..i],Controls["C5MLModUpdateLabel"..i],
                    Controls["C5MLModUpdate"..i],Controls["C5MLModNotes"..i])
                Controls["C5MLRemove"..i]:SetDisabled(not s.managed or closing() or requested~=nil or active==s)
            end
        end
    end
    local function dismiss()
        details=nil
        Controls.C5MLNotes:SetHide(true)
    end
    local function dialog(s,op)
        if closing() or details then return end
        details={item=s,op=op}
        local spec=s.spec
        local title=spec.name.."  v"..(s.version or tostring(spec.releaseVersion or spec.version))
        local body=(ru and s.notesRu or s.notes) or ""
        if op==6 then
            title=tr("Удалить Net Mod Loader?","Remove Net Mod Loader?")
            body=tr("Игра закроется. Загрузчик будет удалён из этой копии игры. Сетевые моды останутся на диске, но не будут работать в этой копии до повторной установки загрузчика. Все настройки и пользовательские данные сохранятся.",
                "The game will close. Net Mod Loader will be removed from this installation. Multiplayer mods will stay on disk but will stop working here until you reinstall the loader. All settings and user data will be kept.")
        elseif op==5 then
            title=tr("Удалить ","Remove ")..spec.name.."  v"..tostring(spec.releaseVersion or spec.version).."?"
            body=tr("Игра закроется. Мод будет удалён из общей папки MODS для всех копий игры. Резервная копия мода, настройки, баны и история ников сохранятся.",
                "The game will close. This removes the mod from the shared MODS folder for all installations. A backup, settings, bans and nickname history will be kept.")
        elseif op==4 then
            body=tr("Для установки обновления игра закроется.","The game will close to install the update.")
            if spec~=loader then body=body..tr(" Настройки, баны и история ников сохранятся."," Settings, bans and nickname history will be kept.") end
        end
        Controls.C5MLNotesTitle:SetText(title)
        Controls.C5MLNotesBody:SetText(body)
        Controls.C5MLInstall:SetHide(not op)
        Controls.C5MLInstallLabel:SetText(removal(op) and tr("Удалить и выйти","Remove and exit") or tr("Обновить и выйти","Update and exit"))
        Controls.C5MLDismissLabel:SetText(removal(op) and tr("Отмена","Cancel") or op==4 and tr("Позже","Later") or tr("Назад","Back"))
        Controls.C5MLNotes:SetHide(false)
    end
    local function request(s,op)
        if not s or not s.managed or requested or closing() or active==s then return end
        s.op=op
        s.state=0
        requested=s
        started=true
        if op==2 then
            initial=false
            for _,item in pairs(states) do
                if item.managed then item.state=0;item.op=op end
            end
        end
        renderUpdates()
    end
    local function poll(s,op)
        local ok,x=pcall(query,op,s.spec.target)
        if not ok or type(x)~="table" or (x.target and x.target~=s.spec.target) then x={state=5} end
        if s.op==1 or s.op==2 then
            if x.state==0 then return end
            active=nil
            for spec,item in pairs(states) do
                if item.managed and item~=requested then
                    local row=x.items and x.items[spec.target]
                    item.state=row and row.state or (x.state==7 and 7 or 5)
                    item.version=row and row.version
                    if item.state==1 and item.version and item.version~="" then spec.releaseVersion=item.version end
                    item.notes,item.notesRu=row and row.notes,row and row.notesRu
                    item.op=nil
                end
            end
        else
            s.state=x.state or 5
            s.progress=x.progress
            if s.state~=0 then
                active=nil
                s.version=x.version
                s.notes,s.notesRu=x.notes,x.notesRu
                if s.state==4 and (s.op==4 or removal(s.op)) then
                    exiting=true
                    if not pcall(UI.ExitGame) then Controls.C5MLFooter:SetText(tr("Закройте игру через главное меню","Exit via the main menu")) end
                elseif s.state==3 and s.op==3 and visible and not details and not requested then
                    dialog(s,4)
                end
            end
        end
        renderUpdates()
    end
    local function advance()
        if active or exiting or details then return end
        local s=requested
        if s then requested=nil
        elseif initial then initial=false;s=states[loader];s.op=1 end
        if s then active=s;poll(s,s.op) end
    end
    local function action(s)
        if not configured or active or not s or details or s.state==6 or s.state==0 or closing() or requested then return end
        if s.state==3 and s.spec~=loader then dialog(s,4);return end
        if hasUpdate(s) then request(s,s.state==3 and 4 or 3)
        else request(states[loader],2) end
        advance()
    end
    Controls.C5MLLoaderName:SetText(loader.name.."  v"..loader.version)
    Controls.C5MLCurrent:SetText(tr("Статус","Status"))
    Controls.C5MLAfter:SetText(tr("Управление","Actions"))
    Controls.C5MLChangesLabel:SetText(tr("Новое","Notes"))
    Controls.C5MLRemoveLoaderLabel:SetText(tr("Удалить","Remove"))
    click(Controls.C5MLRemoveLoader,function()
        local s=states[loader]
        if s.managed and active~=s and not requested then dialog(s,6) end
    end)
    click(Controls.C5MLChanges,function() dialog(states[loader]) end)
    click(Controls.C5MLDismiss,dismiss)
    click(Controls.C5MLInstall,function()
        if not details or not details.op then return end
        local d=details
        dismiss()
        request(d.item,d.op)
        advance()
    end)
    click(Controls.C5MLUpdate,function() action(states[loader]) end)
    for i=1,rows do
        local row=i
        Controls["C5MLModNotesLabel"..row]:SetText(tr("Новое","Notes"))
        Controls["C5MLRemoveLabel"..row]:SetText(tr("Удалить","Remove"))
        click(Controls["C5MLModNotes"..row],function()
            local s=at(row)
            if s and hasUpdate(s) and not details then dialog(s) end
        end)
        click(Controls["C5MLModUpdate"..row],function() action(at(row)) end)
        click(Controls["C5MLRemove"..row],function()
            local s=at(row)
            if s and s.managed and active~=s and not requested then dialog(s,5) end
        end)
    end
    renderUpdates()
    if available then
        ContextPtr:SetUpdate(function(delta)
            elapsed=elapsed+delta
            if exiting or elapsed<(started and 0.25 or 1.5) then return end
            elapsed=0
            started=true
            if active then poll(active,0) else advance() end
        end)
    end
