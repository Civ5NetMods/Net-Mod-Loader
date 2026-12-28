-- Reuse the Host Guard UI fixture. Its provider is simulated. Test Addon is a real signed test DLL.
local previousRun = run
local function exercise()
    local opt={}
    local a=previousRun(opt)
    assert(a.activations==1 and a.loads==1 and not a.addonLoads)
    local guard=a.slot.items.HostGuard
    assert(guard.state=="ready")
    local original=guard.module
    local host=a.load(hostCode)
    local panel=a.load(panelCode)
    local c=a.ui
    c.C5MLOpen.click()
    assert(c.C5MLActivate.hidden)
    c.C5MLClose.click()
    opt.installed=true
    c.C5MLOpen.click()
    assert(not c.C5MLActivate.hidden and c.C5MLActivateLabel.text=="Активировать моды")
    assert(c.C5MLState2.text=="Неактивен" and not c.C5MLOn2.hidden and not a.addonLoads)
    c.C5MLToggle2.click()
    assert(c.C5MLActivate.hidden and c.C5MLApply.hidden and c.C5MLState2.text=="Выключен")
    c.C5MLToggle2.click()
    assert(not c.C5MLActivate.hidden and a.activations==1)
    c.C5MLActivate.click()
    assert(a.slot.items.TestAddon and a.slot.items.TestAddon.state=="ready",c.C5MLFooter.text)
    assert(a.loads==1 and a.addonLoads==1 and a.activations==2 and a.cleanups==2)
    assert(a.slot.items.HostGuard==guard and guard.module==original and guard.state=="ready")
    assert(c.C5MLApply.hidden and c.C5MLState2.text=="Работает")
    c.C5MLOverlay.hidden=true
    a.reload()
    assert(not c.C5MLOverlay.hidden and c.C5MLActivate.hidden)
    assert(a.loads==1 and a.addonLoads==1 and a.activations==2 and #a.slot.order==2)
    assert(c.C5MLApply.hidden and c.C5MLState2.text=="Работает")
    c.C5MLClose.click()
    assert(host("game",8) and a.g.pending and a.published)
    local stack={CalculateSize=noop,ReprocessAnchoring=noop}
    local rows={{Root={}},{Root={}}}
    -- A saved preference may remain on even though native registration failed.
    local addon=a.slot.items.TestAddon
    for _,state in ipairs({"hookConflict","hookInvalid","integrity"}) do
        addon.state=state
        panel("refresh",stack,rows,function(j)return j end)
        assert(not a.button,"inactive addon loaded in lobby: "..state)
    end
    addon.state="ready"
    for i=1,2 do
        panel("refresh",stack,rows,function(j)return j end)
        panel("slot",rows[1],1)
        panel("slot",rows[2],0)
    end
    assert(a.children==3 and a.g.lobby and a.button and not a.button.hidden)
    a.button.click()
    assert(not a.message.hidden and a.result.text=="Тестовый мод работает" and a.ping=="C5ML TestAddon ping=1")
    a.close.click()
    assert(a.message.hidden)
    local ban=rows[1].Root.created.HGBan
    assert(not ban.hidden)
    ban.click(ban.void);a.overlay.HGYes.click()
    assert(a.kicks==1 and a.slots[1]==11)
    panel("reset");panel("leave")
    assert(not a.g.lobby and a.button.hidden)
    local cold=previousRun({prefs={Enabled_HostGuard="0"}})
    cold.ui.C5MLOpen.click()
    assert(cold.loads==0 and cold.slot.items.HostGuard.cold and cold.ui.C5MLActivate.hidden)
    cold.ui.C5MLToggle1.click()
    assert(cold.loads==0 and not cold.ui.C5MLActivate.hidden and cold.ui.C5MLApply.hidden)
    cold.ui.C5MLActivate.click()
    assert(cold.loads==1 and cold.activations==2 and cold.ui.C5MLActivate.hidden)
    assert(cold.slot.items.HostGuard.state=="ready" and cold.load(hostCode)("game",6) and cold.published)
    local missing=previousRun()
    missing.ui.C5MLOpen.click()
    assert(missing.ui.C5MLActivate.hidden)
    assert(not missing.slot.items.TestAddon and missing.loads==1 and missing.slot.items.HostGuard.state=="ready")
    local once=previousRun({installed=true})
    assert(once.addonLoads==1 and once.activations==1 and once.slot.items.TestAddon.state=="ready")
    local options={prefs={Enabled_TestAddon="0"}}
    local disabled=previousRun(options)
    options.installed=true
    disabled.ui.C5MLOpen.click()
    assert(disabled.ui.C5MLActivate.hidden and disabled.slot.items.TestAddon.state=="off" and disabled.loads==1)
    options.installed=false
    disabled.ui.C5MLClose.click()
    disabled.ui.C5MLOpen.click()
    assert(not disabled.slot.items.TestAddon)
    return "PASS single Host Guard init, second activation, real Test Addon DLL ping, lobby, simulated ban, missing addon"
end
return exercise()
