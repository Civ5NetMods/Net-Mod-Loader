-- Both stock confirmation screens own their own live UI context. The
-- MainMenu environment can already have been cleared when leaving a match.
local function cmlConfirmedExit()
    local key="@KEY@"
    local slot=type(PopupPriority)=="table" and PopupPriority[key]
    if type(slot)=="table" and slot.owner==key and slot.registry=="@REGISTRY@" and type(slot.prepareExit)=="function" then
        local ok,state,cancel=pcall(slot.prepareExit)
        if ok and state=="busy" then return end
        if ok and state=="ready" then
            local exited,why=pcall(UI.ExitGame)
            if not exited then
                cancel()
                print("C5ML exit failed",why)
            end
            return
        end
        -- A queue failure must not suppress a confirmed desktop exit.
        print("C5ML queue handoff failed",state)
    end
    UI.ExitGame()
end
