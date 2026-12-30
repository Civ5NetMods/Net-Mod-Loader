using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Path=System.IO.Path;

[assembly: AssemblyTitle("Net Mod Loader Setup")]
[assembly: AssemblyProduct("Net Mod Loader")]
[assembly: AssemblyVersion(Channel.Version+".0")]
[assembly: AssemblyFileVersion(Channel.Version+".0")]

sealed class Setup {
    public readonly Window Window;
    readonly ComboBox games;
    readonly string profile;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
    readonly DispatcherTimer wait=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    readonly ProgressBar bar;
    readonly Expander more;
    readonly bool dev=String.IsNullOrEmpty(Channel.Repo);
    int serial;
    bool busy,editing,locked;
    Action primary;
    Plan plan;
    Button Btn(string id){return (Button)Window.FindName(id);}
    TextBlock Label(string id){return (TextBlock)Window.FindName(id);}
    static Brush Color(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
    void Show(string name,bool visible){
        ((UIElement)Window.FindName(name)).Visibility=visible?Visibility.Visible:Visibility.Collapsed;
    }
    public Setup(string docs,string[] paths){
        profile=docs;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("setup"))Window=(Window)XamlReader.Load(stream);
        games=(ComboBox)Window.FindName("Games");
        bar=(ProgressBar)Window.FindName("Progress");
        more=(Expander)Window.FindName("More");
        foreach(string path in paths)games.Items.Add(path);
        if(paths.Length>0)games.SelectedIndex=0;
        editing=paths.Length!=1;
        Btn("Ru").Click+=delegate{Translate(true);Scan();};
        Btn("En").Click+=delegate{Translate(false);Scan();};
        Btn("Browse").Click+=delegate{
            if(!editing){editing=true;Folder();games.Focus();return;}
            using(var dlg=new Forms.FolderBrowserDialog{Description=Label("GameTitle").Text,ShowNewFolderButton=false}){
                if(Directory.Exists(games.Text))dlg.SelectedPath=games.Text;
                if(dlg.ShowDialog()==Forms.DialogResult.OK){games.Text=dlg.SelectedPath;Scan();}
            }
        };
        Btn("Main").Click+=delegate{if(primary!=null)primary();};
        Btn("Remove").Click+=delegate{if(plan!=null)Confirm(Mode.Remove);};
        Btn("Cancel").Click+=delegate{Scan();};
        timer.Tick+=delegate{Scan();};
        wait.Tick+=delegate{if(!GameRunning())Scan();};
        games.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler(delegate{
            if(locked || (plan!=null && String.Equals(Game,plan.Game,StringComparison.OrdinalIgnoreCase)))return;
            Reset();timer.Start();
        }));
        Window.Closing+=(s,e)=>{if(busy)e.Cancel=true;else{locked=true;Reset();}};
        Translate(Engine.Russian);
    }
    string Game { get{return games.Text.Trim().Trim('"');} }
    void Folder(){
        Label("GamePath").ToolTip=Label("GamePath").Text=Game;
        Show("GamePath",!editing);Show("Games",editing);
        Btn("Browse").Content=editing?UiText.Browse:UiText.Change;
    }
    public void Translate(bool ru){
        Engine.Russian=ru;
        Label("Tagline").Text=UiText.Version+Engine.Release+(dev?UiText.DevSuffix:"");
        Label("GameTitle").Text=UiText.Folder;
        Btn("Ru").Foreground=Btn("En").Foreground=Color("#E7EFEA");
        Btn(ru?"Ru":"En").Foreground=Color("#E5C17E");
        Btn("Remove").Content=UiText.UninstallCurrent;
        Btn("Cancel").Content=UiText.Cancel;
        more.Header=UiText.Details;
        Folder();
    }
    void Reset(){
        timer.Stop();wait.Stop();++serial;
        primary=null;plan=null;
        Show("Main",false);Show("Remove",false);Show("Cancel",false);
        Show("More",false);more.IsExpanded=false;
    }
    void Screen(bool initial,bool progress=false){
        Reset();locked=!initial;busy=progress;
        Show("Languages",initial);Show("Folder",initial);
        Show("Footer",!progress);Show("Progress",progress);
    }
    void ActionButton(string caption,Action action){
        Btn("Main").Content=caption;primary=action;Show("Main",true);
    }
    void Message(string title,string details,string color="#73D6AD"){
        Label("Status").Text=title;
        ((Ellipse)Window.FindName("Dot")).Fill=Color(color);
        Label("Details").Text=details;
    }
    void ShowPlan(Plan p){
        plan=p;
        Show("Remove",p.Version!=null);
        if(p.Mode==Mode.Remove){
            Message(UiText.Version+p.Version,p.BuildError,"#E8BE76");
            ActionButton(UiText.Close,Window.Close);
        }else if(p.Mode==Mode.Install){
            Message(UiText.Found,UiText.InstallHint);
            ActionButton(UiText.Install,()=>Run(Mode.Install));
        }else if(p.Healthy){
            Message(UiText.Installed,
                UiText.Version+p.Version+UiText.Ready);
            ActionButton(UiText.Close,Window.Close);
        }else if(p.OtherChannel){
            Message(dev?UiText.OfficialInstalled:UiText.DevInstalled,
                UiText.Version+p.Version+UiText.ReplaceHint,"#E8BE76");
            ActionButton(dev?UiText.SwitchToDev:UiText.SwitchToOfficial,()=>Confirm(p.Mode));
        }else if(p.Mode==Mode.Update){
            Message(UiText.Available,
                UiText.InstalledVersion+p.Version+UiText.NewVersion+Engine.Release+
                UiText.KeepSettings);
            ActionButton(UiText.Update,()=>Run(Mode.Update));
        }else{
            Message(UiText.RepairNeeded,
                UiText.Damage,"#E8BE76");
            ActionButton(UiText.Repair,()=>Run(Mode.Repair));
        }
    }
    static bool GameRunning(){
#if ISOLATED_TESTS
        return false;
#else
        return Engine.Running();
#endif
    }
    public void Scan(){
        Screen(true);Folder();
        int id=serial;
        string path=Game;
        if(path.Length==0){
            Message(UiText.ChooseFolder,UiText.PathHint,"#E8BE76");return;
        }
        if(GameRunning()){
            Message(UiText.CloseGame,UiText.Resume,"#E8BE76");
            wait.Start();return;
        }
        Message(UiText.CheckFiles,"","#E8BE76");
        Task.Factory.StartNew(()=>Engine.Inspect(path,profile)).ContinueWith(t=>{
            Exception error=t.Exception==null?null:t.Exception.GetBaseException();
            if(serial!=id)return;
            if(error==null)ShowPlan(t.Result);
            else if(error is NewerLoaderException){
                Message(UiText.NewerInstalled,error.Message);
                ActionButton(UiText.Close,Window.Close);
            }else Failure(error,true);
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    void Failure(Exception error,bool scan){
        Screen(true);
        string detail=UiText.Describe(error);
        string hint=detail==UiText.Unexpected?UiText.CheckFolder:detail.Split('\n')[0];
        Message(scan?UiText.Unavailable:UiText.Failed,hint,"#FEAC91");
        if(!(error is SetupProblem))detail+="\n"+UiText.ErrorCode+"0x"+error.HResult.ToString("X8");
        ((TextBox)Window.FindName("Diagnostic")).Text=detail;
        Show("More",detail!=hint);
        ActionButton(UiText.Retry,Scan);
    }
    void Confirm(Mode mode){
        Plan shown=plan;
        Screen(false);
        if(mode==Mode.Remove){
            Message(UiText.UninstallTitle,
                UiText.UninstallHint,"#E8BE76");
        }else{
            Message(UiText.ReplaceTitle,
                dev?UiText.DevHint:
                    UiText.OfficialHint,"#E8BE76");
        }
        Show("Cancel",true);Btn("Cancel").Focus();
        ActionButton(mode==Mode.Remove?(string)Btn("Remove").Content:UiText.Replace,delegate{plan=shown;Run(mode);});
    }
    void Run(Mode mode,string preparedBackup=null){
        if(busy || plan==null)return;
        if(GameRunning()){Scan();return;}
        Plan shown=plan;
        Screen(false,true);bar.Value=0;
        Message(mode==Mode.Remove?UiText.Uninstalling:
            mode==Mode.Update?UiText.Updating:
            mode==Mode.Repair?UiText.Repairing:UiText.Installing,
            UiText.StayOpen,"#E8BE76");
#if ISOLATED_TESTS
        string backup=Path.Combine(profile,"TestBackups");
#else
        string backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");
#endif
        bool handedOff=false;
        Task.Factory.StartNew(delegate{
            if(mode==Mode.Remove && preparedBackup==null && Handoff.StartRemoval(shown,backup)){
                handedOff=true;
                return;
            }
            Engine.Apply(shown,mode,backup,i=>Window.Dispatcher.Invoke(new Action(()=>bar.Value=i)),preparedBackup);
            // Apply already verified every removal target, including shared files.
            if(mode!=Mode.Remove && !Engine.Inspect(shown.Game,profile).Healthy)
                throw new SetupProblem(UiText.CheckState);
        }).ContinueWith(t=>{
            if(t.IsFaulted){Failure(t.Exception.InnerException,false);return;}
            Screen(false);
            if(handedOff){Window.Close();return;}
            string title=mode==Mode.Remove?UiText.Removed:
                shown.OtherChannel?UiText.Replaced:
                mode==Mode.Update?UiText.Updated:
                mode==Mode.Repair?UiText.Repaired:UiText.Complete;
            string detail=mode==Mode.Remove?UiText.SettingsKept:UiText.StartGame;
            if(shown.Subscription==WorkshopSubscription.Result.Unknown)
                detail+="\n"+UiText.WorkshopWarning+"Net Mod Loader";
            Message(title,detail);
            ActionButton(UiText.Finish,Window.Close);
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    [STAThread] public static void Main(string[] args){
        var app=new Application();
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if(String.IsNullOrEmpty(docs)){MessageBox.Show(UiText.DocumentsUnavailable);return;}
        string profile=Path.Combine(docs,@"My Games\Sid Meier's Civilization 5");
        if(args.Length>0 && args[0]=="--remove-copy"){
            try{
                string backup;
                string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");
                var target=Handoff.ReceiveRemoval(args,profile,root,out backup);
                var resumed=new Setup(profile,new[]{target.Game});
                resumed.Window.ContentRendered+=delegate{resumed.plan=target;resumed.Run(Mode.Remove,backup);};
                app.Run(resumed.Window);
            }catch(Exception e){MessageBox.Show(UiText.Describe(e),"Net Mod Loader");Environment.ExitCode=1;}
            return;
        }
        if(args.Length!=0){Handoff.Run(args,profile);return;}
        var ui=new Setup(profile,Engine.Discover());
        ui.Window.ContentRendered+=delegate{ui.Scan();};app.Run(ui.Window);
    }
}
