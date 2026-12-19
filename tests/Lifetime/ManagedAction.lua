    -- Only a verified record may supply a managed controller.
    if not m.problem and type(m.reopen)=="function" and
       (entry.state=="off" or (entry.enabled and entry.state=="pending")) then
        entry.Session,entry.Lobby=m.Session~=0,m.Lobby~=0
        entry.base,entry.reopen,entry.method,entry.expected=m.base,m.reopen,m.check,m.expected
        if entry.enabled then slot.openManaged(entry) end
    elseif not m.problem and entry.enabled and entry.state=="pending" then
