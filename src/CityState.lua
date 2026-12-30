-- Both notifications belong to a single synchronous redraw. A nested
-- refresh has its own table. No control or continuation is cached here.
do
    local key="@KEY@"
    local function cmlCityStateRefresh()
        if ContextPtr:IsHidden() then return end
        local slot=PopupPriority and PopupPriority[key]
        local world=type(slot)=="table" and slot.owner==key and slot.registry=="@REGISTRY@"
            and slot.status=="done" and slot.world
        if type(world)~="table" or type(world.cityStateRefresh)~="function" or
            not Game.IsNetworkMultiPlayer() then return OnGameDataDirty() end
        local popup,id,state=m_PopupInfo,g_iMinorCivID,{}
        pcall(world.cityStateRefresh,false,id,Controls,state)
        OnGameDataDirty()
        if slot.world==world and popup==m_PopupInfo and id==g_iMinorCivID and not ContextPtr:IsHidden() then
            pcall(world.cityStateRefresh,true,id,Controls,state,OnGiveButtonClicked)
        end
    end
    Events.SerialEventGameDataDirty.Add(cmlCityStateRefresh)
end
