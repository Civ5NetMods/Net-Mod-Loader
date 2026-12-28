param([Parameter(Mandatory=$true)][string]$Game,[string]$Guard)
$ErrorActionPreference='Stop'
$root=Split-Path (Split-Path $PSScriptRoot)
if(!$Guard){$Guard=Join-Path (Split-Path $root) 'civ5-host-guard'}
. "$root\tests\LuaVM.ps1" -Game $Game
$lab="$root\out\test-addon\lab"

$encoded=node "$Guard\tests\Assemble.cjs" $root $Game
if($LASTEXITCODE){throw 'Build scenario'}
$text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded)).Replace("`r`n","`n")
$end=$text.IndexOf('return r'+[char]10+'end',$text.IndexOf('local function run(opt)'))
if($end -lt 0){throw 'Unexpected fixture layout'}
$body=$text.Substring(0,$end)+"return r"+[char]10+"end"+[char]10
$body=$body.Replace('local function run(opt)',@'
local catalog=assert(package.loadlib([==[@LAB@\FixtureCatalog.dll]==],"luaopen_C5MLCatalog"))
local record=catalog()
assert(record.ok==1 and #record.items==1 and record.items[1].id=="TestAddon" and not record.items[1].problem)
local test=record.items[1]
local script=assert(io.open(test.base.."C5MLTestAddonLobby.lua","rb"))
local code=script:read("*a");script:close()
local function run(opt)
'@).Replace('@LAB@',$lab)
$record='t.items[1]=m'
if(!$body.Contains('update=opt.query') -or $body.Split([string[]]@($record),[StringSplitOptions]::None).Length -ne 2){
    throw 'Host Guard catalog fixture changed'
}
$body=$body.Replace($record,@"
t.items[1]=m
if opt.installed then t.items[2]=test end
t.update=function(op)
    if op~=11 then return nil end
    local list={}
    for _,v in ipairs(readCatalog().items) do if v.id=="HostGuard" then list[1]=v end end
    if opt.installed then list[2]=test end
    return {ok=1,rejected=0,items=list}
end
"@)
$body=$body.Replace('r.loads=r.loads+1',@'
if symbol=="luaopen_Civ5TestAddon" then
    assert(file==test.base.."Civ5TestAddon.dll")
    r.addonLoads=(r.addonLoads or 0)+1
    return package.loadlib(file,symbol)
end
r.loads=r.loads+1
'@)
$body=$body.Replace('if kind=="C5MLSampleSession" then',@'
if kind=="C5MLTestAddonLobby" then
    assert(stem==test.base.."C5MLTestAddonLobby")
    local child=context()
    r.message=control(); r.result=control(); r.close=control()
    r.message.IsHidden=function(self)return self.hidden end
    child.Controls={TestAddonMessage=r.message,TestAddonResult=r.result,TestAddonClose=r.close}
    child.print=function(line) r.ping=line end
    child.ContextPtr={BuildInstanceForControl=function(_,name,items,stack)
        assert(name=="TestAddonAction" and not r.button)
        r.button=control()
        items.TestAddonButton=r.button
    end}
    load(code,child)
    return child.ContextPtr
end
if kind=="C5MLSampleSession" then
'@)
$body=$body.Replace('SetOffsetX=function(c,v)', 'SetOffsetVal=function(c,x,y)c.x=x;c.y=y end,SetOffsetX=function(c,v)')
$body+=[IO.File]::ReadAllText("$PSScriptRoot\Scenario.lua")
foreach($mode in 'DX9','DX11','Tablet'){
    $touch=if($mode -eq 'Tablet'){'true'}else{'false'}
    $code="local mode='$mode';local touch=$touch"+[char]10+$body
    try{$result=[PathVM]::Check($code)}
    catch{
        if($_.Exception.Message -match ':(\d+):'){
            $line=[int]$Matches[1];$lines=$code.Split([char]10)
            $lines[($line-3)..($line+1)]
        }
        throw
    }
    if($result -notlike 'PASS single*'){throw $result}
    "$mode $result"
}
