'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const out=process.argv[2];
const get=name=>fs.readFileSync(path.join(__dirname,'../src',name),'utf8').replace(/\r\n/g,'\n');
const helper='12b7b28e-4384-4337-bdca-855387c8b75e';
const key='__Civ5ModLoader_'+helper.replaceAll('-','_');
const rows=5;
const fill=s=>s.replaceAll('@KEY@',key).replaceAll('@ID@',helper).replaceAll('@REGISTRY@','@REG@');
// Preserve the original whitespace for registration IDs and legacy installs.
const panel=get('Panel.lua').replaceAll('@ROWS@',String(rows))
 .replace('(labels[status] or labels.error)\n','(labels[status] or labels.error) \n');
const startup=get('Startup.lua'),bridge=get('Bridge.lua'),action=get('Action.lua');
const items={
 stamp:[startup,panel,bridge,action,''].join('\n'),
 action:fill(action).replace('@LIB@','[==[@CATALOG@]==]'),
 pkg:get('Civ5ModLoader.Civ5Pkg'),info:get('Civ5ModLoader.modinfo'),
 panel:require('../src/panel.cjs')(rows),
 'MainMenu.lua':fill(startup.replace('@PANEL@',()=>panel))+'\n'
};
for(const screen of ['LoadMenu','JoiningRoom','MPGameSetupScreen','MultiplayerSelect','StagingRoom']){
 const host=['LoadMenu','MPGameSetupScreen'].includes(screen)?get('Host.lua')+'\n':'';
 items[screen+'.lua']=fill(bridge).replaceAll('@KIND@',screen==='StagingRoom'?'Lobby':'Session')+'\n'+host+'-- C5ML end of bridge\n';
}
const q=JSON.stringify;
const channel=require('./channel.json');
items.worker=fs.readFileSync(path.join(out,'C5MLUpdate.exe'));
items.newCatalog=fs.readFileSync(path.join(out,'native/C5MLCatalog.dll'));
items.panelUpdate=require('../src/panel.cjs')(rows,true);
const updates=fs.readFileSync(path.join(__dirname,'Updates.lua'),'utf8').replace(/\r\n/g,'\n')
    .replace('@CONFIGURED@',String(!!channel.repository)).replace('@VERSION@',channel.version);
const handler='    ContextPtr:SetInputHandler(function(msg,code)';
assert.equal(items['MainMenu.lua'].split(handler).length,2);
items.menuUpdate=items['MainMenu.lua']
    .replace('Модули не установлены','Другие модули не установлены')
    .replace('No modules installed','No other modules installed')
    .replace(handler,()=>updates+'\n'+handler+
    '\n        if details and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then dialog(false); return true end'+
    '\n        if exiting and msg==KeyEvents.KeyDown and code==Keys.VK_ESCAPE then return true end');
const entries=Object.entries(items).map(([k,v])=>{
 const b=Buffer.from(v);
 return '{'+q(k)+',Convert.FromBase64String('+q(b.toString('base64'))+')}';
});
fs.mkdirSync(out,{recursive:true});
fs.writeFileSync(path.join(out,'Payload.cs'), [
 'using System; using System.Collections.Generic;','static partial class Engine {',
 'static readonly Dictionary<string,byte[]> Data=new Dictionary<string,byte[]> {',
 entries.join(',\n'),'};','}'].join('\n'));
