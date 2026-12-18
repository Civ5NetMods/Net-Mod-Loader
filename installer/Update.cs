using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

sealed class ReleaseFeed {
    public readonly string Root,Repo;
    public readonly Update.Get Get;
    readonly string updates,modules;
    public ReleaseFeed(string root,string repo,string updates,string modules,Update.Get get){
        if(!Regex.IsMatch(repo,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z"))throw new InvalidDataException();
        Root=Path.Combine(root,repo);
        Repo=repo;Get=get;this.updates=updates;this.modules=modules;
        Directory.CreateDirectory(Root);
    }
    public string Cache {get{return Path.Combine(Root,"versions.json");}}
    public Dictionary<string,ReleaseInfo> Load(bool refresh){
        var fi=new FileInfo(Cache);
        if(!refresh && fi.Exists && fi.Length>0 && fi.Length<=VersionCatalog.Limit){
            try{
                var age=DateTime.UtcNow-fi.LastWriteTimeUtc;
                if(age>=TimeSpan.Zero && age<TimeSpan.FromHours(24))
                    return VersionCatalog.Verify(File.ReadAllBytes(Cache),updates,modules);
            }catch(InvalidDataException){}catch(IOException){}
        }
        byte[] file=Get("https://raw.githubusercontent.com/"+Repo+"/main/versions.json",VersionCatalog.Limit,null);
        var entries=VersionCatalog.Verify(file,updates,modules);
        Update.Save(Cache,file);
        return entries;
    }
}

sealed class Update {
    readonly ReleaseFeed feed;
    readonly string current,module,asset,source;
    public const string SetupName="NetModLoaderSetup.exe";
    public delegate byte[] Get(string url,int max,Action<int> progress);
    public Update(ReleaseFeed feed,string version,string module=null){
        this.feed=feed;current=version;this.module=module;
        asset=module==null?SetupName:module+".zip";
        source="https://github.com/"+(module==null?feed.Repo:ModulePackage.Repository(feed.Repo,module))+"/releases/";
    }
    public static byte[] Fetch(string url,int max,Action<int> progress){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var clock=Stopwatch.StartNew();
        for(int hops=0;hops<6;hops++){
            var uri=new Uri(url);
            if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
               (uri.Host!="github.com" && !uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="NetModLoader/"+Channel.Version;req.AllowAutoRedirect=false;
            req.Timeout=12000;req.ReadWriteTimeout=12000;
            using(var response=(HttpWebResponse)req.GetResponse()){
                int code=(int)response.StatusCode;
                if(code==301 || code==302 || code==303 || code==307 || code==308){
                    url=new Uri(uri,response.Headers["Location"]).AbsoluteUri;continue;
                }
                if(code!=200 || response.ContentLength>max)throw new InvalidDataException();
                using(var input=response.GetResponseStream())using(var bytes=new MemoryStream()){
                    byte[] buf=new byte[32768];int n;
                    while((n=input.Read(buf,0,buf.Length))>0){
                        if(clock.Elapsed.TotalSeconds>90 || bytes.Length+n>max)throw new InvalidDataException();
                        bytes.Write(buf,0,n);
                        if(progress!=null)progress((int)(bytes.Length*100/max));
                    }
                    if(response.ContentLength>=0 && bytes.Length!=response.ContentLength)throw new EndOfStreamException();
                    return bytes.ToArray();
                }
            }
        }
        throw new InvalidDataException();
    }
    internal static void Save(string dest,byte[] bytes){
        string temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
            if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public string FileFor(ReleaseInfo x){
        return Path.Combine(feed.Root,x.sha256,asset);
    }
    public bool Ready(ReleaseInfo x){
        if(!File.Exists(FileFor(x)))return false;
        using(var f=File.OpenRead(FileFor(x)))return x.Valid(f);
    }
    public int Run(int op,string expected,Action<int> progress,Action<ReleaseInfo> show,Action<string> launch,
        ModulePackage package=null,Action<Dictionary<string,byte[]>> apply=null,
        Dictionary<string,ReleaseInfo> snapshot=null){
        if((module==null)!=(package==null))throw new InvalidDataException();
        var entries=snapshot??feed.Load(op==2);
        ReleaseInfo x;
        if(!entries.TryGetValue(module??VersionCatalog.Loader,out x) || x.product!=(module??VersionCatalog.Loader))return 9;
        int order=module==null?new Version(x.version).CompareTo(new Version(current)):Int32.Parse(x.version).CompareTo(Int32.Parse(current));
        if(order<0)return 1;
        show(x);
        if(order==0)return 1;
        if(op>=3 && expected!=x.DisplayVersion())return 2;
        if(op==3 && !Ready(x)){
            byte[] data=feed.Get(source+"download/v"+x.DisplayVersion()+"/"+asset,x.size,progress);
            using(var f=new MemoryStream(data))if(!x.Valid(f))throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(FileFor(x)));
            Save(FileFor(x),data);
        }
        if(!Ready(x))return 2;
        if(package!=null){
            Dictionary<string,byte[]> next;
            using(var f=File.OpenRead(FileFor(x))){
                if(!x.Valid(f))throw new InvalidDataException();
                next=package.Unpack(f,Int32.Parse(x.version));
            }
            if(op!=4)return 3;
            apply(next);
            return 4;
        }
        if(op!=4)return 3;
        // Hold the exact verified file open without write or delete sharing through process creation.
        using(var f=File.OpenRead(FileFor(x))){
            if(!x.Valid(f))throw new InvalidDataException();
            launch(FileFor(x));
        }
        return 4;
    }
}

static class Worker {
    static void Put(MemoryMappedViewAccessor view,int offset,string s){
        byte[] bytes=Encoding.UTF8.GetBytes(s+"\0");view.WriteArray(offset,bytes,0,bytes.Length);
    }
    internal static void StartSetup(string path,int pid,bool remove=false){
        string token=Guid.NewGuid().ToString("N");
        using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\C5ML.Setup."+token)){
            var start=new ProcessStartInfo(path,(remove?"--remove ":"--update ")+pid+" "+token){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)};
            using(var setup=Process.Start(start)){
                for(int i=0;i<120;i++){
                    if(ready.WaitOne(250))return;
                    if(setup.HasExited)break;
                }
                throw new IOException("Setup did not acknowledge the handoff");
            }
        }
    }
    static bool Russian {get{return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";}}
    static void Notify(string message,bool ok){
        System.Windows.Forms.MessageBox.Show(message,"Net Mod Loader",System.Windows.Forms.MessageBoxButtons.OK,
            ok?System.Windows.Forms.MessageBoxIcon.Information:System.Windows.Forms.MessageBoxIcon.Warning);
    }
    static readonly string[] Games={"CivilizationV","CivilizationV_DX11","CivilizationV_Tablet"};
    sealed class GameRunningException : IOException {}
    static void CheckGames(int allowed){
        foreach(var name in Games)foreach(var p in Process.GetProcessesByName(name))using(p)
            if(p.Id!=allowed)throw new GameRunningException();
    }
    const string WorkerFile=Engine.DLC+@"\C5MLUpdate.exe";
    static string LoaderBackups {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");}
    }
    static Plan LoaderPlan(Process game){
        if(!Games.Contains(game.ProcessName,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException();
        CheckGames(game.Id);
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if(String.IsNullOrEmpty(docs))throw new IOException();
        var plan=Engine.Inspect(Path.GetDirectoryName(game.MainModule.FileName),
            Path.Combine(docs,@"My Games\Sid Meier's Civilization 5"));
        if(plan.Version!=Engine.Release || plan.Before[WorkerFile]==null ||
            !plan.Before[WorkerFile].SequenceEqual(File.ReadAllBytes(typeof(Worker).Assembly.Location)))
            throw new InvalidDataException();
        return plan;
    }
    static void StartRemoval(int pid){
        using(var game=Process.GetProcessById(pid)){
            var plan=LoaderPlan(game);
            if(!String.Equals(plan.Location(WorkerFile),typeof(Worker).Assembly.Location,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            // The installed executable must exit before the uninstaller can remove it.
            string backup=Engine.CreateBackup(plan,LoaderBackups);
            string copy=Path.Combine(backup,WorkerFile);
            using(var locked=File.OpenRead(copy)){
                Engine.VerifyBackup(plan,LoaderBackups,backup);
                StartSetup(copy,pid,true);
            }
        }
    }
    internal static void FinishRemoval(Plan plan,string backups,string backup,Func<bool> wait){
        if(plan.Version!=Engine.Release)throw new InvalidDataException();
        Engine.VerifyBackup(plan,backups,backup);
        if(!wait())throw new TimeoutException(Engine.T("Игра ещё работает. Удаление отменено.","Game still running. Removal cancelled."));
        Engine.Apply(plan,Mode.Remove,backups,null,backup);
    }
    static int RemoveLoader(int pid,string token){
        if(!Regex.IsMatch(token,@"\A[a-f0-9]{32}\z"))return 5;
        string self=typeof(Worker).Assembly.Location;
        string suffix="\\"+WorkerFile;
        if(!self.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))return 5;
        string backup=self.Substring(0,self.Length-suffix.Length);
        bool acknowledged=false;
        try{
            using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+token))
            using(var game=Process.GetProcessById(pid)){
                var plan=LoaderPlan(game);
                FinishRemoval(plan,LoaderBackups,backup,delegate{
                    ready.Set();acknowledged=true;
                    return game.WaitForExit(120000);
                });
            }
            Notify(Engine.T("Загрузчик удалён. Моды и настройки сохранены.\nРезервная копия: ",
                "Loader removed. Mods and settings kept.\nBackup: ")+backup,true);
            return 0;
        }catch(Exception e){
            if(acknowledged)Notify(e.Message,false);
            return 5;
        }
    }
    static void FinishModule(ModulePackage package,Dictionary<string,byte[]> next,int pid,MemoryMappedViewAccessor view){
        package.Prepare(next);
        using(var game=Process.GetProcessById(pid)){
            if(!Games.Contains(game.ProcessName,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException();
            CheckGames(pid);
            // The DLL polls this flag while this worker waits for the game to release its files.
            view.Write(4096,1);
            try{
                if(!game.WaitForExit(120000))throw new TimeoutException();
                string backup;
                using(var gate=new Mutex(false,@"Local\NetModLoader.Setup.1")){
                    bool locked=false;
                    try{
                        try{locked=gate.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                        if(!locked)throw new IOException("Setup busy");
                        CheckGames(-1);
                        backup=package.Apply(next,null);
                    }finally{if(locked)gate.ReleaseMutex();}
                }
                string title=next==null?(Russian?"Мод удалён.":"Module removed."):(Russian?"Мод обновлён.":"Module updated.");
                Notify(title+(Russian?"\nРезервная копия: ":"\nBackup: ")+backup,true);
            }catch(Exception e){
                Notify((Russian?"Операция не завершена. Закройте все копии игры и проверьте файлы.\n":
                    "Operation failed. Close all game instances and check the files.\n")+e.Message,false);
            }
        }
    }
    // The first 8 KiB are for a single action. A check uses a row per registered target.
    internal const int Header=8192,Stride=4160,MaxTargets=129;
    static string ReadId(MemoryMappedViewAccessor view,int offset){
        var bytes=new byte[32];view.ReadArray(offset+4100,bytes,0,32);
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0');
    }
    static void Show(MemoryMappedViewAccessor view,int offset,ReleaseInfo x){
        Put(view,offset+4,x.DisplayVersion());Put(view,offset+32,x.notes);Put(view,offset+2048,x.notesRu);
    }
    internal static int CheckAll(MemoryMappedViewAccessor view,ReleaseFeed feed,int op,string loaderVersion,string pin){
        int count=view.ReadInt32(4140);
        if(count<1 || count>MaxTargets)throw new InvalidDataException();
        var entries=feed.Load(op==2);
        for(int i=0;i<count;i++){
            int offset=Header+i*Stride;
            string id=ReadId(view,offset);
            int installed=view.ReadInt32(offset+4132);
            if((i==0)!=(id.Length==0))throw new InvalidDataException();
            int state;
            try{
                var package=i==0?null:new ModulePackage(id,installed,pin,".",".");
                var u=new Update(feed,i==0?loaderVersion:installed.ToString(),i==0?null:id);
                state=u.Run(op,"",null,x=>Show(view,offset,x),null,package,null,entries);
            }catch(InvalidDataException){state=7;}catch(IOException){state=5;}catch(CryptographicException){state=7;}
            view.Write(offset+4096,state);
        }
        return 1;
    }
    public static int Main(string[] args){
        try{
            if(args.Length==3 && args[0]=="--remove")return RemoveLoader(Int32.Parse(args[1]),args[2]);
            if(args.Length!=2)return 5;
            int pid=Int32.Parse(args[0]), op=Int32.Parse(args[1]);
            if(op<1||op>6)return 5;
            using(var map=MemoryMappedFile.OpenExisting(@"Local\C5ML.Update."+pid))
            using(var view=map.CreateViewAccessor(0,0)){
                string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetModLoader");
                string root=Path.Combine(local,"Updates");
                ReleaseFeed feed=null;
                if(op<=4){
                    if(String.IsNullOrEmpty(Channel.Repo))return 6;
                    feed=new ReleaseFeed(root,Channel.Repo,Channel.Public,Channel.Modules,Update.Fetch);
                    if(op<=2)return CheckAll(view,feed,op,Channel.Version,Channel.Modules);
                }
                string id=ReadId(view,0);
                int installed=view.ReadInt32(4132);
                if(op==6){
                    if(id.Length!=0 || installed!=0)return 5;
                    StartRemoval(pid);
                    return 4;
                }
                ModulePackage package=null;
                if(id.Length!=0){
                    string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if(String.IsNullOrEmpty(docs))return 5;
                    package=new ModulePackage(id,installed,Channel.Modules,
                        Path.Combine(docs,@"My Games\Sid Meier's Civilization 5"),Path.Combine(local,"Backups","Modules"));
                }
                if(op==5){
                    if(package==null)return 5;
                    FinishModule(package,null,pid,view);return 4;
                }
                var u=new Update(feed,package==null?Channel.Version:installed.ToString(),package==null?null:id);
                byte[] before=new byte[16];view.ReadArray(4,before,0,16);
                return u.Run(op,Encoding.ASCII.GetString(before).TrimEnd('\0'),n=>view.Write(0,n),x=>Show(view,0,x),
                    path=>StartSetup(path,pid),package,next=>FinishModule(package,next,pid,view));
            }
        }catch(GameRunningException){return 8;}catch(InvalidDataException){return 7;}catch(CryptographicException){return 7;}catch(Exception){return 5;}
    }
}
