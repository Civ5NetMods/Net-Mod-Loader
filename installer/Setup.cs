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
    static string T(string ru,string en){return Engine.T(ru,en);}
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
        Btn("Browse").Content=editing?T("Обзор…","Browse…"):T("Изменить","Change");
    }
    public void Translate(bool ru){
        Engine.Russian=ru;
        Label("Tagline").Text=T("Версия ","Version ")+Engine.Release+(dev?T("  ·  Тестовая сборка без каталога","  ·  Dev build without catalog"):"");
        Label("GameTitle").Text=T("ПАПКА CIVILIZATION V","CIVILIZATION V FOLDER");
        Btn("Ru").Foreground=Btn("En").Foreground=Color("#E7EFEA");
        Btn(ru?"Ru":"En").Foreground=Color("#E5C17E");
        Btn("Remove").Content=T("Удалить текущий","Uninstall current");
        Btn("Cancel").Content=T("Отмена","Cancel");
        more.Header=T("Подробности","Details");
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
        if(p.Mode==Mode.Install){
            Message(T("Игра обнаружена","Game found"),T("Устанавливайте сетевые модификации прямо из главного меню Civilization V.",
                "Install multiplayer mods directly from the Civilization V main menu."));
            ActionButton(T("Установить","Install"),()=>Run(Mode.Install));
        }else if(p.Healthy){
            Message(T("Net Mod Loader уже установлен","Net Mod Loader is already installed"),
                T("Версия ","Version ")+p.Version+T(" готова к работе."," is ready to use."));
            ActionButton(T("Закрыть","Close"),Window.Close);
        }else if(p.OtherChannel){
            Message(dev?T("Установлена официальная сборка","Official build installed"):T("Установлена тестовая сборка","Dev build installed"),
                T("Версия ","Version ")+p.Version+T(". Этот установщик заменит сборку.",". This installer will replace the build."),"#E8BE76");
            ActionButton(dev?T("Перейти на тестовую","Switch to dev"):T("Перейти на официальную","Switch to official"),()=>Confirm(p.Mode));
        }else if(p.Mode==Mode.Update){
            Message(T("Доступно обновление","Update available"),
                T("Установлена версия ","Installed version ")+p.Version+T(". Новая версия ",". New version ")+Engine.Release+
                T(".\nМоды и настройки сохранятся.",".\nMods and settings will be kept."));
            ActionButton(T("Обновить","Update"),()=>Run(Mode.Update));
        }else{
            Message(T("Требуется восстановление","Repair needed"),
                T("Некоторые файлы загрузчика отсутствуют или изменены.\nМоды и настройки сохранятся.",
                "Some loader files are missing or changed.\nMods and settings will be kept."),"#E8BE76");
            ActionButton(T("Восстановить","Repair"),()=>Run(Mode.Repair));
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
            Message(T("Укажите папку игры","Choose a game folder"),T("Нажмите «Обзор…» или вставьте путь к игре.","Browse or paste the path to the game."),"#E8BE76");return;
        }
        if(GameRunning()){
            Message(T("Закройте Civilization V","Close Civilization V"),T("Проверка продолжится автоматически.","The check will resume automatically."),"#E8BE76");
            wait.Start();return;
        }
        Message(T("Проверяем файлы…","Checking files…"),"","#E8BE76");
        Task.Factory.StartNew(()=>Engine.Inspect(path,profile)).ContinueWith(t=>{
            Exception error=t.Exception==null?null:t.Exception.GetBaseException();
            if(serial!=id)return;
            if(error==null)ShowPlan(t.Result);
            else if(error is NewerLoaderException){
                Message(T("Установлена более новая версия","A newer version is installed"),error.Message);
                ActionButton(T("Закрыть","Close"),Window.Close);
            }else Failure(error,true);
        },TaskScheduler.FromCurrentSynchronizationContext());
    }
    void Failure(Exception error,bool scan){
        Screen(true);
        string hint=error is InvalidOperationException?error.Message.Split('\n')[0]:
            error is UnauthorizedAccessException?T("Проверьте права доступа к папкам.","Check folder permissions."):
            T("Проверьте папку игры и повторите попытку.","Check the game folder and try again.");
        Message(scan?T("Установка недоступна","Setup unavailable"):T("Не удалось завершить операцию","Operation failed"),hint,"#FEAC91");
        ((TextBox)Window.FindName("Diagnostic")).Text=error.Message;
        Show("More",error.Message!=hint);
        ActionButton(T("Повторить","Retry"),Scan);
    }
    void Confirm(Mode mode){
        Plan shown=plan;
        Screen(false);
        if(mode==Mode.Remove){
            Message(T("Удалить Net Mod Loader?","Uninstall Net Mod Loader?"),
                T("Пункт «Сетевые модификации» исчезнет из главного меню выбранной игры. Моды и их настройки останутся.",
                  "Multiplayer Mods will disappear from the selected game's main menu. Your mods and settings will be kept."),"#E8BE76");
        }else{
            Message(T("Заменить сборку загрузчика?","Replace the installed build?"),
                dev?T("Тестовая сборка отключит каталог и обновления с GitHub. Официальные моды перестанут работать.",
                      "The dev build disables the catalog and GitHub updates. Official mods will stop working."):
                    T("Включится каталог модов. Моды с тестовой подписью перестанут работать.",
                      "The catalog will be enabled. Mods signed with test keys will stop working."),"#E8BE76");
        }
        Show("Cancel",true);Btn("Cancel").Focus();
        ActionButton(mode==Mode.Remove?(string)Btn("Remove").Content:T("Заменить","Replace"),delegate{plan=shown;Run(mode);});
    }
    void Run(Mode mode){
        if(busy || plan==null)return;
        if(GameRunning()){Scan();return;}
        Plan shown=plan;
        Screen(false,true);bar.Value=0;
        Message(mode==Mode.Remove?T("Удаляем загрузчик…","Uninstalling…"):
            mode==Mode.Update?T("Обновляем загрузчик…","Updating…"):
            mode==Mode.Repair?T("Восстанавливаем загрузчик…","Repairing…"):T("Устанавливаем загрузчик…","Installing…"),
            T("Не закрывайте установщик.","Keep setup open."),"#E8BE76");
#if ISOLATED_TESTS
        string backup=Path.Combine(profile,"TestBackups");
#else
        string backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");
#endif
        Task.Factory.StartNew(delegate{
            Engine.Apply(shown,mode,backup,i=>Window.Dispatcher.Invoke(new Action(()=>bar.Value=i)));
            var result=Engine.Inspect(shown.Game,profile);
            if(mode==Mode.Remove?result.Version!=null:!result.Healthy)
                throw new InvalidOperationException(T("Проверьте состояние установки.","Check the installation."));
        }).ContinueWith(t=>{
            if(t.IsFaulted){Failure(t.Exception.InnerException,false);return;}
            Screen(false);
            string title=mode==Mode.Remove?T("Загрузчик удалён","Loader uninstalled"):
                shown.OtherChannel?T("Сборка заменена","Build replaced"):
                mode==Mode.Update?T("Загрузчик обновлён","Loader updated"):
                mode==Mode.Repair?T("Загрузчик восстановлен","Loader repaired"):T("Установка завершена","Installation complete");
            Message(title,mode==Mode.Remove?T("Ваши моды и настройки сохранены.","Your mods and settings were kept."):
                T("Запустите Civilization V и выберите «Сетевые модификации» в главном меню.",
                  "Launch Civilization V and select Multiplayer Mods in the main menu."));
            ActionButton(T("Завершить","Finish"),Window.Close);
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
