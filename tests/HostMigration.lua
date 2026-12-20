-- Run the generated handler with the same locals it sees in StagingRoom.
local file=assert(io.open([==[@DIR@\StagingRoom.lua]==],"rb"))
local source=file:read("*a")
file:close()
assert(loadstring(source))
local handler=assert(source:match("(function OnHostMigration%([^%)]-%)[%s%S]-\nend)%s*Events%.MultiplayerGameHostMigration"))
local host,hidden,internet=true,false,true
local actions={}
local function row(id,hide)
    return {playerID=id,Root={IsHidden=function() return hide end}}
end
local rows={row(0,false),row(1,true),row(nil,true),row(3,false)}
local function resolve(i) return rows[i].playerID end
local events={}
local function record(event) events[#events+1]=event end
local env={
    Matchmaking={IsHost=function() return host end},
    PreGame={IsInternetGame=function() return internet end},
    ContextPtr={IsHidden=function() return hidden end},
    Controls={C5MLLobbyActions=actions},m_SlotInstances=rows,GetPlayerIDBySelectionIndex=resolve,
    Locale={ConvertTextKey=function(key) return key end},ipairs=ipairs,
    RefreshPlayerList=function() error("Migration changed stock launch state before the player update") end,
    OnChat=function(id,to,key)
        assert(id==3 and to==-1 and key=="TXT_KEY_HOST_MIGRATION")
        record("chat")
    end,
    cmlDispatch=function(event,a,b,c)
        if event=="refresh" then assert(a==actions and b==rows and c==resolve) end
        if event=="slot" then
            assert(b==a.playerID and not a.Root:IsHidden())
            event=event..b
        end
        record(event)
    end
}
setfenv(assert(loadstring(handler)),env)()
local function check(isHost,isHidden,isInternet,expected)
    events,host,hidden,internet={},isHost,isHidden,isInternet
    env.OnHostMigration(3)
    assert(table.concat(events,",")==expected,table.concat(events,","))
end
check(true,false,true,"refresh,slot0,slot3,chat")
check(true,true,true,"")
check(true,false,false,"chat")
check(false,false,true,"reset,leave,chat")
check(false,true,true,"reset,leave")
return "PASS host migration leaves stock countdown alone and refreshes visible module rows"
