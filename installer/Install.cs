using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;

enum Mode { Install, Repair, Update, Remove }
sealed class Plan {
    public string Game,Profile,Version;
    public Mode Mode;
    public bool Healthy;
    public readonly Dictionary<string,byte[]> Remaining=new Dictionary<string,byte[]>();
    public Dictionary<string,byte[]> Before,After;
    public string Location(string name){return Path.Combine(name.StartsWith("MODS\\")?Profile:Game,name);}
}

static partial class Engine {
    const string Marker="C5ML-Setup/1\n";
    static void SafePath(string path){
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
    static bool Matches(Plan p,string name){return p.Before[name]!=null && Same(p.Before[name],p.After[name]);}
    static bool Has(Plan p,string name,string token){
        return p.Before[name]!=null && System.Text.Encoding.UTF8.GetString(p.Before[name]).Contains(token);
    }
    // Keep v9 routing material frozen. This identifies a game path, never a trusted binary.
    const string LegacyHash="B6315367648D7A5BB7B4F275B627881A241E51EFD19FF43E8C34771E7C138574";
    static bool LegacyCatalog(byte[] bytes){
        if(bytes==null)return false;
#if ISOLATED_TESTS
        if(Same(bytes,Utf.GetBytes("mock v9 DLL")))return true;
#endif
        return Sha(bytes)==LegacyHash;
    }
    static string RegistryId(string dll){
        return Sha(Utf.GetBytes(Text("stamp")+dll+"\n"+LegacyHash));
    }
    static byte[] HelperManifest(byte[] action){
        return Utf.GetBytes(Text("info").Replace("@MD5@",Hash(action,MD5.Create())));
    }
    // A single installation keeps the original v9 bytes. The DLC always gets
    // its local action. Only the Documents copy needs to know about other games.
    static byte[] HelperAction(IEnumerable<string> paths,bool legacy=false){
        string[] libs=paths.OrderBy(d=>d,StringComparer.Ordinal).ToArray();
        if(libs.Length==0)return null;
        string script=Text("action");
        if(!legacy)script=Once(script,"slot.rejected=found.rejected","slot.rejected=found.rejected\nslot.update=found.update");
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
        string info=Helper+"\\"+Info,action=Helper+@"\Action.lua",current=CatalogPath(p.Game);
        byte[] old=p.Before[action];
        var paths=new HashSet<string>(CI);
        if(old!=null){
            // Read only literal paths from our own known template. Do not open files
            // in other installations, evaluate Lua, or copy code supplied by a mod.
            foreach(Match m in Regex.Matches(System.Text.Encoding.UTF8.GetString(old),@"\[==\[(.*?)\]==\]")){
                string dll=m.Groups[1].Value;
                if(Regex.IsMatch(dll,@"^[A-Za-z]:\\") && dll.EndsWith("\\"+DLC+"\\"+Lib,StringComparison.OrdinalIgnoreCase)
                    && !dll.Any(c=>c<32 || c>127) && !dll.Contains("]==]"))paths.Add(dll);
            }
            Owned(Same(old,HelperAction(paths)) || Same(old,HelperAction(paths,true)),p.Location(Helper));
        }
        if(p.Before[info]!=null){
            Owned(old!=null ? Same(p.Before[info],HelperManifest(old)) :
                managed && Has(p,info,"12b7b28e-4384-4337-bdca-855387c8b75e"),p.Location(Helper));
        }
        paths.Remove(current);
        if(paths.Count>0){
            p.Remaining[action]=HelperAction(paths);
            p.Remaining[info]=HelperManifest(p.Remaining[action]);
            paths.Add(current);
            p.After[action]=HelperAction(paths);
            p.After[info]=HelperManifest(p.After[action]);
        }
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
        string receipt=DLC+"\\"+Receipt, pkg=DLC+"\\"+Pkg;
        p.After[receipt]=Utf.GetBytes(Marker+Release+"\n");
        foreach(string name in p.After.Keys)p.Before[name]=Read(p.Location(name));
        bool managed=p.Before[receipt]!=null;
        Version v=null;
        if(managed){
            string body=Utf.GetString(p.Before[receipt]);
            Owned(body.StartsWith(Marker,StringComparison.Ordinal) && Version.TryParse(body.Substring(Marker.Length).Trim(),out v),p.Location(receipt));
            Check(v<=new Version(Release),"Уже установлена более новая версия "+v+". Используйте её установщик.",
                "A newer version "+v+" is installed. Use its installer.");
        }
        // Never follow a list of arbitrary files from a receipt. Only fixed package names are managed.
        bool gameFiles=p.Before.Any(x=>x.Key.StartsWith(DLC) && x.Value!=null);
        if(gameFiles && !managed){
            var existing=p.Before.Where(x=>x.Key.StartsWith(DLC) && x.Value!=null);
            if(!Matches(p,pkg) || !existing.All(x=>Matches(p,x.Key))){
                var legacy=Build(p.Game,true);
                string lib=DLC+"\\"+Lib;
                Owned(LegacyCatalog(p.Before[lib]) && existing.All(x=>x.Key==lib || legacy.ContainsKey(x.Key)) &&
                    legacy.Where(x=>x.Key.StartsWith(DLC)).All(x=>Same(p.Before[x.Key],x.Value)),p.Location(DLC));
                v=new Version("0.9.1");
            }
        }
        SharedHelper(p,managed);
        p.Version=v!=null?v.ToString():gameFiles?Release:null;
        p.Mode=p.Version==null?Mode.Install:v!=null && v<new Version(Release)?Mode.Update:Mode.Repair;
        p.Healthy=p.Mode==Mode.Repair && p.After.Keys.All(n=>!managed && n==receipt || Matches(p,n));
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
    public static string Apply(Plan shown,Mode mode,string backups,Action<int> progress){
        using(var mutex=new Mutex(false,@"Local\Civ5ModLoader.Setup.1")){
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
                    p.Before.All(x=>Same(x.Value,shown.Before[x.Key])) && p.After.All(x=>Same(x.Value,shown.After[x.Key])),
                    "Файлы изменились. Повторите проверку.","Files changed. Check again.");
                bool remove=mode==Mode.Remove;
                var folders=new[]{p.Location(DLC),p.Location(DLC+@"\UI"),p.Location(Helper),Path.Combine(p.Profile,"MODS"),p.Profile};
                var created=folders.Where(n=>!Directory.Exists(n)).ToArray();
                var done=new Stack<string>();
                string backup=null;
                Func<string,byte[]> target=n=>!remove?p.After[n]:p.Remaining.ContainsKey(n)?p.Remaining[n]:null;
                var keys=p.After.Keys.OrderBy(n=>n.EndsWith(Receipt)?1:0).ToArray();
                try{
                    if(p.Before.Values.Any(b=>b!=null)){
                        backup=Path.Combine(backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));
                        foreach(var x in p.Before.Where(x=>x.Value!=null)){
                            string saved=Path.Combine(backup,x.Key);
                            WriteFile(saved,x.Value,null);
                            if(!Same(Read(saved),x.Value))throw new IOException(saved);
                        }
                        WriteFile(Path.Combine(backup,"locations.txt"),Utf.GetBytes(p.Game+"\r\n"+p.Profile+"\r\n"),null);
                    }
                    int i=0;
                    foreach(string name in keys){
                        byte[] bytes=target(name);
                        if(!Same(bytes,p.Before[name])){
                            WriteFile(p.Location(name),bytes,p.Before[name]);done.Push(name);
                        }
                        if(progress!=null)progress(++i*100/keys.Length);
                    }
                    foreach(string n in keys)if(!Same(Read(p.Location(n)),target(n)))throw new IOException(p.Location(n));
                    if(remove)Cleanup(folders.Take(3));
                    return backup;
                }catch(Exception e){
                    var failed=new List<string>();
                    while(done.Count!=0){
                        string n=done.Pop();
                        try{WriteFile(p.Location(n),p.Before[n],target(n));}catch(Exception){failed.Add(p.Location(n));}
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
