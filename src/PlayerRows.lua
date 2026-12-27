-- C5ML player rows. BuildControls has created both team and individual rows.
do
    local key="@KEY@"
    local slot=PopupPriority and PopupPriority[key]
    if Game.IsNetworkMultiPlayer() and type(slot)=="table" and slot.owner==key and
       slot.registry=="@REGISTRY@" and slot.status=="done" then
        ContextPtr:SetShutdown(function()
            if slot.playerRows==g_PlayerEntries then slot.playerRows=nil end
        end)
        slot.playerRows=g_PlayerEntries
    end
end
