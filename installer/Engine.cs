using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

static partial class Engine {
    public const string Release=Channel.Version, DLC=@"Assets\DLC\NetModLoader", Helper=@"MODS\Net Mod Loader (v 1)";
    public const string Lib="C5MLCatalog.dll", Info="NetModLoader.modinfo", Pkg="NetModLoader.Civ5Pkg", Receipt="NetModLoader.install";
    public static readonly string[] Screens={"MainMenu.lua","MainMenu.xml","LoadMenu.lua","JoiningRoom.lua",
        "MPGameSetupScreen.lua","MultiplayerSelect.lua","StagingRoom.lua","StagingRoom.xml","ExitConfirm.lua","GameMenu.lua","InstalledPanel.lua","InGame.lua","MPList.lua",CityStateScreen};
    internal const string CityStateScreen="CityStateDiploPopup.lua";
    static readonly string[] Processes={"CivilizationV","CivilizationV_DX11","CivilizationV_Tablet"};
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    public static bool Russian=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
    static void Check(bool ok,string message){if(!ok)throw new SetupProblem(message);}
    static string Hash(byte[] bytes,HashAlgorithm h){using(h)return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","");}
    public static string Sha(byte[] b){return Hash(b,SHA256.Create());}
    static string Text(string name){return Utf.GetString(Data[name]);}
    static void Compatible(bool ok){Check(ok,UiText.Incompatible);}
    static string Edit(string s,string head,int length,string digest,int offset,int remove,string add){
        int found=-1;
        using(var sha=SHA256.Create()){
            for(int i=s.IndexOf(head,StringComparison.Ordinal);i>=0 && i+length<=s.Length;i=s.IndexOf(head,i+1,StringComparison.Ordinal)){
                if(BitConverter.ToString(sha.ComputeHash(Utf.GetBytes(s.Substring(i,length)))).Replace("-","")!=digest)continue;
                Compatible(found==-1);found=i+offset;
            }
        }
        Compatible(found>=0);return s.Remove(found,remove).Insert(found,add);
    }
    static string Once(string s,string old,string replacement){
        int i=s.IndexOf(old,StringComparison.Ordinal);
        Compatible(i>=0 && s.LastIndexOf(old,StringComparison.Ordinal)==i);
        return s.Remove(i,old.Length).Insert(i,replacement);
    }
    static string Menu(string xml){
        var rows=Regex.Matches(xml,@"<GridButton\b[^>]*\bID=""ModsButton""[^>]*>[\s\S]*?</GridButton>");
        Compatible(rows.Count==1 && !xml.Contains("C5MLOpen"));
        string row=rows[0].Value, clone=Once(Once(row,"ID=\"ModsButton\"","ID=\"C5MLOpen\""),
            "String=\"TXT_KEY_MODS\"","String=\"Multiplayer Mods\"");
        const string anchor="  <LuaContext FileName=\"Assets/UI/Options/OptionsMenu\"";
        return Once(Once(xml,row,row+"\r\n\r\n      "+clone),anchor,Text("panel")+"\n"+anchor);
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern uint GetShortPathName(string path,StringBuilder output,int size);
    static string CatalogPath(string game){
        if(game.Any(c=>c>127) || game.Contains("]==]")){
            var b=new StringBuilder(1024);
            uint n=GetShortPathName(game,b,b.Capacity);
            if(n>0 && n<b.Capacity)game=b.ToString();
        }
        Check(!game.Any(c=>c>127 || c<32) && !game.Contains("]==]"),
            UiText.ShortPath);
        return Path.Combine(game,DLC,Lib);
    }
    public static string Source(string game,string name){
        if(name==CityStateScreen)return Path.Combine(game,@"Assets\DLC\Expansion2\UI\InGame\Popups",name);
        if(name=="MPList.lua")return Path.Combine(game,@"Assets\UI\InGame\WorldView",name);
        if(name=="InGame.lua")return Path.Combine(game,@"Assets\DLC\Expansion2\UI\InGame",name);
        if(name=="InstalledPanel.lua")return Path.Combine(game,@"Assets\UI\FrontEnd\Modding",name);
        if(name=="GameMenu.lua")return Path.Combine(game,@"Assets\UI\InGame\Menus",name);
        if(name=="ExitConfirm.lua")return Path.Combine(game,@"Assets\UI\FrontEnd",name);
        string sub=name.StartsWith("MPGame")?@"Multiplayer\GameSetup":
            (name.StartsWith("MainMenu")||name.StartsWith("LoadMenu"))?"":"Multiplayer";
        return Path.Combine(game,@"Assets\UI\FrontEnd",sub,name);
    }
    public static Dictionary<string,byte[]> Build(string game){
        var data=new Dictionary<string,byte[]>(CI);
        string dll=CatalogPath(game),reg=RegistryId(dll);
        byte[] action=HelperAction(new[]{dll});
        data[DLC+"\\"+Lib]=Data["catalog"];
        data[DLC+@"\C5MLUpdate.exe"]=Data["worker"];
        data[DLC+@"\UI\C5MLToggle.dds"]=Data["C5MLToggle.dds"];
        data[DLC+@"\UI\C5MLPanel.dds"]=Data["C5MLPanel.dds"];
        data[DLC+"\\"+Pkg]=Data["pkg"];
        data[DLC+@"\Action.lua"]=data[Helper+@"\Action.lua"]=action;
        data[Helper+"\\"+Info]=HelperManifest(action);
        foreach(string name in Screens){
            if((name=="InGame.lua" || name=="MPList.lua" || name==CityStateScreen) && !File.Exists(Source(game,name)))continue;
            string s=File.ReadAllText(Source(game,name),Utf);
            if(name==CityStateScreen){
                if(!data.ContainsKey(DLC+@"\UI\InGame.lua"))continue;
                string popup=AttachCityState(s,Text(name).Replace("@REG@",reg));
                if(popup!=null)data[DLC+@"\UI\"+name]=Utf.GetBytes(popup);
                continue;
            }
            if(name=="InGame.lua" || name=="MPList.lua"){
                if(name=="InGame.lua" ? !CanAttachInGame(s) : !CanAttachPlayerRows(s))continue;
                data[DLC+@"\UI\"+name]=Utf.GetBytes(s+"\n"+Text(name).Replace("@REG@",reg));
                continue;
            }
            Compatible(!s.Contains("C5ML end of bridge") && !s.Contains("C5MLLobbyActions"));
            if(name=="MainMenu.xml")s=Menu(s);
            else if(name=="InstalledPanel.lua"){
                Compatible(!s.Contains("cmlVisibleMods"));
                const string listings="Modding.GetModBrowserInstalledListings()";
                s=Text(name)+Once(s,listings,"cmlVisibleMods("+listings+")");
            }
            else if(name=="ExitConfirm.lua"||name=="GameMenu.lua"){
                Compatible(!s.Contains("cmlConfirmedExit"));
                s=Text("exit").Replace("@REG@",reg)+Once(s,"UI.ExitGame();","cmlConfirmedExit();");
            }
            else {
                if(name!="MainMenu.lua")s=Changes(name,s.Replace("\r\n","\n"));
                if(name.EndsWith(".lua"))s=Text(name).Replace("@REG@",reg)+s;
            }
            data[DLC+@"\UI\"+name]=Utf.GetBytes(s);
        }
        return data;
    }
    static readonly Regex Pair=new Regex(@"""(?<k>[^""]+)""\s*""(?<v>(?:\\.|[^""\\])*)""");
    static string Value(Match m){return m.Groups["v"].Value.Replace(@"\\",@"\");}
    static bool Folder(string path){return !String.IsNullOrWhiteSpace(path) && Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]") && Directory.Exists(path);}
    static bool LooksLikeGame(string folder){
        return Folder(folder) && Processes.Any(n=>File.Exists(Path.Combine(folder,n+".exe")));
    }
    static void Try(Action a){
        try{a();}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(System.Security.SecurityException){}
    }
    public static string[] Libraries(IEnumerable<string> roots){
        var libs=new HashSet<string>(roots.Where(Folder),CI);
        var games=new HashSet<string>(CI);
        foreach(string root in libs.ToArray())foreach(string vdf in new[]{@"steamapps\libraryfolders.vdf",@"config\libraryfolders.vdf"}){
            Try(delegate{
                foreach(Match m in Pair.Matches(File.ReadAllText(Path.Combine(root,vdf)))){
                    if(Regex.IsMatch(m.Groups["k"].Value,@"^(path|\d+|BaseInstallFolder_\d+)$",RegexOptions.IgnoreCase)
                        && Folder(Value(m)))libs.Add(Value(m));
                }
            });
        }
        foreach(string root in libs)Try(delegate{
            string apps=Path.Combine(root,"steamapps");
            var names=new List<string>{"Sid Meier's Civilization V"};
            Try(delegate{
                foreach(Match m in Pair.Matches(File.ReadAllText(Path.Combine(apps,"appmanifest_8930.acf")))){
                    string name=Value(m);
                    if(CI.Equals(m.Groups["k"].Value,"installdir") && name.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
                        name!="." && name!=".." && name.Trim().Length>0)names.Insert(0,name);
                }
            });
            foreach(string name in names){
                string target=Path.Combine(apps,"common",name);
                if(LooksLikeGame(target))games.Add(Path.GetFullPath(target));
            }
        });
        return games.OrderBy(s=>s,CI).ToArray();
    }
    public static string[] Discover(){
        var roots=new List<string>{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")};
        var extra=new List<string>();
        foreach(string key in new[]{@"HKEY_CURRENT_USER\Software\",@"HKEY_LOCAL_MACHINE\Software\WOW6432Node\",@"HKEY_LOCAL_MACHINE\Software\"}){
            Try(delegate{roots.Add((string)Registry.GetValue(key+@"Valve\Steam",key.Contains("CURRENT_USER")?"SteamPath":"InstallPath",null));});
            Try(delegate{extra.Add((string)Registry.GetValue(key+@"Microsoft\Windows\CurrentVersion\Uninstall\Steam App 8930","InstallLocation",null));});
        }
        return Libraries(roots).Concat(extra.Where(LooksLikeGame).Select(Path.GetFullPath)).Distinct(CI).ToArray();
    }
    public static bool Running(){
        foreach(string name in Processes)foreach(var p in Process.GetProcessesByName(name))using(p)return true;
        return false;
    }
    static void Validate(string game){
        Check(LooksLikeGame(game) && File.Exists(Path.Combine(game,@"Assets\DLC\Expansion2\CvGameCore_Expansion2.dll")),
            UiText.WrongGame);
        bool old=Directory.Exists(Path.Combine(game,@"Assets\DLC\HostGuard"));
        foreach(string name in new[]{"StagingRoom.xml","StagingRoom.lua"})
            old|=Regex.IsMatch(File.ReadAllText(Source(game,name)),@"Host\s*Guard|HGBan|HGOverlay",RegexOptions.IgnoreCase);
        // Only identify known patched prototypes. No allow-list of game versions.
        if(!old)foreach(string n in Processes){
            string exe=Path.Combine(game,n+".exe");if(!File.Exists(exe))continue;
            using(var h=SHA256.Create())using(var f=File.OpenRead(exe))
                old|=new[]{"10AA04FF766BD43627B042D54A05C6489C094C0995D3AC3A867CECC4C76AB087",
                    "306D575B77C669ACF2396ACB9380B3B263DA648F0910675D10E44FB3DD3712C0",
                    "072E127B57AC8757423C5CA4BEBF88CF2AE3DA3BDD486287A7DC3EE9FE8DC3B4",
                    "BE26861CCD71AAD94F9710F46F2D681DC53B76F9A78D32B050650CBD8AA94DB3"}
                    .Contains(BitConverter.ToString(h.ComputeHash(f)).Replace("-",""));
        }
        Check(!old,UiText.Legacy);
    }
}
