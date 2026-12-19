    if not m.problem and m.id=="HostGuard" and m.native==1 and m.check=="HostGuardNetwork" and m.expected==6 then
        local open=package.loadlib([==[@SESSION_DLL@]==],"luaopen_C5MLSession")
        local base=m.base
        local available=type(open)=="function"
        m.reopen=function()
            if base~=[==[@PACKAGE@\]==] then return nil,"integrity" end
            if not available then return nil,"dll" end
            return open()
        end
    end
