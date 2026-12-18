-- Shared by the two stock confirmation screens. Returning to the main menu never calls this.
local function cmlConfirmedExit()
    local key="@KEY@"
    local slot=type(PopupPriority)=="table" and PopupPriority[key]
    if type(slot)=="table" and slot.owner==key and slot.registry=="@REGISTRY@" and slot.finish then
        slot.finish(true)
    else
        UI.ExitGame()
    end
end
