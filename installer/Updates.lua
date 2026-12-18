    local query=session and session.update
    local configured=@CONFIGURED@
    local available=type(query)=="function" and type(ContextPtr.SetUpdate)=="function"
    -- Session data outlives the overlay and can be rebound after returning from a game.
    local q=session and session.queue
    if not q then
        q={loader={name="Net Mod Loader",target=0,version="@VERSION@"},states={},offers={},
           initial=available and configured,serial=0}
        if session then session.queue=q end
    end
    local loader,states=q.loader,q.states
    local details,elapsed,started=nil,0,false
    local function init(spec)
        if states[spec] then return end
        local e=spec~=loader and entry(spec)
        local managed=available and spec.target~=nil and (spec==loader or spec.target>0) and (not e or e.state~="duplicate")
        states[spec]={spec=spec,managed=managed,state=managed and configured and 0 or 6}
    end
    init(loader)
    for _,spec in ipairs(installed) do init(spec) end
    local function rebuild()
        for i=#catalog,#installed+1,-1 do catalog[i]=nil end
        local list={}
        for _,spec in pairs(q.offers) do list[#list+1]=spec end
        table.sort(list,function(a,b) return a.id<b.id end)
        for _,spec in ipairs(list) do catalog[#catalog+1]=spec end
    end
    local function syncOffers(items)
        local nextOffers={}
        for target,row in pairs(items or {}) do
            if row.id and not session.items[row.id] then
                local spec=q.offers[row.id] or {id=row.id,name=row.id:gsub("([a-z0-9])([A-Z])","%1 %2"),offer=true}
                spec.target=target
                nextOffers[row.id]=spec
                init(spec)
            end
        end
        for id,spec in pairs(q.offers) do
            if not nextOffers[id] then
                if states[spec].job then nextOffers[id]=spec else states[spec]=nil end
            end
        end
        q.offers=nextOffers
        rebuild()
    end
    rebuild()
    local function at(i) return states[catalog[(page-1)*rows+i]] end
    local function hasUpdate(s) return s.state==2 or s.state==3 end
    local function removing(s) return s.job and s.job.op~=4 end
    local function closing() return q.exiting==true end
    changing=function(spec) return closing() or details or removing(states[spec]) end
    local function pending()
        local count,downloads=0,0
        for _,s in pairs(states) do
            if s.job then
                count=count+1
                if s.job.op==4 then downloads=downloads+1 end
            end
        end
        return count,downloads
    end
    local function fields(s)
        local j=s.job
        if removing(s) then return tr("[COLOR_NEGATIVE_TEXT]На удалении[ENDCOLOR]","[COLOR_NEGATIVE_TEXT]Pending removal[ENDCOLOR]") end
        if j then
            local cancel=tr("Отменить","Cancel")
            if j.ready then
                return s.spec.offer and tr("Ожидает перезагрузки","Waiting for restart") or tr("Готов к обновлению","Ready to update"),cancel
            elseif j.failed then return tr("Повтор при выходе","Retry on exit"),cancel
            elseif j.progress then return tr("Скачивание ","Downloading ")..j.progress.."%",cancel
            else return tr("Ожидает скачивания","Waiting to download"),cancel end
        end
        if s.state==0 then return tr("Проверяем…","Checking…")
        elseif s.state==1 then return tr("Актуальная версия","Up to date")
        elseif hasUpdate(s) then
            if s.spec.offer then return tr("Версия v","Version v")..s.version,tr("Установить","Install") end
            return tr("Доступна v","Available v")..s.version,tr("Обновить","Update")
        elseif s.state==6 then return s.spec==loader and tr("Работает","Running") or ""
        elseif s.state==9 then return tr("Нет выпуска","No release")
        elseif s.state==7 then return tr("Ошибка проверки","Verification failed")
        else return tr("Ошибка обновления","Update unavailable") end
    end
    local function draw(s,status,button,label,remove,restore,downloads)
        local msg,action=fields(s)
        local gone=removing(s) and true or false
        local blocked=removing(states[loader]) or (q.active and q.active.check)
        status:SetText(msg)
        label:SetText(action or "")
        button:SetHide(not action)
        button:SetDisabled(closing() or not action or (not s.job and (not configured or blocked or false)))
        button:SetToolTipString(s.job and msg or tr("Применится при выходе из игры","Applies when you exit the game"))
        remove:SetHide(s.spec.offer==true or s.job~=nil)
        local conflict=s.spec==loader and downloads>0
        remove:SetDisabled(not s.managed or closing() or conflict)
        remove:SetToolTipString(conflict and tr("Сначала отмените установки и обновления","Cancel pending installs and updates first") or
            tr("Добавить в очередь на удаление","Queue for removal"))
        restore:SetHide(not gone)
        restore:SetDisabled(closing())
    end
    renderUpdates=function()
        local count=0
        for spec,s in pairs(states) do
            if not spec.offer and not removing(s) and (s.job or hasUpdate(s)) then count=count+1 end
        end
        local jobs,downloads=pending()
        local changed=jobs>0 or switchesChanged()
        Controls.C5MLOpen:SetText(caption..(count>0 and " ("..count..")" or ""))
        local checking=q.refresh or (q.active and q.active.check)
        Controls.C5MLRefreshLabel:SetText(checking and tr("Проверяем…","Checking…") or tr("Обновить список","Refresh list"))
        Controls.C5MLRefresh:SetDisabled(not available or not configured or checking or closing() or false)
        Controls.C5MLApply:SetHide(not changed)
        Controls.C5MLUndo:SetHide(not changed)
        Controls.C5MLApply:SetDisabled(closing() or false)
        Controls.C5MLUndo:SetDisabled(closing() or false)
        Controls.C5MLClose:SetDisabled(closing() or false)
        if jobs>0 then
            Controls.C5MLFooter:SetText(tr("Изменений в очереди: ","Queued changes: ")..jobs..
                tr(". Применятся при выходе из игры.",". Applied when you exit the game."))
        end
        draw(states[loader],Controls.C5MLUpdateStatus,Controls.C5MLUpdate,Controls.C5MLUpdateLabel,
             Controls.C5MLRemoveLoader,Controls.C5MLRestoreLoader,downloads)
        for i=1,rows do
            local s=at(i)
            if s then
                local spec=s.spec
                Controls["C5MLName"..i]:SetText(spec.offer and spec.name.."  v"..tostring(s.job and s.job.version or s.version or "") or
                    spec.name.."  v"..tostring(spec.releaseVersion or spec.version))
                Controls["C5MLModNotes"..i]:SetHide(not spec.offer or s.job~=nil or not hasUpdate(s))
                -- Rows are reused across pages. Offers have the full width up to the right margin.
                local update=Controls["C5MLModUpdate"..i]
                update:SetOffsetX(spec.offer and 782 or 604)
                local hide=spec.offer==true or removing(s) or false
                Controls["C5MLToggle"..i]:SetHide(hide)
                Controls["C5MLToggleLabel"..i]:SetHide(hide)
                Controls["C5MLState"..i]:SetHide(removing(s) or false)
                if spec.offer then
                    Controls["C5MLState"..i]:SetText(s.job and s.job.ready and tr("Готов к установке","Ready to install")
                        or tr("Не установлен","Not installed"))
                elseif not removing(s) then
                    local e=entry(spec)
                    if e.next~=nil and e.next~=e.enabled then
                        Controls["C5MLState"..i]:SetText(e.next and tr("Вкл после перезапуска","On after restart") or tr("Выкл после перезапуска","Off after restart"))
                    end
                end
                draw(s,Controls["C5MLModStatus"..i],update,Controls["C5MLModUpdateLabel"..i],
                    Controls["C5MLRemove"..i],Controls["C5MLRestore"..i],downloads)
            end
        end
    end
    local function dismiss()
        details=nil
        Controls.C5MLNotes:SetHide(true)
    end
    local function dialog(s,remove)
        if closing() or details or s.job then return end
        details={item=s,remove=remove}
        local title=s.spec.name.."  v"..tostring(s.version or s.spec.version)
        local body=(ru and s.notesRu or s.notes) or ""
        if remove then
            title=tr("Удалить Net Mod Loader?","Remove Net Mod Loader?")
            body=tr("После выхода из игры загрузчик будет удалён из этой копии игры последним. Остальные сетевые моды останутся на диске, но не будут работать в этой копии до повторной установки загрузчика. Все настройки и пользовательские данные сохранятся.",
                "After you exit, Net Mod Loader will be removed last from this installation. Other multiplayer mods will stay on disk but will stop working here until you reinstall the loader. All settings and user data will be kept.")
        end
        Controls.C5MLNotesTitle:SetText(title)
        Controls.C5MLNotesBody:SetText(body)
        Controls.C5MLInstall:SetHide(not remove)
        Controls.C5MLInstallLabel:SetText(tr("Удалить","Remove"))
        Controls.C5MLDismissLabel:SetText(remove and tr("Отмена","Cancel") or tr("Назад","Back"))
        Controls.C5MLNotes:SetHide(false)
    end
    local function send(op,target)
        local ok,result=pcall(query,op,target,ru and 1 or 0)
        return ok and result==1
    end
    local function change(s,op)
        if not s or not s.managed or closing() or details then return false end
        if op==7 then
            if not s.job then return true end
        elseif s.job then return false
        elseif op==4 then
            if not configured or not hasUpdate(s) or removing(states[loader]) or (q.active and q.active.check) then return false end
        elseif s.spec.offer then return false end
        if not send(op,s.spec.target) then
            Controls.C5MLFooter:SetText(tr("Не удалось изменить очередь","Could not edit queue"))
            return false
        end
        if op==7 then
            s.job=nil
            if s.spec.offer and not s.version then
                q.offers[s.spec.id]=nil
                states[s.spec]=nil
                rebuild()
            end
        else
            q.serial=q.serial+1
            s.job={op=op,version=s.version,ready=s.state==3,serial=q.serial}
        end
        return true
    end
    local function finish(stock)
        if closing() then return end
        local jobs=pending()
        if jobs>0 and not send(8,0) then
            Controls.C5MLFooter:SetText(tr("Не удалось передать очередь. Закройте другие копии игры и повторите.","Could not submit changes. Close other copies and retry."))
            if not stock then return end
            print("C5ML queue handoff failed")
        end
        q.exiting=true
        if not pcall(UI.ExitGame) then
            q.exiting=false
            if jobs>0 then send(9,0) end
            renderUpdates()
            Controls.C5MLFooter:SetText(tr("Закройте игру через главное меню","Exit via the main menu"))
            return
        end
        renderUpdates()
    end
    if session then session.finish=finish end
    local function poll(op)
        local a=q.active
        local ok,x=pcall(query,op,a.target)
        if not ok or type(x)~="table" or (x.target and x.target~=a.target) then x={state=5} end
        if a.check then
            if x.state==0 then return end
            syncOffers(x.items)
            for spec,item in pairs(states) do
                if item.managed then
                    local row=x.items and x.items[spec.target]
                    item.state=row and row.state or (x.state==7 and 7 or 5)
                    item.version=row and row.version
                    if item.state==1 and item.version and item.version~="" then spec.releaseVersion=item.version end
                    item.notes,item.notesRu=row and row.notes,row and row.notesRu
                end
            end
        elseif a.item.job==a.job then
            a.job.progress=x.progress or 0
            if x.state~=0 then
                a.job.ready=x.state==3
                a.job.failed=not a.job.ready
                if a.job.ready and a.job.version==a.item.version then a.item.state=3 end
            end
        end
        if x.state~=0 then q.active=nil end
        render()
    end
    local function advance()
        if q.active or closing() then return end
        started=true
        if q.refresh or q.initial then
            local op=q.refresh and 2 or 1
            q.initial=false;q.refresh=false
            q.active={target=0,check=true}
            poll(op)
            return
        end
        local first
        for _,s in pairs(states) do
            local j=s.job
            if j and j.op==4 and not j.ready and not j.failed and (not first or j.serial<first.job.serial) then first=s end
        end
        if first then
            q.active={target=first.spec.target,item=first,job=first.job}
            poll(3)
        end
    end
    local function action(s)
        if not s or removing(s) then return end
        if change(s,s.job and 7 or 4) then render();advance() end
    end
    Controls.C5MLLoaderName:SetText(loader.name.."  v"..loader.version)
    Controls.C5MLCurrent:SetText(tr("Статус","Status"))
    Controls.C5MLAfter:SetText(tr("Управление","Actions"))
    Controls.C5MLApplyLabel:SetText(tr("Применить правки и выйти из игры","Apply changes and exit the game"))
    Controls.C5MLUndoLabel:SetText(tr("Отменить всё","Undo all"))
    Controls.C5MLRemoveLoaderLabel:SetText(tr("Удалить","Remove"))
    Controls.C5MLRestoreLoaderLabel:SetText(tr("Восстановить","Restore"))
    click(Controls.C5MLApply,function()
        if not details and (pending()>0 or switchesChanged()) then finish(false) end
    end)
    click(Controls.C5MLUndo,function()
        if details or closing() then return end
        local undo={}
        for _,s in pairs(states) do if s.job then undo[#undo+1]=s end end
        local ok=true
        for _,s in ipairs(undo) do if not change(s,7) then ok=false end end
        for _,spec in ipairs(installed) do
            local e=entry(spec)
            if e.next~=nil and e.next~=e.enabled and not setSwitch(spec,e.enabled) then ok=false end
        end
        render()
        if not ok then Controls.C5MLFooter:SetText(tr("Часть изменений не удалось отменить","Some changes could not be undone")) end
    end)
    click(Controls.C5MLRemoveLoader,function()
        local _,downloads=pending()
        if available and downloads==0 then dialog(states[loader],true) end
    end)
    click(Controls.C5MLRestoreLoader,function() if change(states[loader],7) then render() end end)
    click(Controls.C5MLDismiss,dismiss)
    click(Controls.C5MLInstall,function()
        if not details or not details.remove then return end
        dismiss()
        if change(states[loader],6) then render() end
    end)
    click(Controls.C5MLRefresh,function()
        if not available or not configured or details or closing() then return end
        q.refresh=true
        renderUpdates()
        advance()
    end)
    click(Controls.C5MLUpdate,function() action(states[loader]) end)
    for i=1,rows do
        local row=i
        Controls["C5MLRemoveLabel"..row]:SetText(tr("Удалить","Remove"))
        Controls["C5MLRestoreLabel"..row]:SetText(tr("Восстановить","Restore"))
        Controls["C5MLModNotesLabel"..row]:SetText(tr("О моде","About"))
        click(Controls["C5MLModNotes"..row],function()
            local s=at(row)
            if s and s.spec.offer and hasUpdate(s) then dialog(s) end
        end)
        click(Controls["C5MLModUpdate"..row],function() action(at(row)) end)
        click(Controls["C5MLRemove"..row],function() if change(at(row),5) then render() end end)
        click(Controls["C5MLRestore"..row],function() if change(at(row),7) then render() end end)
    end
    render()
    if available then
        ContextPtr:SetUpdate(function(delta)
            elapsed=elapsed+delta
            if closing() or elapsed<(started and 0.25 or 1.5) then return end
            elapsed=0
            if q.active then poll(0) else advance() end
        end)
    end
