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

[assembly: AssemblyTitle("Civ5 Mod Loader Setup")]
[assembly: AssemblyProduct("Civ5 Mod Loader")]
[assembly: AssemblyVersion(Channel.Version+".0")]
[assembly: AssemblyFileVersion(Channel.Version+".0")]

sealed class Setup {
    public readonly Window Window;
    readonly ComboBox games;
    readonly string profile;
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
    Plan plan;
    int serial;
    bool busy;
    Button Btn(string id){return (Button)Window.FindName(id);}
    TextBlock Label(string id){return (TextBlock)Window.FindName(id);}
    static string T(string ru,string en){return Engine.T(ru,en);}
    static Brush Color(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
    public Setup(string docs,string[] paths){
        profile=docs;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("setup"))Window=(Window)XamlReader.Load(stream);
        games=(ComboBox)Window.FindName("Games");
        foreach(string path in paths)games.Items.Add(path);
        if(paths.Length>0)games.SelectedIndex=0;
        Label("Docs").ToolTip=Label("Docs").Text=Path.Combine(profile,Engine.Helper);
        Btn("Ru").Click+=delegate{Translate(true);Scan();};Btn("En").Click+=delegate{Translate(false);Scan();};
        Btn("Browse").Click+=delegate{
            using(var dlg=new Forms.FolderBrowserDialog{Description=Label("GameTitle").Text,ShowNewFolderButton=false}){
                if(Directory.Exists(games.Text))dlg.SelectedPath=games.Text;
                if(dlg.ShowDialog()==Forms.DialogResult.OK){games.Text=dlg.SelectedPath;Scan();}
            }
        };
        Btn("Check").Click+=delegate{Scan();};
        Btn("Main").Click+=delegate{if(plan!=null)Run(plan.Mode);};
        Btn("Remove").Click+=delegate{Run(Mode.Remove);};
        timer.Tick+=delegate{Scan();};
        games.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler(delegate{
            if(busy || (plan!=null && String.Equals(games.Text.Trim().Trim('"'),plan.Game,StringComparison.OrdinalIgnoreCase)))return;
            ++serial;plan=null;Controls(false);timer.Stop();timer.Start();
        }));
        Window.Closing+=(s,e)=>{if(busy)e.Cancel=true;else timer.Stop();};
        Translate(Engine.Russian);
    }
    public void Translate(bool ru){
        Engine.Russian=ru;
        Label("Tagline").Text=T("Установщик","Setup")+"  ·  "+Engine.Release+"  ·  "+T("Тестовая версия","Test build");
        Label("GameTitle").Text=T("ПАПКА CIVILIZATION V","CIVILIZATION V FOLDER");
        Label("DocTitle").Text=T("СЛУЖЕБНЫЙ ПАКЕТ В ДОКУМЕНТАХ","HELPER PACKAGE IN DOCUMENTS");
        Label("Note").Text=T("Host Guard устанавливается отдельно. Моды, настройки и список банов сохранятся.",
            "Host Guard is installed separately. Your mods, settings and ban list will be preserved.");
        Btn("Ru").Foreground=Btn("En").Foreground=Color("#E7EFEA");
        Btn(ru?"Ru":"En").Foreground=Color("#E5C17E");
        Btn("Browse").Content=T("Обзор…","Browse…");Btn("Remove").Content=T("Удалить","Uninstall");
        Btn("Check").Content=T("Проверить","Check");Btn("Main").Content=T("Установить","Install");
        Controls(false);
    }
    void Controls(bool ready){
        games.IsEnabled=!busy;
        foreach(string n in new[]{"En","Ru","Browse","Check"})Btn(n).IsEnabled=!busy;
        Btn("Main").IsEnabled=ready && !busy;
        Btn("Remove").Visibility=ready && plan!=null && plan.Version!=null?Visibility.Visible:Visibility.Collapsed;
        Btn("Remove").IsEnabled=!busy;
    }
    void Message(string title,string details,string color){
        Label("Status").Text=title;
        ((Ellipse)Window.FindName("Dot")).Fill=Color(color);
        var text=(TextBox)Window.FindName("Details");text.Text=details;text.ScrollToHome();
    }
    void ShowPlan(Plan p){
        timer.Stop();plan=p;Controls(true);
        string title=T("Можно установить загрузчик","Ready to install");
        string details=T("Установщик добавит папку Assets\\DLC\\Civ5ModLoader в игру и служебный пакет в «Документы». Оригинальные файлы игры останутся без изменений.",
            "Setup will add Assets\\DLC\\Civ5ModLoader to the game and a helper in Documents. Original game files will stay unchanged.");
        if(p.Version!=null){
            title=T("Установлена версия ","Installed version ")+p.Version;
            details=p.Healthy?T("Все файлы загрузчика на месте и прошли проверку.","All loader files passed verification."):
                T("Некоторые файлы отсутствуют или отличаются. Восстановите загрузчик.","Some files are missing or changed. Repair the loader.");
            if(p.Mode==Mode.Update)details=T("Доступно обновление до версии ","Update available to version ")+Engine.Release;
        }
        if(p.Mode==Mode.Install && p.Remaining.Count>0){
            details=T("Служебный пакет уже есть в документах. Установщик добавит к нему выбранную игру. Другие копии сохранят свои файлы.",
                "A helper is already installed in Documents. Setup will register this game and keep the other copies intact.");
        }
        Btn("Main").Content=p.Mode==Mode.Install?T("Установить","Install"):p.Mode==Mode.Update?T("Обновить","Update"):T("Восстановить","Repair");
        Message(title,details,p.Mode==Mode.Repair && !p.Healthy?"#E8BE76":"#73D6AD");
    }
    void Scan(){
        timer.Stop();int id=++serial;plan=null;Controls(false);
        string path=games.Text.Trim().Trim('"');
        games.ToolTip=path;
        if(path.Length==0){Message(T("Укажите папку игры","Choose a game folder"),T("Выберите «Обзор» или вставьте путь к игре.","Browse or paste the path to your game."),"#E8BE76");return;}
        Message(T("Проверяем файлы…","Checking files…"),path,"#E8BE76");
        Task.Factory.StartNew(()=>Engine.Inspect(path,profile)).ContinueWith(t=>{
            Exception error=t.Exception==null?null:t.Exception.GetBaseException();
            if(serial!=id)return;
            if(error==null)ShowPlan(t.Result);
            else Message(T("Установка недоступна","Setup unavailable"),error.Message,"#FEAC91");
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    void Run(Mode mode){
        if(busy || plan==null)return;
        if(mode==Mode.Remove){
            string question=plan.Remaining.Count>0?
                T("Удалить загрузчик из выбранной игры? Общий служебный пакет останется для других копий.",
                  "Remove the loader from this game? The shared helper will remain available to other copies."):
                T("Удалить загрузчик и служебный пакет? Остальные моды останутся.",
                  "Remove the loader and its helper? Other mods will be kept.");
            if(MessageBox.Show(Window,question,"Civ5 Mod Loader",MessageBoxButton.YesNo,MessageBoxImage.Question,
                MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        }
        if(plan==null)return;
        timer.Stop();++serial;busy=true;Controls(false);
        var bar=(ProgressBar)Window.FindName("Progress");bar.Value=0;bar.Visibility=Visibility.Visible;
        Message(T("Обрабатываем файлы…","Processing files…"),T("Не закрывайте установщик.","Keep setup open."),"#E8BE76");
        string backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Civ5ModLoader\Backups");
        Plan shown=plan;string saved=null;
        Task.Factory.StartNew(delegate{
            saved=Engine.Apply(shown,mode,backup,i=>Window.Dispatcher.Invoke(new Action(()=>bar.Value=i)));
            return Engine.Inspect(shown.Game,profile);
        }).ContinueWith(t=>{
            busy=false;bar.Visibility=Visibility.Collapsed;
            if(t.IsFaulted){
                plan=null;Controls(false);
                Message(T("Проверьте состояние установки","Check installation status"),t.Exception.GetBaseException().Message,"#FEAC91");return;
            }
            ShowPlan(t.Result);
            string title=mode==Mode.Remove?T("Загрузчик удалён","Loader uninstalled"):mode==Mode.Update?T("Загрузчик обновлён","Loader updated"):
                mode==Mode.Repair?T("Проверка и восстановление завершены","Repair complete"):T("Загрузчик установлен","Loader installed");
            string details=mode==Mode.Remove?Label("Note").Text:T("Запустите игру и выберите «Сетевые модификации» в главном меню.","Launch the game and select Multiplayer Mods in the main menu.");
            if(saved!=null)details+="\n"+T("Резервная копия в ","Backup in ")+saved;
            Message(title,details,"#73D6AD");
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    [STAThread] public static void Main(string[] args){
        var app=new Application();
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if(String.IsNullOrEmpty(docs)){MessageBox.Show(T("Папка документов недоступна.","Documents folder unavailable."));return;}
        string profile=Path.Combine(docs,@"My Games\Sid Meier's Civilization 5");
        if(args.Length!=0){Handoff.Run(args,profile);return;}
        var ui=new Setup(profile,Engine.Discover());
        ui.Window.ContentRendered+=delegate{ui.Scan();};app.Run(ui.Window);
    }
}
