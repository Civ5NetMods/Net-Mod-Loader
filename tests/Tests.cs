using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading;
using System.Windows.Media.Imaging;

class Tests {
    static void Assert(bool condition,string name){if(!condition)throw new Exception(name);}
    static void Reject(Action f,string part){
        try{f();}catch(Exception e){if(e.Message.Contains(part))return;throw;}
        throw new Exception("Missing rejection "+part);
    }
    static void Put(string path,string content){
        Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path,content);
    }
    static void CheckChatEdit(string game,string room){
        byte[] before=File.ReadAllBytes(room);
        string original=File.ReadAllText(room);
        const string queue="local g_ChatInstances = {};";
        Action<string,bool> check=(source,expected)=>{
            Put(room,source);
            byte[] generated=Engine.Build(game)[Engine.DLC+@"\UI\StagingRoom.lua"];
            string lua=System.Text.Encoding.UTF8.GetString(generated);
            Assert(lua.Contains("cmlDispatch(\"suspend\")"),"Independent screen edits");
            Assert(System.Text.RegularExpressions.Regex.IsMatch(lua,@"(?m)^[ \t]*g_ChatInstances = \{\};$")==expected,"Lobby chat edit");
        };
        try {
            check("-- moved\n"+original,true);
            check(original+"\n"+queue,false);
            check(original.Replace(queue,"local otherQueue = {};"),false);
            check(original.Replace("ChatStack:ReleaseChild","OtherStack:ReleaseChild"),false);
        } finally { File.WriteAllBytes(room,before); }
    }
    static void CheckCityState(string game){
        string path=Engine.Source(game,Engine.CityStateScreen);
        string original=File.ReadAllText(path);
        Func<string,string> edit=s=>Engine.AttachCityState(s,"-- test bridge");
        string moved="-- relocated\n"+original.Replace("\r\n","\n");
        Assert(edit(moved)==moved.Replace("Events.SerialEventGameDataDirty.Add(OnGameDataDirty);","-- test bridge"),
            "City state redraw only");
        Assert(edit(moved.Replace("\n","\r\n"))!=null,"City state CRLF");
        Assert(edit(original.Replace("PopulateGiftChoices();","Other();"))==null &&
            edit(original.Replace("OnDisplay();","Other();"))==null &&
            edit(original.Replace("g_iMinorCivID","otherID"))==null &&
            edit(original+"\nfunction OnGiveButtonClicked() end")==null &&
            edit(original+"\nEvents.SerialEventGameDataDirty.Add(OnGameDataDirty);")==null,"Unsafe city state hooks");
        var saved=File.ReadAllBytes(path);
        try{
            foreach(bool missing in new[]{false,true}){
                if(missing)File.Delete(path);else Put(path,original.Replace("GiveStack","OtherStack"));
                var files=Engine.Build(game);
                Assert(!files.ContainsKey(Engine.DLC+@"\UI\"+Engine.CityStateScreen) &&
                    files.ContainsKey(Engine.DLC+@"\UI\InGame.lua"),"Optional city state UI");
            }
        }finally{File.WriteAllBytes(path,saved);}
    }
    static void CheckPlayerRowsAppend(string game){
        string path=Engine.Source(game,"MPList.lua");
        byte[] before=File.ReadAllBytes(path);
        string original=File.ReadAllText(path);
        Action<string> check=source=>{
            Put(path,source);
            string lua=System.Text.Encoding.UTF8.GetString(Engine.Build(game)[Engine.DLC+@"\UI\MPList.lua"]);
            Assert(lua.Contains("slot.playerRows=g_PlayerEntries"),"Independent player rows");
            Assert(lua.StartsWith(source+"\n",StringComparison.Ordinal),"MPList source must remain unchanged");
        };
        try {
            check("-- moved\n"+original.Replace("\r\n","\n"));
            check(original.Replace("\r\n","\n").Replace("\n","\r\n"));
            check(original+"\nContextPtr:SetShowHideHandler(other);");
        } finally { File.WriteAllBytes(path,before); }
    }
    static Button ButtonOf(Setup ui,string id){return (Button)ui.Window.FindName(id);}
    static bool Visible(Setup ui,string id){return ((UIElement)ui.Window.FindName(id)).Visibility==Visibility.Visible;}
    static void Click(Setup ui,string id){
        Assert(Visible(ui,id) && ButtonOf(ui,id).IsEnabled,"Unavailable "+id);
        ButtonOf(ui,id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void WaitFor(Setup ui,string caption){
        var loop=new DispatcherFrame();
        var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        var start=DateTime.UtcNow;
        poll.Tick+=delegate{
            if(Visible(ui,"Main") || (DateTime.UtcNow-start).TotalSeconds>12)loop.Continue=false;
        };
        poll.Start();Dispatcher.PushFrame(loop);poll.Stop();
        Assert(Visible(ui,"Main") && (string)ButtonOf(ui,"Main").Content==caption,
            "Expected "+caption+", got "+ButtonOf(ui,"Main").Content+" "+((TextBlock)ui.Window.FindName("Details")).Text);
    }
    static void Render(Setup ui,string file){
        var content=(FrameworkElement)ui.Window.Content;
        content.Measure(new Size(680,402));content.Arrange(new Rect(0,0,680,402));content.UpdateLayout();
        var bitmap=new RenderTargetBitmap(680,402,96,96,PixelFormats.Pbgra32);
        bitmap.Render(content);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(file))encoder.Save(stream);
    }
    static Setup Screen(Plan p,string caption,bool ru=true){
        var ui=new Setup(p.Profile,new[]{p.Game});
        ui.Translate(ru);ui.Scan();WaitFor(ui,caption);
        Assert(ui.Window.Title.Contains("Net Mod Loader"),"installer title");
        Assert(ui.Window.FindName("Check")==null && ui.Window.FindName("Docs")==null && !Visible(ui,"Games"),"compact UI");
        Assert(Visible(ui,"Remove")== (p.Version!=null),"Remove visibility");
        Assert(((TextBlock)ui.Window.FindName("Tagline")).Text.Contains(ru?"Тестовая":"Dev build")==String.IsNullOrEmpty(Channel.Repo),"build label");
        return ui;
    }
    static void Finish(Setup ui){
        Click(ui,"Main");
        Assert(!Visible(ui,"Footer") && Visible(ui,"Progress"),"running");
        WaitFor(ui,"Завершить");
        Assert(!Visible(ui,"Remove") && !Visible(ui,"Cancel") && !Visible(ui,"Folder") && !Visible(ui,"Languages"),"finish only");
    }
    static void SetupFlow(Plan p,string output){
        string workshop=Path.Combine(p.Profile,@"MODS\Net Mod Loader (v 1)");
        string setup=Path.Combine(workshop,"NetModLoaderSetup.exe");
        string manifest=Path.Combine(workshop,"NetModLoaderSetup.modinfo");
        Put(setup,"installer");Put(manifest,"workshop");
        var ui=Screen(p,"Установить");
        Render(ui,Path.Combine(output,"ru.png"));
        Finish(ui);Render(ui,Path.Combine(output,"finish.png"));
        Assert(Engine.Inspect(p.Game,p.Profile).Healthy,"UI installation");
        string browser=p.Location(Engine.DLC+@"\UI\InstalledPanel.lua");
        Assert(File.ReadAllText(browser).Contains("cmlVisibleMods(Modding.GetModBrowserInstalledListings())"),
            "filtered copy of stock mod list");
        Assert(File.Exists(Path.Combine(workshop,Engine.Info)) && File.Exists(Path.Combine(workshop,"Action.lua")) &&
            !Directory.Exists(Path.Combine(p.Profile,@"MODS\Net Mod Loader")),"reuse Workshop directory");
        ui=Screen(Engine.Inspect(p.Game,p.Profile),"Закрыть");
        Assert((string)ButtonOf(ui,"Remove").Content=="Удалить текущий","uninstall caption");
        Click(ui,"Remove");WaitFor(ui,"Удалить текущий");
        Assert(Visible(ui,"Cancel") && !Visible(ui,"Remove"),"confirm uninstall");
        Render(ui,Path.Combine(output,"confirm.png"));
        Click(ui,"Cancel");WaitFor(ui,"Закрыть");
        Click(ui,"Remove");Finish(ui);
        Assert(Engine.Inspect(p.Game,p.Profile).Version==null && !File.Exists(browser),"UI uninstall restores stock browser");
        Assert(File.ReadAllText(setup)=="installer" && File.ReadAllText(manifest)=="workshop" &&
            Directory.GetFiles(workshop).Length==2,"preserve unrecognized files in Workshop directory");
        File.Delete(setup);File.Delete(manifest);
        Engine.Russian=false;
    }
    static void Fixture(string g,string source){
        Put(Path.Combine(g,"CivilizationV_DX11.exe"),"placeholder");
        Put(Path.Combine(g,@"Assets\DLC\Expansion2\CvGameCore_Expansion2.dll"),"placeholder");
        foreach(string name in Engine.Screens){
            string dest=Engine.Source(g,name);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(Engine.Source(source,name),dest);
        }
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--fixture-exit")return Int32.Parse(args[1]);
        if(args.Length>0 && (args[0]=="--fixture-wait" || args[0]=="--update" || args[0]=="--fixture-remove" ||
            args[0]=="--remove-copy" || args[0]=="--fixture-progress"))return UpdateTests.Child(args);
        try{Test(args);return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static void Test(string[] args){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        foreach(var property in typeof(UiText).GetProperties()){
            Engine.Russian=true;
            var ru=(string)property.GetValue(null,null);
            Engine.Russian=false;
            var en=(string)property.GetValue(null,null);
            Assert(!String.IsNullOrWhiteSpace(ru) && !String.IsNullOrWhiteSpace(en) &&
                ru.Any(c=>c>='\u0400' && c<='\u04ff') && !en.Any(c=>c>='\u0400' && c<='\u04ff'),
                "Missing translation: "+property.Name);
        }
        foreach(bool ru in new[]{true,false}){
            Engine.Russian=ru;
            var error=new IOException("unexpected OS language");
            Assert(UiText.Describe(error)==UiText.FileAccess,"localized file error");
            Assert(UiText.Describe(new SetupProblem(UiText.CloseFirst))==UiText.CloseFirst,"specific setup error");
            var job=new Worker.Job{Op=5,Id="HostGuard",Installed=1};
            var summary=Worker.Execute(new[]{job},j=>{},j=>{throw error;}).Text();
            Assert(summary.Contains(UiText.FileAccess) && !summary.Contains(error.Message),"localized worker error");
        }
        Console.WriteLine("PASS RU/EN installer strings and queue failures");
        Engine.Russian=false;
        string original=args[0],output=args[1];
        foreach(string path in Engine.Discover()){
            Console.WriteLine(path);
            try{Console.WriteLine(Engine.Inspect(path,Path.Combine(output,"dummy-docs")).Mode);}
            catch(Exception e){Console.WriteLine(e.Message);}
        }
        string root=Path.Combine(output,"tests",Guid.NewGuid().ToString("N"));
        string steam=Path.Combine(root,"Steam"),alt=Path.Combine(root,"Library Two");
        string game=Path.Combine(alt,@"steamapps\common\Test Civ V"),other=Path.Combine(steam,@"steamapps\common\Sid Meier's Civilization V");
        string docs=Path.Combine(root,"TestDocs"),backups=Path.Combine(root,"Backups");
        Fixture(game,original);Fixture(other,original);
        Put(Path.Combine(steam,@"steamapps\libraryfolders.vdf"),"\"libraryfolders\"\n{\n\"1\" { \"path\" \""+alt.Replace("\\","\\\\")+"\" }\n}");
        Put(Path.Combine(alt,@"steamapps\appmanifest_8930.acf"),"\"installdir\" \"Test Civ V\"");
        Assert(Engine.Libraries(new[]{steam}).Length==2,"Modern VDF");
        Put(Path.Combine(steam,@"steamapps\libraryfolders.vdf"),"\"1\" \""+alt.Replace("\\","\\\\")+"\"");
        Assert(Engine.Libraries(new[]{steam}).Contains(game),"Old VDF");
        Console.WriteLine("PASS VDF modern + legacy, custom install directory");
        string room=Engine.Source(other,"StagingRoom.lua");
        CheckChatEdit(other,room);
        string world=File.ReadAllText(Engine.Source(other,"InGame.lua"));
        Assert(Engine.CanAttachInGame("-- relocated\n"+world),"InGame screen");
        string players=File.ReadAllText(Engine.Source(other,"MPList.lua"));
        CheckPlayerRowsAppend(other);
        CheckCityState(other);
        Assert(Engine.CanAttachPlayerRows("-- relocated\n"+players) &&
            !Engine.CanAttachPlayerRows(players+"\n"+players) &&
            !Engine.CanAttachPlayerRows(players.Replace("g_PlayerEntries","changed")) &&
            !Engine.CanAttachPlayerRows(players+"\nContextPtr:SetShutdown(other)"),"MPList row binding");
        Assert(!Engine.CanAttachInGame(world+"\n"+world) && !Engine.CanAttachInGame(world.Replace("OnActivePlayerTurnStart","changed")),"Ambiguous or missing InGame anchor");
        File.AppendAllText(room,"-- HostGuard");Reject(()=>Engine.Inspect(other,docs),"Legacy Host Guard");
        File.Copy(Engine.Source(original,"StagingRoom.lua"),room,true);
        string menu=Engine.Source(other,"MainMenu.xml");Put(menu,"<empty/>");
        Reject(()=>Engine.Inspect(other,docs),"Unsupported game UI");
        File.Copy(Engine.Source(original,"MainMenu.xml"),menu,true);
        var preserved=new[]{
            @"ModUserData\Civ5HostGuard-1.db",@"ModUserData\Civ5HostGuardNames-1.db",
            @"ModUserData\Civ5ModLoader-1.db",@"MODS\Other mod\action.lua",
            @"MODS\Host Guard (v 1)\Civ5HostGuard.dll",@"MODS\Host Guard (v 1)\C5ML.module",
            @"MODS\Host Guard (v 1)\HostGuard.modinfo",@"MODS\Host Guard (v 1)\C5MLHostGuardLobby.lua",
            @"MODS\Host Guard (v 1)\C5MLHostGuardLobby.xml",@"MODS\Host Guard (v 1)\C5MLHostGuardSession.lua",
            @"MODS\Host Guard (v 1)\C5MLHostGuardSession.xml"
        };
        // Treat user databases and independent modules as opaque files.
        foreach(string n in preserved)Put(Path.Combine(docs,n),n);
        Action checkProfile=()=>{
            foreach(string n in preserved)Assert(File.ReadAllBytes(Path.Combine(docs,n))
                .SequenceEqual(System.Text.Encoding.UTF8.GetBytes(n)),"Profile file changed: "+n);
        };
        Func<Plan> inspect=()=>Engine.Inspect(game,docs);
        var fresh=inspect();Assert(fresh.Mode==Mode.Install,"fresh");
        SetupFlow(fresh,output);
        string catalog=fresh.Location(Engine.DLC+"\\"+Engine.Lib);
        string helper=fresh.Location(Engine.Helper+@"\Action.lua");
        string receipt=fresh.Location(Engine.DLC+"\\"+Engine.Receipt);
        Put(catalog,"foreign");Reject(()=>inspect(),"ownership");File.Delete(catalog);
        File.WriteAllBytes(catalog,fresh.After[Engine.DLC+"\\"+Engine.Lib]);
        Assert(inspect().Mode==Mode.Install,"recognize a single interrupted catalog write");
        File.WriteAllBytes(receipt,fresh.After[Engine.DLC+"\\"+Engine.Receipt]);
        Assert(inspect().Mode==Mode.Repair && !inspect().Healthy,"interrupted first install");
        Engine.Apply(inspect(),Mode.Repair,backups,null);
        Assert(inspect().Healthy,"finish interrupted install");
        var goodReceipt=File.ReadAllBytes(receipt);
        Put(receipt,File.ReadAllText(receipt)+new string('A',64)+" ..\\outside\n");
        Reject(()=>Engine.InspectRemoval(game,docs),"ownership");
        File.WriteAllBytes(receipt,goodReceipt);
        string[] optional={"MPList.lua","InGame.lua",Engine.CityStateScreen};
        foreach(string name in optional)File.AppendAllText(Engine.Source(game,name),"\nContextPtr:SetShutdown(other)");
        string retired=fresh.Location(Engine.DLC+@"\UI\MPList.lua");
        byte[] owned=File.ReadAllBytes(retired);
        Put(retired,"foreign");Reject(()=>inspect(),"ownership");File.WriteAllBytes(retired,owned);
        Assert(!inspect().Healthy,"retired screens require repair");
        Reject(()=>Engine.Apply(inspect(),Mode.Repair,backups,i=>{if(i==100)throw new IOException();}),"rolled back");
        Assert(File.ReadAllBytes(retired).SequenceEqual(owned),"restore retired screen");
        Engine.Apply(inspect(),Mode.Repair,backups,null);
        Assert(inspect().Healthy && optional.All(n=>!File.Exists(fresh.Location(Engine.DLC+@"\UI\"+n))),"retired screens removed");
        foreach(string name in optional)File.Copy(Engine.Source(original,name),Engine.Source(game,name),true);
        Engine.Apply(inspect(),Mode.Repair,backups,null);
        string staging=Engine.Source(game,"StagingRoom.lua");
        Put(staging,"-- incompatible screen");
        var only=inspect();
        Assert(only.Mode==Mode.Remove && only.BuildError!=null,"offer removal when UI changes");
        Engine.Apply(only,Mode.Remove,backups,null);
        Assert(!File.Exists(receipt) && !File.Exists(retired),"remove without rebuilding");
        File.Copy(Engine.Source(original,"StagingRoom.lua"),staging,true);
        Engine.Apply(inspect(),Mode.Install,backups,null);
        Put(receipt,"C5ML-Setup/1\n"+Engine.Release+"\n");
        File.Delete(staging);
        Engine.Apply(Engine.InspectRemoval(game,docs),Mode.Remove,backups,null);
        Assert(!File.Exists(receipt) && !File.Exists(retired),"legacy removal without original screen");
        File.Copy(Engine.Source(original,"StagingRoom.lua"),staging,true);
        Console.WriteLine("PASS partial setup, receipt paths, retired screens, rollback and independent removal");
        Reject(()=>Engine.Apply(fresh,Mode.Install,backups,i=>{if(i>85)throw new IOException("injected");}),"rolled back");
        Assert(inspect().Mode==Mode.Install && !File.Exists(helper),"install rollback");
        Engine.Apply(inspect(),Mode.Install,backups,null);
        Assert(inspect().Healthy && File.ReadAllText(helper).Contains(catalog),"installed and path");
        string texture=fresh.Location(Engine.DLC+@"\UI\C5MLToggle.dds");
        byte[] dds=File.ReadAllBytes(texture);
        Assert(dds.Length==128+64*64*4 && BitConverter.ToUInt32(dds,0)==0x20534444 &&
            BitConverter.ToInt32(dds,12)==64 && BitConverter.ToInt32(dds,16)==64,"toggle DDS");
        Func<int,int,int> pixel=(x,y)=>128+(64*y+x)*4;
        Assert(dds[pixel(4,0)+3]==0 && dds[pixel(4,32)+3]==0 &&
            dds[pixel(43,16)]>240 && dds[pixel(21,48)]>240 &&
            dds[pixel(21,16)+1]>dds[pixel(21,16)+2]+60 &&
            Math.Abs(dds[pixel(43,48)]-dds[pixel(43,48)+2])<24,"toggle on/off positions");
        var sheet=File.ReadAllBytes(fresh.Location(Engine.DLC+@"\UI\C5MLPanel.dds"));
        Assert(sheet.Length==128+256*256*4 && BitConverter.ToUInt32(sheet,0)==0x20534444 &&
            BitConverter.ToInt32(sheet,12)==256 && BitConverter.ToInt32(sheet,16)==256,"panel DDS");
        Func<int,int,int> texel=(x,y)=>128+(256*y+x)*4;
        for(int i=0;i<2;i++){
            int x=i%4*64,y=i/4*64;
            Assert(sheet[texel(x,y)+3]==0 && sheet[texel(x+21,y+21)+3]==255 &&
                sheet[texel(x+21,y+1)+3]>128 && sheet[texel(x+21,y+41)+3]>128 &&
                sheet[texel(x+44,y+21)+3]==0 && sheet[texel(x+21,y+44)+3]==0,"43px module icon");
        }
        for(int i=2;i<12;i++)Assert(sheet[texel(i%4*64+21,i/4*64+21)+3]==0,"no bundled addon icon");
        int gold=texel(114,208);
        Assert(sheet[gold+2]>230 && sheet[gold+1]>165 && sheet[gold]<120,"yellow activation button");
        Render(Screen(inspect(),"Close",false),Path.Combine(output,"en.png"));
        byte[] firstReceipt=File.ReadAllBytes(receipt);
        string info=fresh.Location(Engine.Helper+"\\"+Engine.Info);
        Assert(File.ReadAllText(info).Contains("<Name>Net Mod Loader</Name>") &&
            File.ReadAllText(info).Contains("Assets/DLC/NetModLoader/Action.lua"),"helper brand and action");
        Assert(File.ReadAllText(fresh.Location(Engine.DLC+"\\"+Engine.Pkg)).Contains("Net Mod Loader"),"DLC name");
        string bilingual=File.ReadAllText(info);
        Assert(bilingual.Contains("Управление сетевыми модами") && bilingual.Contains("Local module manager"),"bilingual helper");
        string previousInfo=System.Text.RegularExpressions.Regex.Replace(bilingual,@" / [^<]+(?=</(?:Teaser|Description)>)","");
        Put(info,previousInfo);
        Assert(!inspect().Healthy,"recognize the previous English manifest");
        Put(info,previousInfo.Replace("Local module manager","Other tool"));
        Reject(()=>inspect(),"ownership");
        Put(info,bilingual);
        byte[] single=File.ReadAllBytes(helper),manifest=File.ReadAllBytes(info);
        var secondary=Engine.Inspect(other,docs);
        Assert(secondary.Mode==Mode.Install && secondary.Version==null && secondary.Remaining.Count==2,"folder not shared state");
        Reject(()=>Engine.Apply(secondary,Mode.Install,backups,i=>{if(i==100)throw new IOException("test");}),"rolled back");
        Assert(File.ReadAllBytes(helper).SequenceEqual(single) && inspect().Healthy,"rollback registration");
        Engine.Apply(secondary,Mode.Install,backups,null);
        Assert(Engine.Inspect(other,docs).Healthy && inspect().Healthy,"two copies");
        Assert(firstReceipt.SequenceEqual(File.ReadAllBytes(receipt)),"other game's receipt");
        string shared=File.ReadAllText(helper);
        string otherCatalog=secondary.Location(Engine.DLC+"\\"+Engine.Lib);
        Assert(shared.Contains(catalog) && shared.Contains(otherCatalog) && !shared.Contains("@CATALOG@"),"shared paths");
        string luaCases=Path.Combine(output,"helper-tests");
        Directory.CreateDirectory(luaCases);
        Put(Path.Combine(luaCases,"shared.lua"),shared);
        Put(Path.Combine(luaCases,"first.lua"),File.ReadAllText(fresh.Location(Engine.DLC+@"\Action.lua")));
        Put(Path.Combine(luaCases,"second.lua"),File.ReadAllText(secondary.Location(Engine.DLC+@"\Action.lua")));
        Engine.Apply(Engine.Inspect(other,docs),Mode.Remove,backups,null);
        Assert(File.ReadAllBytes(helper).SequenceEqual(single) && File.ReadAllBytes(info).SequenceEqual(manifest) &&
            inspect().Healthy && Engine.Inspect(other,docs).Mode==Mode.Install,"single helper restored");
        Engine.Apply(Engine.Inspect(other,docs),Mode.Install,backups,null);
        Reject(()=>Engine.Apply(inspect(),Mode.Remove,backups,i=>{if(i==100)throw new IOException("test");}),"rolled back");
        Assert(File.ReadAllText(helper)==shared && Engine.Inspect(other,docs).Healthy && inspect().Healthy,"rollback removal");
        Engine.Apply(inspect(),Mode.Remove,backups,null);
        Assert(Engine.Inspect(other,docs).Healthy && inspect().Mode==Mode.Install && !File.ReadAllText(helper).Contains(catalog),"reverse uninstall");
        Engine.Apply(Engine.Inspect(other,docs),Mode.Remove,backups,null);
        Assert(!File.Exists(info) && !File.Exists(helper),"last removal only");
        Put(helper,"-- unrelated");Reject(()=>inspect(),"ownership");File.Delete(helper);
        Engine.Apply(inspect(),Mode.Install,backups,null);
        Console.WriteLine("PASS shared helper, both uninstall orders, rollback, unrelated file");
        Engine.Apply(inspect(),Mode.Repair,backups,null);
        string receiptText=File.ReadAllText(receipt);
        Put(receipt,receiptText.Replace(Engine.Release,"99999.0.0"));Reject(()=>inspect(),"newer version");
        var newer=new Setup(docs,new[]{game});
        newer.Scan();WaitFor(newer,"Close");Assert(!Visible(newer,"Remove"),"no downgrade");
        Put(receipt,receiptText.Replace(Engine.Release,"0.0.0"));Put(catalog,"old DLL");File.Delete(helper);
        var old=inspect();Assert(old.Mode==Mode.Update,"update");Screen(old,"Update",false);
        Reject(()=>Engine.Apply(old,Mode.Update,backups,i=>{if(i==100)throw new IOException("test");}),"rolled back");
        Assert(File.ReadAllText(catalog)=="old DLL" && !File.Exists(helper) && inspect().Mode==Mode.Update,"update rollback");
        checkProfile();
        string backup=Engine.Apply(inspect(),Mode.Update,backups,null);
        Assert(File.ReadAllText(Path.Combine(backup,Engine.DLC,Engine.Lib))=="old DLL" && inspect().Healthy,"backup/update");
        checkProfile();
        var stale=inspect();File.Delete(catalog);File.Delete(texture);
        Reject(()=>Engine.Apply(stale,Mode.Remove,backups,null),"Files changed");
        Assert(!inspect().Healthy,"damage");Screen(inspect(),"Repair",false);
        Engine.Apply(inspect(),Mode.Repair,backups,null);Assert(inspect().Healthy,"repair");
        checkProfile();
        string foreign=fresh.Location(Engine.DLC+@"\Notes.txt");Put(foreign,"keep");
        Reject(()=>Engine.Apply(inspect(),Mode.Remove,backups,i=>{if(i>=93)throw new IOException("test");}),"rolled back");
        Assert(inspect().Healthy,"uninstall rollback");
        Engine.Apply(inspect(),Mode.Remove,backups,null);
        Assert(inspect().Mode==Mode.Install && !File.Exists(texture) && File.ReadAllText(foreign)=="keep","uninstall");
        checkProfile();
        foreach(string name in Engine.Screens)Assert(File.ReadAllBytes(Engine.Source(game,name)).SequenceEqual(File.ReadAllBytes(Engine.Source(original,name))),name);
        ModuleTests.Run(root);
        UpdateTests.Run(root,game,other,docs,backups,output);
        checkProfile();
        Console.WriteLine("PASS conflicts, ownership, two games, downgrade, stale state, backups");
        Console.WriteLine("PASS install, update, repair, uninstall, injected rollbacks, settings, Host Guard package, bans, nickname history, UI unchanged");
        Console.WriteLine("PASS RU/EN rendering. Test data in "+root);
    }
}
