-- Exercise the generated MPList callbacks and both stock ConfirmKick exits.
local function read(path)
    local f=assert(io.open(path,"rb"))
    local s=f:read("*a")
    f:close()
    return s
end
local list=read([==[@DIR@\MPList.lua]==])
local dialog=read([==[@GAME@\Assets\DLC\Shared\UI\InGame\Popups\ConfirmKick.lua]==])
local function run(code,env)
    setfenv(assert(loadstring(code)),setmetatable(env,{__index=_G}))()
end
local function noop() end
local hidden,frame,showHide,redraws=false,nil,nil,0
local network=true
local ctx={
    IsHidden=function() return hidden end,
    SetUpdate=function(_,f) frame=f end,
    ClearUpdate=function() frame=nil end,
    SetShowHideHandler=function(_,f) showHide=f end
}
local parent={
    Game={IsNetworkMultiPlayer=function() return network end},
    ContextPtr=ctx,UpdateAndSort=function() redraws=redraws+1 end
}
local function method(name)
    return assert(list:match("function "..name.."%b()%s*.-\nend")).."\n"
end
run("local g_bRebuildMPList=false\n"..method("OnUpdate")..method("OnRemotePlayerTurnEnd")..
    method("OnRemotePlayerTurnStart")..method("ShowHideHandler")..
    assert(list:match("ContextPtr:SetShowHideHandler%b()")),parent)
local kicked=0
local child={
    ContextPtr={SetInputHandler=noop,SetShowHideHandler=noop,SetHide=noop,
        CallParentShowHideHandler=function(_,v) showHide(v) end},
    UIManager={PopModal=noop},Mouse={eLClick=1},print=noop,
    Controls={AcceptButton={RegisterCallback=noop},CancelButton={RegisterCallback=noop}},
    LuaEvents={SetKickPlayer={Add=noop}},
    Matchmaking={KickPlayer=function() kicked=kicked+1 end}
}
run(dialog,child)
showHide(false)
for _,close in ipairs({child.OnAccept,child.OnCancel}) do
    close()
    local before=redraws
    parent.OnRemotePlayerTurnEnd()
    assert(frame,"Closing ConfirmKick stopped MPList")
    frame()
    frame()
    assert(redraws==before+1)
    parent.OnRemotePlayerTurnStart()
    frame()
    assert(redraws==before+2)
    hidden=true
    showHide(true)
    assert(not frame)
    child.OnCancel()
    assert(not frame)
    hidden=false
    showHide(false)
    assert(frame)
end
assert(kicked==1)
network=false
showHide(true)
assert(not frame)
return "PASS MPList kick, cancel, remote turns, hide and reopen"
