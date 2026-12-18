-- Run using Lua 5.1. All native calls are mocked.
local function read(name)
    local f=assert(io.open([==[@DIR@/]==]..name..".lua","rb"))
    local s=f:read("*a")
    f:close()
    return s
end
local loadChunk=loadstring or load
local script=assert(loadChunk(read("shared")))
local selected
package.loadlib=function(lib,entry)
    assert(entry=="luaopen_C5MLCatalog")
    assert(selected==nil)
    selected=lib
    return function()return {ok=1,items={},rejected=0} end
end
for _,file in ipairs({"first","second"}) do
    local source=read(file)
    local key,stamp=source:match('local key,registry="([^"]+)","([^"]+)"')
    local dll=source:match("package%.loadlib%(%[==%[(.-)%]==%]")
    assert(key and stamp and dll)
    local slot={owner=key,registry=stamp,waiting=true,prepare=function()end}
    PopupPriority={[key]=slot}
    selected=nil
    script()
    assert(selected==dll and slot.ran and not slot.issue,file)
    selected=nil
    script()
    assert(not selected)
    slot.ran=false
    slot.registry="unregistered"
    script()
    assert(not selected and not slot.ran)
end
return "PASS shared catalog routing"
