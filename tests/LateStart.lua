-- Runs in the simulation provided by Host Guard tests/Assemble.cjs.
local a=run()
local c=a.ui
assert(a.loads==0 and a.activations==0 and not a.priority[key])
assert(c.C5MLOpen.text=="Сетевые модификации [тест]")
a.reload()
assert(a.loads==0 and a.activations==0 and not a.priority[key])
local host=a.load(hostCode)
local panel=a.load(panelCode)
local first=c.C5MLOpen.click
first()
assert(a.priority[key].items.HostGuard.state=="ready")
assert(not c.C5MLOverlay.hidden and a.loads==1 and a.activations==1 and a.cleanups==1)
c.C5MLClose.click()
first()
assert(c.C5MLOverlay.hidden)
c.C5MLOpen.click()
assert(not c.C5MLOverlay.hidden and a.loads==1 and a.activations==1)
c.C5MLClose.click()
assert(host("game",8) and a.g.pending and a.published)
local stack={CalculateSize=noop,ReprocessAnchoring=noop}
local rows={{Root={}},{Root={}}}
panel("refresh",stack,rows,function(i)return i end)
panel("slot",rows[1],1)
panel("slot",rows[2],0)
assert(a.children==2 and a.created==3 and a.g.lobby and not a.g.pending)
local btn=rows[1].Root.created.HGBan
assert(not btn.hidden)
btn.click(btn.void)
a.overlay.HGYes.click()
assert(a.kicks==1 and a.slots[1]==11)
panel("reset");panel("leave")
a.reload()
assert(a.loads==1 and a.activations==1 and not a.g.lobby)
for _,options in ipairs({{prefs={Enabled_HostGuard="0"}},{none=true},{active={{ID="other"}}},{noCatalog=true}}) do
    local x=run(options)
    x.ui.C5MLOpen.click()
    assert(x.loads==0 and not x.ui.C5MLOverlay.hidden)
    if options.active then assert(x.activations==0 and x.cleanups==0) end
end
local busy=run({network=11})
busy.ui.C5MLOpen.click()
assert(busy.priority[key].items.HostGuard.state=="network")
return "PASS delayed first click, no duplicate loads, disabled/missing/busy, simulated Host Guard lobby, ban, leave"
