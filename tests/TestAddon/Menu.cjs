// Build a temporary UI for testing a second activation. No changes to the installer or the helper.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const [source,output]=process.argv.slice(2);
const bytes=fs.readFileSync(source);
let text=bytes.toString('utf8');
assert(Buffer.from(text).equals(bytes));
function once(before,after){
    assert.equal(text.split(before).length,2,before);
    text=text.replace(before,()=>after);
}
const probe=fs.readFileSync(path.join(__dirname,'Activate.lua'),'utf8');
once('local function bind()',probe+'\nlocal function bind()');
once('        Controls.C5MLApply:SetHide(not changed)',`        local test=session and session.status=="done" and not session.items.TestAddon and not changed
        Controls.C5MLApplyLabel:SetText(test and tr("Активировать моды","Activate mods") or tr("Применить правки и выйти из игры","Apply changes and exit the game"))
        Controls.C5MLApply:SetHide(not changed and not test)`);
once('Controls.C5MLApply:SetDisabled(closing() or false)',
     'Controls.C5MLApply:SetDisabled(closing() or (test and (checking or q.active~=nil or session.probing)) or false)');
once('    click(Controls.C5MLApply,function()',`    click(Controls.C5MLApply,function()
        if not details and not closing() and pending()==0 and not switchesChanged() then
            if q.active or q.refresh or not session or session.probing or not visible then return end
            local result,spec=addTestModule(session)
            log("second-test result="..tostring(result))
            if spec then
                init(spec)
                states[spec].state=6
                states[spec].managed=false
                catalog[#installed]=spec
                rebuild()
                render()
            else
                Controls.C5MLFooter:SetText("Test Addon: "..tostring(result))
            end
            return
        end`);
once('local ok,result = pcall(activate,slot)','log("second-test=initial")\n    local ok,result = pcall(activate,slot)');
fs.writeFileSync(output,text,{flag:'wx'});
