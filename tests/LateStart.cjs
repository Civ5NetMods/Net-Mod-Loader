'use strict';
// Reversible experiment for an already generated Net Mod Loader main menu.
// Keep the original one-shot startup, helper, signatures and module selection intact.
const fs = require('node:fs');
const assert = require('node:assert/strict');

function delayFirstOpen(menu) {
  function replaceOnce(anchor, text) {
    assert.equal(menu.split(anchor).length, 2, 'Unexpected MainMenu layout: ' + anchor);
    menu = menu.replace(anchor, () => text);
  }
  replaceOnce('-- This prefix runs during initial MainMenu construction, before the legal popup.', '-- Test: initialize once on the first manual menu click.');
  replaceOnce('local success,session,status = pcall(start)', `local function initialize(open)
local success,session,status = pcall(start)`);
  replaceOnce('Controls.C5MLOpen:SetHide(false)', `Controls.C5MLOpen:SetHide(false)
    if open then show(true) end`);
  replaceOnce('if not pcall(bind) then log("panel=error") end', `local bound,why=pcall(bind)
if not bound then log("panel=error "..tostring(why)) end
end
local previous=type(PopupPriority)=="table" and PopupPriority[key]
if previous or ContextPtr:IsHotLoad() or Network.IsDedicatedServer() then
    initialize(false)
elseif Controls.C5MLOpen then
    local button=Controls.C5MLOpen
    local clicked=false
    local ok,lang=pcall(function() return Locale.GetCurrentLanguage().Type end)
    button:SetText((not ok or lang=="ru_RU") and "Сетевые модификации [тест]" or "Multiplayer Mods [test]")
    button:RegisterCallback(Mouse.eLClick,function()
        if clicked then return end
        clicked=true
        log("late-test=clicked")
        local ok,err=pcall(initialize,true)
        if not ok then log("late-test=error "..tostring(err)) end
    end)
    button:SetHide(false)
    log("late-test=waiting")
end`);
  return menu;
}

module.exports=delayFirstOpen;
if (require.main === module) {
  const [source,output]=process.argv.slice(2);
  const bytes=fs.readFileSync(source);
  const menu=bytes.toString('utf8');
  assert(Buffer.from(menu).equals(bytes),'Expected UTF-8 menu');
  fs.writeFileSync(output,delayFirstOpen(menu),{flag:'wx'});
}
