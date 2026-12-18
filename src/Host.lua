local function cmlHost(name,count)
    cmlDispatch("beforeHost")
    local called,result,pending=pcall(Matchmaking.HostInternetGame,name,count)
    if not called or not result or result==0 then cmlDispatch("cancel") end
    if not called then error(result) end
    return result,pending
end
