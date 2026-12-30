using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Security.Cryptography;

sealed class NewerLoaderException : SetupProblem {
    public NewerLoaderException(Version version):base(String.Format(UiText.UseNewer,version)){}
}

enum Mode { Install, Repair, Update, Remove }
sealed class Plan {
    public string Game,Profile,Version;
    public Mode Mode;
    public bool Healthy,OtherChannel;
    public string BuildError;
    internal bool RemovalPrepared;
    internal WorkshopSubscription.Result Subscription;
    public readonly Dictionary<string,byte[]> Remaining=new Dictionary<string,byte[]>();
    public Dictionary<string,byte[]> Before,After;
    public string Location(string name){return Path.Combine(name.StartsWith("MODS\\")?Profile:Game,name);}
}

static partial class Engine {
    const string Marker="C5ML-Setup/1\n";
    const string Inventory="C5ML-Setup/2\n", ReceiptPath=DLC+"\\"+Receipt;
    // Receipt data never supplies filesystem paths. Shared profile files are
    // validated separately because another game can change their contents.
    static IEnumerable<string> OwnedFiles(){
        foreach(string name in new[]{Lib,"C5MLUpdate.exe",Pkg,"Action.lua",@"UI\C5MLToggle.dds",@"UI\C5MLPanel.dds"})
            yield return DLC+"\\"+name;
        foreach(string screen in Screens)yield return DLC+@"\UI\"+screen;
    }
    static byte[] InventoryBytes(Dictionary<string,byte[]> files){
        var lines=OwnedFiles().Where(n=>files.ContainsKey(n) && files[n]!=null)
            .Select(n=>Sha(files[n])+" "+n);
        return Utf.GetBytes(Inventory+Release+"\n"+String.Join("\n",lines)+"\n");
    }
    internal static void SafePath(string path){
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            try{
                Check((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,
                    UiText.Reparse+p);
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static bool Same(byte[] a,byte[] b){return a==b || (a!=null && b!=null && a.SequenceEqual(b));}
    static byte[] Read(string path){
        SafePath(path);
        try{
            Check(new FileInfo(path).Length<16777216,UiText.Size+path);
            return File.ReadAllBytes(path);
        }catch(FileNotFoundException){return null;}catch(DirectoryNotFoundException){return null;}
    }
    static void Owned(bool ok,string path){
        Check(ok,UiText.Ownership+path);
    }
    static bool Has(Plan p,string name,string token){
        return p.Before[name]!=null && System.Text.Encoding.UTF8.GetString(p.Before[name]).Contains(token);
    }
    static string RegistryId(string dll){
        return Sha(Utf.GetBytes(dll));
    }
    static byte[] HelperManifest(byte[] action,bool previous=false){
        return Utf.GetBytes(Text(previous?"previousInfo":"info").Replace("@MD5@",Hash(action,MD5.Create())));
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
        bool previous=old!=null && Same(p.Before[info],HelperManifest(old,true));
        if(p.Before[info]!=null){
            Owned(old!=null ? previous || Same(p.Before[info],HelperManifest(old)) :
                managed && Has(p,info,"12b7b28e-4384-4337-bdca-855387c8b75e"),p.Location(Helper));
        }
        string current=CatalogPath(p.Game);
        paths.Remove(current);
        if(paths.Count>0){
            p.Remaining[action]=HelperAction(paths);
            // Keep a shared manifest readable by another installation still on the previous build.
            p.Remaining[info]=HelperManifest(p.Remaining[action],previous);
            paths.Add(current);
            p.After[action]=HelperAction(paths);
            p.After[info]=HelperManifest(p.After[action],previous);
        }
    }
    internal const string WorkshopExe=Helper+@"\NetModLoaderSetup.exe";
    internal const string WorkshopManifest=Helper+@"\NetModLoaderSetup.modinfo";
    // Bind the Workshop delivery to the same snapshot used for rollback.
    // It is shared by all installations registered in this profile.
    internal static void PrepareRemoval(Plan p){
        if(p.RemovalPrepared)return;
        if(p.Remaining.Count==0){
            try{IncludeWorkshopSetup(p,true);}
            catch(XmlException){} // Not a recognizable Workshop delivery. Leave it untouched.
        }
        p.RemovalPrepared=true;
    }
    static void IncludeWorkshopSetup(Plan p,bool remove=false){
#if !ISOLATED_TESTS
        if(String.IsNullOrEmpty(Channel.Repo))return;
#endif
        const string exe=WorkshopExe,info=WorkshopManifest;
        const string id="cee21563-6b59-45f2-90cf-3fba847c37b1";
        string manifest=p.Location(info);
        byte[] xml=Read(manifest);
        if(xml==null){
            // A standalone install has no delivery. An orphaned EXE is ours
            // only if it is byte-identical to this setup, never by name alone.
            if(remove && File.Exists(p.Location(exe)) && typeof(Engine).Assembly.GetManifestResourceInfo("setup")!=null){
                byte[] orphan=Read(p.Location(exe));
                if(orphan!=null && Same(orphan,Read(typeof(Engine).Assembly.Location))){
                    p.Before.Add(exe,orphan);
                    p.After.Add(exe,null);
                }
            }
            return;
        }
        var doc=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
        using(var reader=XmlReader.Create(new MemoryStream(xml),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576}))doc.Load(reader);
        var root=doc.DocumentElement;
        var entries=root==null?null:root.SelectNodes("Files/File");
        bool ours=root!=null && root.Name=="Mod" && CI.Equals(root.GetAttribute("id"),id) &&
            root.GetAttribute("version")=="1" && entries.Count==1 &&
            CI.Equals(entries[0].InnerText,Path.GetFileName(exe));
        if(remove && !ours)return;
        Owned(ours,manifest);
        var file=(XmlElement)entries[0];
        byte[] current=Read(p.Location(exe));
        if(remove){
            if(current!=null)Owned(CI.Equals(file.GetAttribute("md5"),Hash(current,MD5.Create())),p.Location(exe));
            p.Before.Add(exe,current);
            p.Before.Add(info,xml);
            p.After.Add(exe,null);
            p.After.Add(info,null);
            return;
        }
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
            UiText.LocalPath);
        string full=Path.GetFullPath(path);
        return full.Length>3?full.TrimEnd('\\'):full;
    }
    static Plan ReadInstall(string game,string profile,bool removing){
        var p=new Plan{Game=Canonical(game),Profile=Canonical(profile),Before=new Dictionary<string,byte[]>(CI)};
        Check(LooksLikeGame(p.Game),UiText.WrongGame);
        var names=OwnedFiles().ToArray();
        foreach(string n in names.Concat(new[]{ReceiptPath,Helper+@"\Action.lua",Helper+"\\"+Info}))
            p.Before[n]=Read(p.Location(n));
        bool managed=p.Before[ReceiptPath]!=null;
        Version v=null;
        if(managed){
            string body=Utf.GetString(p.Before[ReceiptPath]);
            bool legacy=body.StartsWith(Marker,StringComparison.Ordinal);
            string[] rows=body.TrimEnd('\n').Split('\n');
            Owned((legacy && rows.Length==2 || body.StartsWith(Inventory,StringComparison.Ordinal) && rows.Length>2)
                && Version.TryParse(rows[1],out v),p.Location(ReceiptPath));
            if(v>new Version(Release))throw new NewerLoaderException(v);
            var hashes=new Dictionary<string,string>(CI);
            if(!legacy)foreach(string row in rows.Skip(2)){
                Owned(Regex.IsMatch(row,@"\A[A-F0-9]{64} .+\z"),p.Location(ReceiptPath));
                string key=row.Substring(65);
                Owned(names.Contains(key) && !hashes.ContainsKey(key),p.Location(ReceiptPath));
                hashes.Add(key,row.Substring(0,64));
            }
            foreach(string n in names){
                if(p.Before[n]==null)continue;
                bool popup=n==DLC+@"\UI\"+CityStateScreen;
                bool optional=popup || n==DLC+@"\UI\InGame.lua" || n==DLC+@"\UI\MPList.lua";
                if(!legacy){
                    Owned(hashes.ContainsKey(n),p.Location(n));
                    if(removing || optional)Owned(Sha(p.Before[n])==hashes[n],p.Location(n));
                }else if(optional){
                    Owned(Has(p,n,RegistryId(CatalogPath(p.Game))) &&
                        Has(p,n,popup?"cmlCityStateRefresh":n.EndsWith("MPList.lua")?"slot.playerRows=g_PlayerEntries":"cmlWatchGame"),p.Location(n));
                }
            }
        }else{
            // A pre-inventory setup could stop after its very first write.
            foreach(string n in names)if(p.Before[n]!=null)
                Owned(!removing && n==DLC+"\\"+Lib && Data["catalog"].Length>0 &&
                    Same(p.Before[n],Data["catalog"]),p.Location(n));
        }
        p.Version=managed?v.ToString():null;
        p.Mode=!managed?Mode.Install:v<new Version(Release)?Mode.Update:Mode.Repair;
        // Older receipts contain only a version. The generated menu records whether the catalog is enabled.
        if(managed)p.OtherChannel=Has(p,DLC+@"\UI\MainMenu.lua","local configured="+(String.IsNullOrEmpty(Channel.Repo)?"true":"false"));
        return p;
    }
    internal static Plan InspectRemoval(string game,string profile){
        var p=ReadInstall(game,profile,true);
        Owned(p.Version!=null,p.Location(ReceiptPath));
        p.Mode=Mode.Remove;
        p.After=p.Before.Keys.ToDictionary(n=>n,n=>(byte[])null,CI);
        SharedHelper(p,true);
        return p;
    }
    public static Plan Inspect(string game,string profile){
        var p=ReadInstall(game,profile,false);
        try{
            Validate(p.Game);
            p.After=Build(p.Game);
        }catch(Exception e){
            if(p.Version==null || !(e is SetupProblem || e is IOException || e is UnauthorizedAccessException || e is System.Text.DecoderFallbackException))throw;
            p=InspectRemoval(game,profile);
            p.BuildError=UiText.Describe(e);
            return p;
        }
        p.After[ReceiptPath]=InventoryBytes(p.After);
        // A previously installed optional screen may no longer be eligible.
        foreach(string n in p.Before.Keys)if(!p.After.ContainsKey(n))p.After[n]=null;
        SharedHelper(p,p.Version!=null);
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
            Check(Same(Read(path),expected),UiText.FileChanged+path);
            if(bytes==null)File.Delete(path);
            else if(expected==null)File.Move(temp,path);
            else File.Replace(temp,path,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string UpdatesRoot {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetModLoader","Updates");}
    }
    // Only files owned by this channel. Never recurse through an arbitrary
    // profile tree, delete settings or follow reparse points during cleanup.
    internal static void TrimUpdates(string root,string current,bool remove){
        try{
            SafePath(root);
            if(!Directory.Exists(root))return;
            DateTime cutoff=DateTime.UtcNow.AddDays(-30);
            const string digest=@"[0-9A-F]{64}";
            Action<string,string> trim=(dir,pattern)=>{
                SafePath(dir);
                if(!Directory.Exists(dir))return;
                foreach(string file in Directory.EnumerateFiles(dir)){
                    var m=Regex.Match(Path.GetFileName(file),@"\A(?:"+pattern+@")(?<part>\.[0-9a-f]{32}\.part)?\z");
                    if(!m.Success)continue;
                    Try(delegate{
                        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return;
                        if(!remove && ((!m.Groups["part"].Success && dir==root) ||
                           Path.GetFileName(file)==current+".json" || File.GetLastWriteTimeUtc(file)>cutoff))return;
                        File.Delete(file);
                    });
                }
                if(dir!=root)Cleanup(new[]{dir});
            };
            trim(root,@"versions\.json|workshop\.bin|current\.sha256|catalog\.etag");
            trim(Path.Combine(root,"Catalog"),digest+@"\.json");
            foreach(string dir in Directory.EnumerateDirectories(root)){
                if(!Regex.IsMatch(Path.GetFileName(dir),@"\A"+digest+@"\z") ||
                   (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
                trim(dir,@"NetModLoaderSetup\.exe|[A-Za-z][A-Za-z0-9_]{0,30}\.zip");
            }
            if(remove)Cleanup(new[]{root});
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
        catch(System.Security.SecurityException){}
    }
    static void Cleanup(IEnumerable<string> dirs){
        foreach(string dir in dirs.OrderByDescending(n=>n.Length))Try(delegate{
            if(Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
        });
    }
    static byte[] Locations(Plan p){return Utf.GetBytes(p.Game+"\r\n"+p.Profile+"\r\n");}
    internal static string CreateBackup(Plan p,string backups){
        return WriteBackup(p,backups,null);
    }
    static string WriteBackup(Plan p,string backups,Action copied){
        string backup=Path.Combine(backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));
        foreach(var x in p.Before.Where(x=>x.Value!=null)){
            string saved=Path.Combine(backup,x.Key);
            WriteFile(saved,x.Value,null);
            if(!Same(Read(saved),x.Value))throw new IOException(saved);
            if(copied!=null)copied();
        }
        WriteFile(Path.Combine(backup,"locations.txt"),Locations(p),null);
        return backup;
    }
    internal static void VerifyBackup(Plan p,string backups,string backup){
        Check(CI.Equals(Path.GetDirectoryName(Canonical(backup)),Canonical(backups)) &&
            Regex.IsMatch(Path.GetFileName(backup),@"\A[0-9]{8}-[0-9]{6}-[a-f0-9]{32}\z") &&
            Same(Read(Path.Combine(backup,"locations.txt")),Locations(p)) &&
            p.Before.All(x=>Same(Read(Path.Combine(backup,x.Key)),x.Value)),
            UiText.BackupMismatch);
    }
    public static string Apply(Plan shown,Mode mode,string backups,Action<int> progress,string preparedBackup=null,
        Func<string,WorkshopSubscription.Result> unsubscribeLoader=null){
        using(var mutex=new Mutex(false,@"Local\NetModLoader.Setup.1")){
            bool locked=false;
            try{
                try{locked=mutex.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                Check(locked,UiText.Running);
#if ISOLATED_TESTS
                string fixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests")+"\\";
                Check(new[]{shown.Game,shown.Profile,backups}.All(path=>Path.GetFullPath(path).StartsWith(fixture,StringComparison.OrdinalIgnoreCase)),
                    UiText.TestPath);
#else
                Check(!Running(),UiText.CloseFirst);
#endif
                bool remove=mode==Mode.Remove;
                Plan p=remove?InspectRemoval(shown.Game,shown.Profile):Inspect(shown.Game,shown.Profile);
                if(mode==Mode.Remove){
                    PrepareRemoval(shown);
                    PrepareRemoval(p);
                }
                Check((mode==p.Mode || mode==Mode.Remove && p.Version!=null) &&
                    p.Before.Count==shown.Before.Count && p.Before.All(x=>shown.Before.ContainsKey(x.Key) && Same(x.Value,shown.Before[x.Key])) &&
                    (remove || p.After.All(x=>Same(x.Value,shown.After[x.Key]))),
                    UiText.FilesChanged);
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
                // First install records ownership before any payload. Uninstall
                // keeps that record until all other files have been removed.
                var keys=p.After.Keys.OrderBy(n=>n==ReceiptPath?(mode==Mode.Install?-1:1):0).ToArray();
                try{
                    // Count checked backup copies, application and read-back.
                    // A cache hit or an unchanged file still requires verification.
                    int copies=backup==null?p.Before.Values.Count(b=>b!=null):0;
                    int finished=0,total=copies+2*keys.Length;
                    Action step=()=>{if(progress!=null)progress(++finished*100/total);};
                    if(copies>0)backup=WriteBackup(p,backups,step);
                    foreach(string name in keys){
                        byte[] bytes=target(name);
                        if(!Same(bytes,p.Before[name])){
                            WriteFile(p.Location(name),bytes,p.Before[name]);done.Push(name);
                        }
                        step();
                    }
                    foreach(string n in keys){
                        if(!Same(Read(p.Location(n)),target(n)))throw new IOException(p.Location(n));
                        step();
                    }
                    if(workshop!=null)workshop.Commit();
                    if(remove){
                        Cleanup(folders.Take(3));
#if !ISOLATED_TESTS
                        if(p.Remaining.Count==0 && !String.IsNullOrEmpty(Channel.Repo))
                            TrimUpdates(Path.Combine(UpdatesRoot,Channel.Repo),null,true);
#endif
                    }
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
                    string message=failed.Count==0?UiText.RolledBack:
                        UiText.IncompleteRollback+"\n"+String.Join("\n",failed);
                    if(backup!=null)message+="\n"+backup;
                    if(e is UnauthorizedAccessException)message+=UiText.WriteAccess;
                    throw new SetupFileError(UiText.Describe(e)+"\n"+message,e);
                }
                // The subscription is external to the file transaction. Never
                // request it on rollback, cancellation or a shared uninstall.
                if(remove && p.Remaining.Count==0){
#if !ISOLATED_TESTS
                    if(!String.IsNullOrEmpty(Channel.Repo))unsubscribeLoader=WorkshopSubscription.AfterLoaderRemoval;
#endif
                    if(unsubscribeLoader!=null){
                        try{shown.Subscription=unsubscribeLoader(p.Game);}
                        catch(Exception){shown.Subscription=WorkshopSubscription.Result.Unknown;}
                    }
                }
                return backup;
            }finally{if(locked)mutex.ReleaseMutex();}
        }
    }
}
