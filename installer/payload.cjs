'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const out=process.argv[2];
const get=name=>fs.readFileSync(path.join(__dirname,'../src',name),'utf8').replace(/\r\n/g,'\n');
const helper='12b7b28e-4384-4337-bdca-855387c8b75e';
const key='__Civ5ModLoader_'+helper.replaceAll('-','_');
const fill=s=>s.replaceAll('@KEY@',key).replaceAll('@ID@',helper).replaceAll('@REGISTRY@','@REG@');
const panel=get('Panel.lua')
    .replace('-- @include Strings.lua',()=>get('Strings.lua'))
    .replace('-- @include Conflicts.lua',()=>get('Conflicts.lua'));
const startup=get('Startup.lua'),bridge=get('Bridge.lua'),action=get('Action.lua');
const items={
 'MPList.lua':fill(get('PlayerRows.lua'))+'\n',
 'CityStateDiploPopup.lua':fill(get('CityState.lua'))+'\n',
 'InGame.lua':'-- C5ML InGame\ndo\n'+fill(bridge).replaceAll('@KIND@','InGame')+'\n'+fill(get('InGame.lua'))+'\nend\n',
 action:fill(action).replace('@LIB@','[==[@CATALOG@]==]'),
 exit:fill(get('Exit.lua'))+'\n',
 'InstalledPanel.lua':fill(get('ModBrowser.lua'))+'\n',
 pkg:get('NetModLoader.Civ5Pkg'),info:get('NetModLoader.modinfo'),
 panel:require('../src/panel.cjs')(),
 'C5MLPanel.dds':fs.readFileSync(path.join(__dirname,'../src/C5MLPanel.dds')),
 'C5MLToggle.dds':require('../src/toggle.cjs')(),
 'MainMenu.lua':fill(startup.replace('@PANEL@',()=>panel))+'\n'
};
for(const screen of ['LoadMenu','JoiningRoom','MPGameSetupScreen','MultiplayerSelect','StagingRoom']){
 const host=['LoadMenu','MPGameSetupScreen'].includes(screen)?get('Host.lua')+'\n':'';
 items[screen+'.lua']=fill(bridge).replaceAll('@KIND@',screen==='StagingRoom'?'Lobby':'Session')+'\n'+host+'-- C5ML end of bridge\n';
}
// Older installations share the same helper. Keep its exact English template for ownership checks.
items.previousInfo=items.info.replace(/ \/ [^<]+(?=<\/(?:Teaser|Description)>)/g,'');
const q=JSON.stringify;
const channel=require('./channel.json');
// The removal worker needs the same file list and helper templates as setup.
// The worker and catalog are built in that order. Removal uses their installed bytes.
const removal=process.argv[4]==='worker';
items.worker=removal?Buffer.alloc(0):fs.readFileSync(path.join(out,'C5MLUpdate.exe'));
items.catalog=removal?Buffer.alloc(0):fs.readFileSync(path.join(out,'native/C5MLCatalog.dll'));
// Use the very same selection rules for discovery and activation. Keep the
// existing shared Action.lua byte-identical across installations.
const selection=action.match(/^local list,byId=[\s\S]*?^table\.sort\(list\)$/m);
assert(selection,'catalog selection');
const updates=fs.readFileSync(path.join(__dirname,'Updates.lua'),'utf8').replace(/\r\n/g,'\n')
    .replace('@LIVE@',()=>fs.readFileSync(path.join(__dirname,'Live.lua'),'utf8').replace(/\r\n/g,'\n'))
    .replace('@SELECT@',()=>selection[0].split('\n').map(line=>'        '+line).join('\n'))
    .replace('@CONFIGURED@',String(process.argv[3]==='True' && !!channel.repository)).replace('@VERSION@',channel.version);
const handler='    ContextPtr:SetInputHandler(function(msg,code)';
assert.equal(items['MainMenu.lua'].split(handler).length,2);
items['MainMenu.lua']=items['MainMenu.lua']
    .replace(handler,()=>updates+'\n'+handler+
    '\n        if details and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then dismiss(); return true end'+
    '\n        if closing() and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then return true end');
const entries=Object.entries(items).map(([k,v])=>{
 const b=Buffer.from(v);
 return '{'+q(k)+',Convert.FromBase64String('+q(b.toString('base64'))+')}';
});
fs.mkdirSync(out,{recursive:true});
fs.writeFileSync(path.join(out,removal?'WorkerPayload.cs':'Payload.cs'), [
 'using System; using System.Collections.Generic;','static partial class Engine {',
 'static readonly Dictionary<string,byte[]> Data=new Dictionary<string,byte[]> {',
 entries.join(',\n'),'};','}'].join('\n'));
