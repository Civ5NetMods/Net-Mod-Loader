-- Filter the stock panel's display list only. Leave Steam subscriptions and transfers alone.
local cmlManagedIds = {
    ["@ID@"] = true,                                  -- Loader helper
    ["cee21563-6b59-45f2-90cf-3fba847c37b1"] = true, -- Workshop installer
    ["ab9ba8aa-5cac-4c71-a6af-d515759351fc"] = true, -- Host Guard
}
local function cmlManagedMod(row)
    local id = row.ModId or row.ModID
    if not id then return false end
    if cmlManagedIds[tostring(id):lower():gsub("^%{",""):gsub("%}$","")] then return true end
    -- New modules can opt in through their .modinfo, even with an older loader.
    if row.Version and type(Modding.GetModProperty) == "function" then
        local ok, flag = pcall(Modding.GetModProperty, id, row.Version, "Civ5NetMods")
        return ok and tostring(flag) == "1"
    end
    return false
end

local function cmlVisibleMods(installed)
    local visible = {}
    for _, row in ipairs(installed) do
        if not cmlManagedMod(row) then visible[#visible+1] = row end
    end
    return visible
end
