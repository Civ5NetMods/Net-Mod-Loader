// Verified anchors and loader-owned insertions only. Read the actual UI at install time.
using System.Text.RegularExpressions;

static partial class Engine {
// Expose the stock redraw only. Opening a new popup is a distinct event.
internal static string AttachCityState(string s,string bridge){
    if(s.Contains("cmlCityStateRefresh") || s.Contains("ContextPtr:SetShutdown"))return null;
    const string handler=@"(?m)^[ \t]*function\s+OnGameDataDirty\s*\(\s*\)\s*"+
        @"if\s*\(\s*ContextPtr:IsHidden\(\s*\)\s*\)\s*then\s+return;?\s+end\s*OnDisplay\(\s*\);\s*end\s*"+
        @"(?<bind>Events\.SerialEventGameDataDirty\.Add\(\s*OnGameDataDirty\s*\);)";
    // The operation passed to add-ons must only open the menu, never send a gift.
    const string show=@"(?m)^[ \t]*function\s+OnGiveButtonClicked\s*\(\s*\)\s*"+
        @"Controls\.GiveStack:SetHide\(\s*false\s*\);\s*Controls\.TakeStack:SetHide\(\s*true\s*\);\s*"+
        @"Controls\.ButtonStack:SetHide\(\s*true\s*\);\s*PopulateGiftChoices\(\s*\);\s*end\s*"+
        @"Controls\.GiveButton:RegisterCallback\(\s*Mouse\.eLClick\s*,\s*OnGiveButtonClicked\s*\);";
    var match=Regex.Match(s,handler);
    if(!match.Success || !Regex.IsMatch(s,show) ||
       Regex.Matches(s,@"\bEvents\.SerialEventGameDataDirty\.Add\s*\(").Count!=1 ||
       Regex.Matches(s,@"\blocal\s+g_iMinorCivID\s*=\s*-1\s*;").Count!=1 ||
       Regex.Matches(s,@"\blocal\s+m_PopupInfo\s*=\s*nil\s*;").Count!=1)return null;
    foreach(string name in new[]{"OnGameDataDirty","OnDisplay","OnGiveButtonClicked","PopulateGiftChoices"})
        if(Regex.Matches(s,@"\bfunction\s+"+name+@"\s*\(").Count!=1)return null;
    var bind=match.Groups["bind"];
    return s.Remove(bind.Index,bind.Length).Insert(bind.Index,bridge);
}
internal static bool CanAttachPlayerRows(string s){
    if(s.Contains("C5ML player rows") || s.Contains("ContextPtr:SetShutdown"))return false;
    var entries=Regex.Matches(s,@"(?m)^[ \t]*local\s+g_PlayerEntries\s*=\s*\{\s*\}\s*;");
    var bind=Regex.Matches(s,@"(?m)^[ \t]*g_PlayerEntries\[\s*pPlayer:GetID\(\)\s*\]\s*=\s*controlTable\s*;");
    var build=Regex.Matches(s,@"(?m)^[ \t]*BuildControls\(\)\s*;");
    return entries.Count==1 && bind.Count==2 && build.Count==1 &&
        entries[0].Index<bind[0].Index && bind[1].Index<build[0].Index;
}
internal static bool CanAttachInGame(string s){
    if(s.Contains("C5ML InGame") || s.Contains("ContextPtr:SetShutdown"))return false;
    var turn=Regex.Matches(s,@"(?m)^[ \t]*Events\.ActivePlayerTurnStart\.Add\(\s*OnActivePlayerTurnStart\s*\)");
    var addins=Regex.Matches(s,@"(?m)^[ \t]*table\.insert\(\s*g_uiAddins,\s*ContextPtr:LoadNewContext\(path\)\s*\);");
    return turn.Count==1 && addins.Count==1 && turn[0].Index<addins[0].Index;
}
// The queue belongs to the same Lua context as the rows. A hidden screen
// can be reused after the engine has destroyed every row in the stack.
static string ResetLobbyChat(string s){
    var queue=Regex.Matches(s,@"(?m)^[ \t]*local\s+g_ChatInstances\s*=\s*\{\s*\}\s*;");
    var handler=Regex.Matches(s,@"(?m)^function\s+ShowHideHandler\(\s*bIsHide\s*,\s*bIsInit\s*\)");
    var hide=Regex.Matches(s,@"(?m)^[ \t]*if\s*\(\s*bIsHide\s*\)\s*then[ \t]*\n([ \t]*)Controls\.ChatStack:DestroyAllChildren\(\);[ \t]*\n[ \t]*end\b");
    var release=Regex.Matches(s,@"(?m)^[ \t]*Controls\.ChatStack:ReleaseChild\(\s*g_ChatInstances\s*\[\s*1\s*\]\.Box\s*\)");
    // Unknown or ambiguous chat layout: keep the other screen edits.
    if(queue.Count!=1 || handler.Count!=1 || hide.Count!=1 || release.Count!=1 ||
        queue[0].Index>=handler[0].Index || handler[0].Index>=hide[0].Index ||
        hide[0].Index>=release[0].Index)return s;
    var indent=hide[0].Groups[1];
    return s.Insert(indent.Index,indent.Value+"g_ChatInstances = {};\n");
}
static string Changes(string name,string s){switch(name){
case "LoadMenu.lua":
s=Edit(s,"n\n\t\t",100,"69D6C04C5BF77B5668EA8F4BC5D9165E5E3C380F1E44D8647D39C8A6E35DF054",33,28,"cmlHost");
break;
case "JoiningRoom.lua":
s=Edit(s,"Para",100,"218A3772E4F004CE658190755E73D747BD3973A1E94601E29C90BCEF2074D138",33,0,"cmlDispatch(\"cancel\")\n    ");
s=Edit(s,");\n\t",100,"8DBDDAC999B02262BE15F03CF02F059416F7DB8CF53C21E99A0A97919CAC3394",33,0,"cmlDispatch(\"cancel\")\n    ");
s=Edit(s,"te( ",100,"478261CF816B383E691E59C95903F481FE1D0F2CD6F2276714306D111133DC1E",33,0,"cmlDispatch(\"cancel\")\n    ");
s=Edit(s," );\n",100,"5A22EFD152235C1D304B362208E0EC48E64558A31CEB609B8BCD48A570765BD3",33,0,"cmlDispatch(\"cancel\")\n    ");
s=Edit(s,"\" ) ",100,"9536CEF95C9158C074A5C30E48E6817BA08FB5B2E79C35F5E6DFCD23D0E98FCB",33,0,"cmlDispatch(\"cancel\")\n    ");
break;
case "MPGameSetupScreen.lua":
s=Edit(s,"\t\t\t\n",100,"6D834A571A88361BB2B4A2D893AAE61B41EE573EA9F0E8718BAD3AB41ED97A84",33,28,"cmlHost");
break;
case "MultiplayerSelect.lua":
s=Edit(s,"ivat",100,"40B5DE91662497FF01F6A7E3FEBE2F6D80B65B62918B40E99347CD16E53CD0E0",33,0,"                cmlDispatch(\"leave\")\n");
break;
case "StagingRoom.lua":
s=Once(s,"Matchmaking.LaunchMultiplayerGame();","cmlLaunch();");
const string refreshLobby="cmlDispatch(\"refresh\",Controls.C5MLLobbyActions,m_SlotInstances,GetPlayerIDBySelectionIndex)";
s=Edit(s,"----",100,"3718C6D05638DE396F802D5B515F85AB34E306DA47783137192AC82FCD154674",33,0,"    cmlDispatch(\"leave\")\n");
s=Edit(s,"----",100,"5A161FEFC025A66FC4C956C1EF44F652149C7F839AA9D09BAA45C60B1C7AC189",33,0,"\n");
s=Edit(s,"_bIs",100,"E441CB38A58E4DD2927D8FA49DBE32F0AECA55BA7B1D6F53736337E814E595B6",33,0,"    "+refreshLobby+"\n\n");
s=Edit(s,"tton",100,"557232D466DD8DFA4198F2701DC282AA9602FB18CC50BC6056F387423D4C1953",33,0,"\n        cmlDispatch(\"slot\",slotInstance,playerID)\n");
s=Edit(s," isH",100,"6AC16CECC645561E40C33D889F10763B27E5FF59A2731B435016554F200993F0",33,0,"cmlDispatch(\"reset\")\n    cmlDispatch(\"leave\")\n    ");
s=Edit(s,"nHos",100,"C540FA8C839CF41167F95946293EC7A36D4030068EC4E8E6C7EF532A56195AF5",33,0,
    // Refresh only module controls. Civ V updates its own host and countdown
    // state together when the new player list arrives.
    " not Matchmaking.IsHost() then cmlDispatch(\"reset\"); cmlDispatch(\"leave\")\n"+
    "    elseif not ContextPtr:IsHidden() and PreGame.IsInternetGame() then\n"+
    "        "+refreshLobby+"\n"+
    "        for _,slot in ipairs(m_SlotInstances) do\n"+
    "            if slot.playerID ~= nil and not slot.Root:IsHidden() then cmlDispatch(\"slot\",slot,slot.playerID) end\n"+
    "        end\n"+
    "    end\n    if");
s=Edit(s,"Hand",100,"1DEA9E674AA15C6B70E323687306D50E8224477C6CFC930195DCB40751E11E27",33,0,"    if cmlDispatch(\"input\",uiMsg,wParam) then return true end\n\n");
s=Edit(s,"wHid",100,"B41657634E00594156E18A32AB049FB05A25AFA86920B580513D54DB4A7E0F23",33,0,"    if bIsHide then cmlDispatch(\"suspend\") end\n\n");
s=Edit(s,"( Mo",100,"C98E465D77D2736A1564B8B8A11DFCDDAD839613BE55ADC4F60FA01E799B7BE9",33,0,"\n");
s=ResetLobbyChat(s);
break;
case "StagingRoom.xml":
s=Edit(s,"ton\"",100,"FC08A86D1703B5ABC8D28ADDF62980ED912787FCD6DC2534BBF4187482F7C660",33,0,"\n\n");
s=Edit(s,"=\"25",100,"AD9A962E7BCF24AB979893F597EF7E71BF47C22F0D4B681284CA6663437935D1",33,0,"ID=\"C5MLLobbyActions\" ");
s=Edit(s,">\n  ",100,"E6377DAC9DBE6D00235F518F07B178332F57ECA4FF048A40102B32A283532693",33,0,"\n\n");
s=Edit(s," />\n",100,"47677563604984EC7162C7D854DDA6D937A6759CDC201B8D2B08C8E5431DD74C",90,0,"\n");
break;
}return s;}}
