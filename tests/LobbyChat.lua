local file=assert(io.open([==[@DIR@\StagingRoom.lua]==],"rb"))
local source=file:read("*a")
file:close()
assert(loadstring(source))
local chat=assert(source:match("(local bFlipper = false;%s*function OnChat%b()%s*.-\nend)%s*Events%.GameMessageChat"))
local disconnect=assert(source:match("(function OnDisconnect%b()%s*.-\nend)%s*Events%.MultiplayerGamePlayerDisconnected"))
local hide=assert(source:match("(if%(%s*bIsHide%s*%)%s*then%s*.-Controls%.ChatStack:DestroyAllChildren%(%);%s*end)"))
local original,n=hide:gsub("g_ChatInstances = {};", "")
assert(n==1)

local function scenario(clear,patched)
    local function noop() end
    local stack={CalculateSize=noop}
    local ctx={IsHidden=function() return false end}
    local env=setmetatable({
        g_ChatInstances={}, m_PlayerNames={[3]="slot"}, ContextPtr=ctx,
        Controls={ChatStack=stack,ChatScroll={CalculateInternalSize=noop,SetScrollValue=noop}},
        Events={AudioPlay2DSound=noop},Network={IsPlayerKicked=function() return false end},
        Locale={ConvertTextKey=function(k) return k end},ShowHideInviteButton=noop
    },{__index=_G})
    local live,id,releases,stale={},0,0,0
    function stack:DestroyAllChildren()
        -- Reuse the first old row's address for row 47 of the next room.
        live,id={},-46
    end
    function stack:ReleaseChild(box)
        if live[box.id]~=box then stale=stale+1 end
        live[box.id]=nil
        releases=releases+1
    end
    function ctx:BuildInstanceForControl(_,row)
        id=id+1
        local box={id=id,SetSizeY=noop,ReprocessAnchoring=noop,SetColorChannel=noop}
        live[id]=box
        row.Box=box
        row.String={SetText=noop,GetSizeY=function()
            assert(live[box.id]==box,"released row at GetSizeY")
            return 14
        end}
    end
    local chunk="function hide(bIsHide)\n"..clear.."\nend\n"..chat.."\n"..disconnect
    setfenv(assert(loadstring(chunk)),env)()
    local function lines(count)
        for i=1,count do env.OnChat(3,-1,"line") end
    end
    lines(54)
    env.hide(true)
    env.hide(false)
    lines(46)
    local ok,err=pcall(env.OnDisconnect,3)
    if not patched then
        assert(stale==1 and not ok and err:find("released row at GetSizeY"))
        return
    end
    assert(ok,err)
    assert(#env.g_ChatInstances==47 and releases==0)
    lines(53)
    assert(#env.g_ChatInstances==100 and releases==0)
    env.OnDisconnect(3)
    assert(#env.g_ChatInstances==100 and releases==1 and live[-45]==nil)
    lines(200)
    assert(#env.g_ChatInstances==100 and releases==201 and stale==0)
    for _,row in ipairs(env.g_ChatInstances) do assert(live[row.Box.id]==row.Box) end
    env.hide(true)
    env.hide(true)
    env.hide(false)
    lines(101)
    assert(#env.g_ChatInstances==100 and releases==202 and stale==0)
end
scenario(original,false)
scenario(hide,true)
return "PASS lobby chat hide, row reuse, disconnect and 100-row limit"
