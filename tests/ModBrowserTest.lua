-- Run the generated InstalledPanel.lua against the stock browser API with test listings.
local function noop() end
local function control()
    return setmetatable({
        SetHide=function(self,v) self.hidden=v end,
        RegisterCallback=function(self,k,f) self[k]=f end,
    },{__index=function() return noop end})
end
local function controls()
    return setmetatable({},{__index=function(t,id)
        local c=control()
        t[id]=c
        return c
    end})
end
local rows={}
InstanceManager={new=function()
    return {ResetInstances=function() rows={} end,GetInstance=function()
        local row=controls()
        rows[#rows+1]=row
        return row
    end}
end}
include=noop
Controls=controls()
ContextPtr=control()
Mouse={eLClick=1,eMouseEnter=2,eMouseExit=3}
Locale={ConvertTextKey=noop,Lookup=noop,Compare=function(a,b) return a<b and -1 or a>b and 1 or 0 end}
LuaEvents=setmetatable({},{__index=function()
    return setmetatable({Add=noop},{__call=noop})
end})
local function mod(id,name,state,version)
    return {ModId=id,Version=version or 1,Name=name,State=state or "Installed",Enabled=false}
end
local helper=mod("12b7b28e-4384-4337-bdca-855387c8b75e","Net Mod Loader")
local setup=mod("{CEE21563-6B59-45F2-90CF-3FBA847C37B1}","Net Mod Loader","NeedsUpdate",2)
local guard=mod("ab9ba8aa-5cac-4c71-a6af-d515759351fc","Host Guard","NeedsUpdate",2)
local future=mod("future","Network Module")
local other=mod("other","Host Guard","NeedsUpdate",8)
local plain=mod("plain","Net Mod Loader")
local installed={setup,helper,guard,future}
local downloads,progress={},nil
local update,installs=nil,0
Modding={
    GetModBrowserInstalledListings=function() return installed end,
    GetModBrowserDownloadingListings=function() return downloads end,
    GetModProperty=function(id,version,key)
        if id=="plain" then error("missing property") end
        if id=="future" and key=="Civ5NetMods" and version==1 then return "1" end
    end,
    GetInstallProgress=function() return progress end,
    CanEnableMod=function(t)
        local result={}
        for i,v in ipairs(t) do
            assert(v[1]=="plain" or v[1]=="other","managed entry leaked")
            result[i]=0
        end
        return result
    end,
    UpdateMod=function(id,version) update={id,version} end,
    UpdateModdingSystem=noop,GetModsBrowserInstalledListingsState=function() return 1 end,
    HasPendingInstalls=function() return true end,InstallMods=function() installs=installs+1 end,
}
assert(loadfile([==[@DIR@\InstalledPanel.lua]==]))()
assert(g_CurrentListingsState=="empty" and #g_SortedMods==0 and #installed==4)
assert(not guard.DisplayName and not helper.DisplayName and not setup.DisplayName)
OnUpdate(0)
assert(installs==1 and not update,"pending installs still processed")
installed={plain,setup,other,guard,helper,future}
RefreshMods()
assert(#g_SortedMods==2 and #rows==2 and g_SortedMods[1]==other and g_SortedMods[2]==plain)
assert(not rows[1].UpdateButton.hidden and rows[2].UpdateButton.hidden and not update)
rows[1].UpdateButton[Mouse.eLClick]()
assert(update[1]=="other" and update[2]==8,"third-party update")
SortListingsBy("Name")
assert(#rows==2 and g_SortedMods[1]==plain and g_SortedMods[2]==other)
downloads={{State="Downloading",DisplayName="Host Guard"}}
progress={Status=1}
RefreshMods()
assert(#g_SortedMods==4 and g_SortedMods[1].State=="Installing" and g_SortedMods[2]==downloads[1])
downloads,progress,installed={},nil,{helper,guard,setup}
RefreshMods()
assert(g_CurrentListingsState=="empty" and #g_SortedMods==0)
return "PASS stock browser filter, same-name mods, third-party update, sorting, transfers and pending installs"
