using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Security.Cryptography;

sealed class NewerLoaderException : InvalidOperationException {
    public NewerLoaderException(Version version):base(Engine.T("Уже установлена более новая версия "+version+". Используйте её установщик.",
        "A newer version "+version+" is installed. Use its installer.")){}
}

enum Mode { Install, Repair, Update, Remove }
sealed class Plan {
    public string Game,Profile,Version;
    public Mode Mode;
    public bool Healthy,OtherChannel;
    public readonly Dictionary<string,byte[]> Remaining=new Dictionary<string,byte[]>();
    public Dictionary<string,byte[]> Before,After;
    public string Location(string name){return Path.Combine(name.StartsWith("MODS\\")?Profile:Game,name);}
}

static partial class Engine {
    const string Marker="C5ML-Setup/1\n";
    internal static void SafePath(string path){
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            try{
                Check((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,
                    "Путь содержит ссылку или точку перенаправления. Выберите обычную папку.\n"+p,
                    "Link or reparse point detected. Choose a regular folder.\n"+p);
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static bool Same(byte[] a,byte[] b){return a==b || (a!=null && b!=null && a.SequenceEqual(b));}
    static byte[] Read(string path){
        SafePath(path);
        try{
            Check(new FileInfo(path).Length<16777216,"Неожиданный размер файла "+path,"Unexpected file size "+path);
            return File.ReadAllBytes(path);
        }catch(FileNotFoundException){return null;}catch(DirectoryNotFoundException){return null;}
    }
    static void Owned(bool ok,string path){
        Check(ok,"Не удалось подтвердить, что файлы принадлежат загрузчику. Проверьте папку\n"+path,
            "Cannot verify loader ownership. Check this folder\n"+path);
    }
    static bool Has(Plan p,string name,string token){
        return p.Before[name]!=null && System.Text.Encoding.UTF8.GetString(p.Before[name]).Contains(token);
    }
    static string RegistryId(string dll){
        return Sha(Utf.GetBytes(dll));
    }
    static byte[] HelperManifest(byte[] action){
        return Utf.GetBytes(Text("info").Replace("@MD5@",Hash(action,MD5.Create())));
    }
    static byte[] HelperAction(IEnumerable<string> paths){
        string[] libs=paths.OrderBy(d=>d,StringComparer.Ordinal).ToArray();
        if(libs.Length==0)return null;
        string script=Text("action");
        if(libs.Length==1)return Utf.GetBytes(script.Replace("@REG@",RegistryId(libs[0])).Replace("@CATALOG@",libs[0]));
        var lookup=new System.Text.StringBuilder("local catalogs={\n");
        foreach(string dll in libs){
            lookup.Append("    [\"").Append(RegistryId(dll)).Append("\"]=[==[").Append(dll).Append("]==],\n");
        }
        lookup.Append("}\nlocal dll=type(slot)==\"table\" and catalogs[slot.registry]\n");
        script=Once(script,"local key,registry=","local key=");
        script=Once(script,",\"@REG@\"","");
        script=Once(script,"if type(slot)~=\"table\" or",lookup.ToString()+"if not dll or");
        script=Once(script," or slot.registry~=registry","");
        script=Once(script,"[==[@CATALOG@]==]","dll");
        return Utf.GetBytes(script);
    }
    static void SharedHelper(Plan p,bool managed){
        string info=Helper+"\\"+Info,action=Helper+@"\Action.lua";
        byte[] old=p.Before[action];
        var paths=new HashSet<string>(CI);
        if(old!=null){
            // Only literal paths from a known template. Never open a different game's files.
            foreach(Match m in Regex.Matches(Utf.GetString(old),@"\[==\[(.*?)\]==\]")){
                string dll=m.Groups[1].Value;
                if(Regex.IsMatch(dll,@"^[A-Za-z]:\\") &&
                    dll.EndsWith("\\"+DLC+"\\"+Lib,StringComparison.OrdinalIgnoreCase) &&
                    !dll.Any(c=>c<32 || c>127) && !dll.Contains("]==]"))paths.Add(dll);
            }
            Owned(Same(old,HelperAction(paths)),p.Location(Helper));
        }
        if(p.Before[info]!=null){
            Owned(old!=null ? Same(p.Before[info],HelperManifest(old)) :
                managed && Has(p,info,"12b7b28e-4384-4337-bdca-855387c8b75e"),p.Location(Helper));
        }
        string current=CatalogPath(p.Game);
        paths.Remove(current);
        if(paths.Count>0){
            p.Remaining[action]=HelperAction(paths);
            p.Remaining[info]=HelperManifest(p.Remaining[action]);
            paths.Add(current);
            p.After[action]=HelperAction(paths);
            p.After[info]=HelperManifest(p.After[action]);
        }
    }
    // Only the updating installer joins the Workshop pair to this transaction.
    // Install, repair and removal never claim ownership of Steam's files.
    static void IncludeWorkshopSetup(Plan p){
#if !ISOLATED_TESTS
        if(String.IsNullOrEmpty(Channel.Repo))return;
#endif
        const string exe=Helper+@"\NetModLoaderSetup.exe",info=Helper+@"\NetModLoaderSetup.modinfo";
        const string id="cee21563-6b59-45f2-90cf-3fba847c37b1";
        string manifest=p.Location(info);
        byte[] xml=Read(manifest);
        if(xml==null)return; // A standalone installation has no Workshop delivery.
        var doc=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
        using(var reader=XmlReader.Create(new MemoryStream(xml),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576}))doc.Load(reader);
        var root=doc.DocumentElement;
        Owned(root!=null && root.Name=="Mod" && CI.Equals(root.GetAttribute("id"),id) &&
            root.GetAttribute("version")=="1",manifest);
        var entries=root.SelectNodes("Files/File");
        Owned(entries.Count==1 && CI.Equals(entries[0].InnerText,Path.GetFileName(exe)),manifest);
        var file=(XmlElement)entries[0];
        byte[] current=Read(p.Location(exe));
        byte[] next=Read(typeof(Engine).Assembly.Location);
        Owned(next!=null && next.Length>0,manifest);
        if(current!=null && !Same(current,next))
            Owned(CI.Equals(file.GetAttribute("md5"),Hash(current,MD5.Create())),p.Location(exe));

        // Several game installations can share one Workshop download.
        var description=root.SelectSingleNode("Properties/Description");
        if(description!=null){
            var version=Regex.Match(description.InnerText,@"(?<=NetModLoaderSetup\.exe )\d+\.\d+\.\d+\b");
            if(version.Success){
                if(new Version(version.Value)>new Version(Release))return;
                description.InnerText=description.InnerText.Remove(version.Index,version.Length).Insert(version.Index,Release);
            }
        }
        file.SetAttribute("md5",Hash(next,MD5.Create()));
        p.Before.Add(exe,current);
        p.Before.Add(info,xml);
        p.After.Add(exe,next);
        p.After.Add(info,Utf.GetBytes(doc.OuterXml));
    }
    static string Canonical(string path){
        Check(!String.IsNullOrWhiteSpace(path) && Regex.IsMatch(path,@"^[A-Za-z]:[\\/]"),
            "Укажите полный путь на локальном диске.","Choose a full path on a local drive.");
        string full=Path.GetFullPath(path);
        return full.Length>3?full.TrimEnd('\\'):full;
    }
    public static Plan Inspect(string game,string profile){
        var p=new Plan{Game=Canonical(game),Profile=Canonical(profile),Before=new Dictionary<string,byte[]>(CI)};
        Validate(p.Game);
        p.After=Build(p.Game);
        string receipt=DLC+"\\"+Receipt;
        p.After[receipt]=Utf.GetBytes(Marker+Release+"\n");
        foreach(string name in p.After.Keys)p.Before[name]=Read(p.Location(name));
        bool managed=p.Before[receipt]!=null;
        Version v=null;
        if(managed){
            string body=Utf.GetString(p.Before[receipt]);
            Owned(body.StartsWith(Marker,StringComparison.Ordinal) && Version.TryParse(body.Substring(Marker.Length).Trim(),out v),p.Location(receipt));
            if(v>new Version(Release))throw new NewerLoaderException(v);
        }else{
            Owned(!p.Before.Any(x=>x.Key.StartsWith(DLC) && x.Value!=null),p.Location(DLC));
        }
        SharedHelper(p,managed);
        p.Version=managed?v.ToString():null;
        p.Mode=!managed?Mode.Install:v<new Version(Release)?Mode.Update:Mode.Repair;
        // Older receipts contain only a version. The generated menu records whether the catalog is enabled.
        if(managed)p.OtherChannel=Has(p,DLC+@"\UI\MainMenu.lua","local configured="+(String.IsNullOrEmpty(Channel.Repo)?"true":"false"));
        p.Healthy=p.Mode==Mode.Repair && p.After.All(x=>Same(p.Before[x.Key],x.Value));
        return p;
    }
    static void WriteFile(string path,byte[] bytes,byte[] expected){
        SafePath(path);
        if(bytes!=null)Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=Path.Combine(Path.GetDirectoryName(path),".c5ml-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            if(bytes!=null){
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(bytes,0,bytes.Length);f.Flush(true);
                }
                if(!Same(Read(temp),bytes))throw new IOException(temp);
            }
            Check(Same(Read(path),expected),"Файл изменился во время операции\n"+path,"File changed during setup\n"+path);
            if(bytes==null)File.Delete(path);
            else if(expected==null)File.Move(temp,path);
            else File.Replace(temp,path,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Cleanup(IEnumerable<string> dirs){
        foreach(string dir in dirs.OrderByDescending(n=>n.Length))Try(delegate{
            if(Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
        });
    }
    static byte[] Locations(Plan p){return Utf.GetBytes(p.Game+"\r\n"+p.Profile+"\r\n");}
    internal static string CreateBackup(Plan p,string backups){
        string backup=Path.Combine(backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));
        foreach(var x in p.Before.Where(x=>x.Value!=null)){
            string saved=Path.Combine(backup,x.Key);
            WriteFile(saved,x.Value,null);
            if(!Same(Read(saved),x.Value))throw new IOException(saved);
        }
        WriteFile(Path.Combine(backup,"locations.txt"),Locations(p),null);
        return backup;
    }
    internal static void VerifyBackup(Plan p,string backups,string backup){
        Check(CI.Equals(Path.GetDirectoryName(Canonical(backup)),Canonical(backups)) &&
            Regex.IsMatch(Path.GetFileName(backup),@"\A[0-9]{8}-[0-9]{6}-[a-f0-9]{32}\z") &&
            Same(Read(Path.Combine(backup,"locations.txt")),Locations(p)) &&
            p.Before.All(x=>Same(Read(Path.Combine(backup,x.Key)),x.Value)),
            "Резервная копия не совпадает с установленными файлами.","Backup does not match installed files.");
    }
    public static string Apply(Plan shown,Mode mode,string backups,Action<int> progress,string preparedBackup=null){
        using(var mutex=new Mutex(false,@"Local\NetModLoader.Setup.1")){
            bool locked=false;
            try{
                try{locked=mutex.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                Check(locked,"Установщик уже работает.","Setup is already running.");
#if ISOLATED_TESTS
                string fixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests")+"\\";
                Check(new[]{shown.Game,shown.Profile,backups}.All(path=>Path.GetFullPath(path).StartsWith(fixture,StringComparison.OrdinalIgnoreCase)),
                    "Путь вне тестовой папки.","Outside test fixture.");
#else
                Check(!Running(),"Сначала закройте Civilization V.","Close Civilization V first.");
#endif
                Plan p=Inspect(shown.Game,shown.Profile);
                Check((mode==p.Mode || mode==Mode.Remove && p.Version!=null) &&
                    p.Before.Count==shown.Before.Count && p.Before.All(x=>shown.Before.ContainsKey(x.Key) && Same(x.Value,shown.Before[x.Key])) && p.After.All(x=>Same(x.Value,shown.After[x.Key])),
                    "Файлы изменились. Повторите проверку.","Files changed. Check again.");
                bool remove=mode==Mode.Remove;
                WorkshopUpdate workshop=null;
                const string info=Helper+@"\NetModLoaderSetup.modinfo";
                if(mode==Mode.Update){
                    IncludeWorkshopSetup(p);
                    workshop=WorkshopUpdate.Prepare(p.Profile,p.Location(info),info,p.Before,p.After);
                }
                var folders=new[]{p.Location(DLC),p.Location(DLC+@"\UI"),p.Location(Helper),Path.Combine(p.Profile,"MODS"),p.Profile};
                var created=folders.Where(n=>!Directory.Exists(n)).ToArray();
                var done=new Stack<string>();
                string backup=preparedBackup;
                if(backup!=null){
                    if(!remove)throw new InvalidOperationException();
                    VerifyBackup(p,backups,backup);
                }
                Func<string,byte[]> target=n=>!remove?p.After[n]:p.Remaining.ContainsKey(n)?p.Remaining[n]:null;
                var keys=p.After.Keys.OrderBy(n=>n.EndsWith(Receipt)?1:0).ToArray();
                try{
                    if(backup==null && p.Before.Values.Any(b=>b!=null))backup=CreateBackup(p,backups);
                    int i=0;
                    foreach(string name in keys){
                        byte[] bytes=target(name);
                        if(!Same(bytes,p.Before[name])){
                            WriteFile(p.Location(name),bytes,p.Before[name]);done.Push(name);
                        }
                        if(progress!=null)progress(++i*100/keys.Length);
                    }
                    foreach(string n in keys)if(!Same(Read(p.Location(n)),target(n)))throw new IOException(p.Location(n));
                    if(workshop!=null)workshop.Commit();
                    if(remove)Cleanup(folders.Take(3));
                    return backup;
                }catch(Exception e){
                    var failed=new List<string>();
                    while(done.Count!=0){
                        string n=done.Pop();
                        try{
                            WriteFile(p.Location(n),p.Before[n],target(n));
                            if(workshop!=null && n==info)workshop.RestoreStamp();
                        }catch(Exception){failed.Add(p.Location(n));}
                    }
                    Cleanup(created);
                    string message=failed.Count==0?T("Изменения отменены.","Changes rolled back."):
                        T("Неполный откат. Проверьте файлы","Incomplete rollback. Check files")+"\n"+String.Join("\n",failed);
                    if(backup!=null)message+="\n"+backup;
                    if(e is UnauthorizedAccessException)message+=T("\nПроверьте права записи.","\nCheck write permissions.");
                    throw new IOException(e.Message+"\n"+message,e);
                }
            }finally{if(locked)mutex.ReleaseMutex();}
        }
    }
}
