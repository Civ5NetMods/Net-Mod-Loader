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
    readonly Update.GetCatalog remote;
    public ReleaseFeed(string root,string repo,string updates,string modules,Update.Get get,Update.GetCatalog remote=null){
        this.remote=remote;
        if(!Regex.IsMatch(repo,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z"))throw new InvalidDataException();
        Root=Path.Combine(root,repo);
        Repo=repo;Get=get;this.updates=updates;this.modules=modules;
        Directory.CreateDirectory(Root);
    }
    public string Cache {get{return Path.Combine(Root,"versions.json");}}
    public string Snapshot {get;private set;}
    string SnapshotFile(string digest){
        if(!Regex.IsMatch(digest,@"\A[A-F0-9]{64}\z"))throw new InvalidDataException();
        return Path.Combine(Root,"Catalog",digest+".json");
    }
    public Dictionary<string,ReleaseInfo> Pinned(string digest){
        byte[] file=File.ReadAllBytes(SnapshotFile(digest));
        if(Engine.Sha(file)!=digest)throw new InvalidDataException();
        return VersionCatalog.Verify(file,updates,modules);
    }
    // A cached startup result schedules one background check. Inventory
    // changes bypass Load entirely and use Pinned, with no network fallback.
    public bool Local {get;private set;}
    static byte[] ReadBounded(string path,int limit){
        Engine.SafePath(path);
        var fi=new FileInfo(path);
        if(!fi.Exists || fi.Length<=0 || fi.Length>limit)return null;
        return File.ReadAllBytes(path);
    }
    static void ReplaceIfChanged(string path,byte[] bytes){
        var old=ReadBounded(path,bytes.Length);
        if(old==null || !old.SequenceEqual(bytes))Update.Save(path,bytes);
    }
    // A reinstall may carry a newer signed baseline than the cache. Use it
    // only when it preserves every product, revision and Workshop identity.
    internal static bool Advances(Dictionary<string,ReleaseInfo> current,Dictionary<string,ReleaseInfo> candidate){
        bool newer=candidate.Count>current.Count;
        foreach(var old in current.Values){
            ReleaseInfo next;
            if(!candidate.TryGetValue(old.product,out next) || next.product!=old.product)return false;
            if(old.Publication()!=0 && next.Publication()!=old.Publication())return false;
            int order=old.product==VersionCatalog.Loader?new Version(next.version).CompareTo(new Version(old.version)):
                Int32.Parse(next.version).CompareTo(Int32.Parse(old.version));
            if(order<0 || (order==0 && old.sha256!=next.sha256))return false;
            if(order>0 || old.Publication()!=next.Publication())newer=true;
        }
        return newer;
    }
    Dictionary<string,ReleaseInfo> Remember(byte[] file,bool compareSeed=false){
        byte[] index;
        var entries=VersionCatalog.Verify(file,updates,modules,out index);
        if(compareSeed){
            byte[] seed=LocalBytes(2);
            if(seed!=null && !seed.SequenceEqual(file)){
                try{
                    byte[] seedIndex;
                    var baseline=VersionCatalog.Verify(seed,updates,modules,out seedIndex);
                    if(Advances(entries,baseline)){
                        file=seed;
                        entries=baseline;
                        index=seedIndex;
                    }
                }catch(InvalidDataException){} // An invalid embedded copy cannot invalidate a verified cache.
            }
        }
        string digest=Engine.Sha(file),dest=SnapshotFile(digest);
        Engine.SafePath(dest);
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        ReplaceIfChanged(dest,file);
        if(File.GetLastWriteTimeUtc(dest)<DateTime.UtcNow.AddDays(-1))
            File.SetLastWriteTimeUtc(dest,DateTime.UtcNow);
        // versions.json is authoritative. Both derived files are recoverable
        // on the next local pass after interruption between atomic renames.
        ReplaceIfChanged(Cache,file);
        if(index!=null)ReplaceIfChanged(Path.Combine(Root,"workshop.bin"),index);
        ReplaceIfChanged(Path.Combine(Root,"current.sha256"),Encoding.ASCII.GetBytes(digest));
        Snapshot=digest;
        return entries;
    }
    // Resolve only signed publication IDs, even when removing a mod offline.
    internal ulong CachedPublication(string id){
        for(int source=0;source<3;source++){
            try{
                var file=LocalBytes(source);
                if(file==null)continue;
                ulong item=VersionCatalog.Publication(VersionCatalog.Verify(file,updates,modules),id);
                if(item!=0)return item;
                // The recovery copy is only for a missing or damaged primary.
                if(source==0)source=1;
            }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return VersionCatalog.Builtin(id);
    }
    byte[] LocalBytes(int source){
        if(source==0)return ReadBounded(Cache,VersionCatalog.Limit);
        if(source==1){
            var marker=ReadBounded(Path.Combine(Root,"current.sha256"),64);
            if(marker==null || marker.Length!=64)return null;
            string digest=Encoding.ASCII.GetString(marker);
            var file=ReadBounded(SnapshotFile(digest),VersionCatalog.Limit);
            return file!=null && Engine.Sha(file)==digest?file:null;
        }
        using(var seed=typeof(ReleaseFeed).Assembly.GetManifestResourceStream("versions.json")){
            if(seed==null || seed.Length<=0 || seed.Length>VersionCatalog.Limit)return null;
            using(var reader=new BinaryReader(seed))return reader.ReadBytes((int)seed.Length);
        }
    }
    static bool ValidTag(string tag){
        return Regex.IsMatch(tag??"","\\A(?:W/)?\"[A-Za-z0-9._-]{1,128}\"\\z");
    }
    string Validator(out byte[] cached){
        cached=null;
        if(remote!=null)try{
            var marker=ReadBounded(Path.Combine(Root,"catalog.etag"),200);
            if(marker==null || marker.Length<=64)return null;
            string pair=Encoding.ASCII.GetString(marker);
            if(!ValidTag(pair.Substring(64)))return null;
            byte[] file=LocalBytes(0);
            if(file==null || pair.Substring(0,64)!=Engine.Sha(file))return null;
            VersionCatalog.Verify(file,updates,modules);
            cached=file;
            return pair.Substring(64);
        }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    public Dictionary<string,ReleaseInfo> Load(bool refresh){
        Local=false;
        if(!refresh){
            for(int source=0;source<3;source++){
                try{
                    byte[] file=LocalBytes(source);
                    if(file==null)continue;
                    var entries=Remember(file,source!=2);
                    Local=true;
                    return entries;
                }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        // Only the foreground worker may publish a result. A stalled DNS or
        // HTTP request cannot commit a late reply after a timeout/retry.
        byte[] cached,response=null;
        string validator=Validator(out cached),tag=null;
        string url="https://raw.githubusercontent.com/"+Repo+"/main/versions.json";
        Exception error=null;
        var request=new Thread(new ThreadStart(delegate{
            try{
                response=remote==null?Get(url,VersionCatalog.Limit,null):remote(url,validator,out tag);
            }
            catch(Exception e){error=e;}
        })){IsBackground=true};
        request.Start();
        if(!request.Join(15000))throw new TimeoutException();
        if(error!=null)throw error;
        // A 304 can only reuse the exact verified bytes sent for validation.
        if(response==null && validator!=null)return Remember(cached);
        var result=Remember(response);
        if(ValidTag(tag)){
            try{ReplaceIfChanged(Path.Combine(Root,"catalog.etag"),Encoding.ASCII.GetBytes(Snapshot+tag));}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return result;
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
    internal delegate byte[] GetCatalog(string url,string validator,out string tag);
    internal static byte[] FetchCatalog(string url,string validator,out string tag){
        return Transfer(url,VersionCatalog.Limit,null,validator,out tag);
    }
    public static byte[] Fetch(string url,int max,Action<int> progress){
        string ignored;
        return Transfer(url,max,progress,null,out ignored);
    }
    static byte[] Transfer(string url,int max,Action<int> progress,string validator,out string tag){
        tag=null;
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var clock=Stopwatch.StartNew();
        for(int hops=0;hops<6;hops++){
            var uri=new Uri(url);
            if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
               (uri.Host!="github.com" && !uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="NetModLoader/"+Channel.Version;req.AllowAutoRedirect=false;
            req.Timeout=12000;req.ReadWriteTimeout=12000;
            if(uri.Host=="raw.githubusercontent.com"){
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                if(validator!=null)req.Headers[HttpRequestHeader.IfNoneMatch]=validator;
            }
            HttpWebResponse reply;
            try{reply=(HttpWebResponse)req.GetResponse();}
            catch(WebException e){
                using(var status=e.Response as HttpWebResponse){
                    if(validator!=null && status!=null && status.StatusCode==HttpStatusCode.NotModified)return null;
                }
                throw;
            }
            using(var response=reply){
                if(validator!=null && response.StatusCode==HttpStatusCode.NotModified)return null;
                tag=response.Headers[HttpResponseHeader.ETag];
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
    // Delete only the exact signed package. Keep snapshots, unrelated files and failed downloads.
    internal void Discard(ReleaseInfo x){
        string path=FileFor(x);
        try{
            if(!File.Exists(path))return;
            Engine.SafePath(path);
            if(!Ready(x))return;
            File.Delete(path);
            string dir=Path.GetDirectoryName(path);
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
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
        if(order==0){
            // A previous worker may have left its running installer locked until exit.
            if(op<=2)Discard(x);
            return 1;
        }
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

static partial class Worker {
    static void Put(MemoryMappedViewAccessor view,int offset,string s){
        byte[] bytes=Encoding.UTF8.GetBytes(s+"\0");view.WriteArray(offset,bytes,0,bytes.Length);
    }
    internal static void StartSetup(string path,int pid,bool batch=false){
        string token=Guid.NewGuid().ToString("N");
        using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\C5ML.Setup."+token)){
            var start=new ProcessStartInfo(path,(batch?"--batch ":"--update ")+pid+" "+token){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)};
            using(var setup=Process.Start(start)){
                for(int i=0;i<120;i++){
                    if(ready.WaitOne(250))return;
                    if(setup.HasExited)break;
                }
                throw new SetupFileError(UiText.HandoffFailed);
            }
        }
    }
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
        var plan=Engine.InspectRemoval(Path.GetDirectoryName(game.MainModule.FileName),
            Path.Combine(docs,@"My Games\Sid Meier's Civilization 5"));
        if(plan.Version!=Engine.Release || plan.Before[WorkerFile]==null ||
            !plan.Before[WorkerFile].SequenceEqual(File.ReadAllBytes(typeof(Worker).Assembly.Location)))
            throw new InvalidDataException();
        return plan;
    }
    internal static void FinishRemoval(Plan plan,string backups,string backup,Func<bool> wait,
        Func<string,WorkshopSubscription.Result> unsubscribeLoader=null){
        Engine.PrepareRemoval(plan);
        if(plan.Version!=Engine.Release)throw new InvalidDataException();
        Engine.VerifyBackup(plan,backups,backup);
        if(!wait())throw new TimeoutException(UiText.RemoveTimeout);
        Engine.Apply(plan,Mode.Remove,backups,null,backup,unsubscribeLoader);
    }
    // A check appends up to 128 signed offers after the installed targets.
    // The input count stays unchanged. Offset 4144 holds the number of offers.
    internal const int Header=8192,Stride=4176,MaxTargets=129;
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
        Dictionary<string,ReleaseInfo> entries;
        if(op==1 && view.ReadByte(4228)==1){
            entries=feed.Pinned(ReadText(view,4152,64));
            view.Write(4224,0);
        }else{
            entries=feed.Load(op==2);
            Put(view,4152,feed.Snapshot);
            view.Write(4224,feed.Local?1:0);
            if(op==1)Engine.TrimUpdates(feed.Root,feed.Snapshot,false);
        }
        var local=new HashSet<string>(StringComparer.OrdinalIgnoreCase){VersionCatalog.Loader};
        for(int i=1;i<count;i++){
            int offset=Header+i*Stride;
            if(view.ReadInt32(offset+4132)<=0)throw new InvalidDataException();
            local.Add(ReadId(view,offset));
        }
        int total=count;
        foreach(var info in entries.Values.OrderBy(x=>x.product,StringComparer.Ordinal)){
            if(local.Contains(info.product))continue;
            int offset=Header+total++*Stride;
            Put(view,offset+4100,info.product.PadRight(31,'\0'));
            view.Write(offset+4132,0);
        }
        view.Write(4144,total-count);
        var icons=new OfferIcons(feed,pin);
        var requested=new HashSet<string>(StringComparer.Ordinal);
        int missing=0;
        for(int i=0;i<total;i++){
            int offset=Header+i*Stride;
            string id=ReadId(view,offset);
            int installed=view.ReadInt32(offset+4132);
            if((i==0)!=(id.Length==0))throw new InvalidDataException();
            int state;
            try{
                var package=i==0?null:new ModulePackage(id,installed,pin,".");
                var u=new Update(feed,i==0?loaderVersion:installed.ToString(),i==0?null:id);
                state=u.Run(op,"",null,x=>Show(view,offset,x),null,package,null,entries);
            }catch(InvalidDataException){state=7;}catch(IOException){state=5;}catch(CryptographicException){state=7;}
            // A local build may be ahead of the catalog. Keep the published
            // release for reinstall, without relabeling the installed build.
            bool ahead=installed>0 && state==1 && Int32.Parse(entries[id].version)<installed;
            if(ahead)Show(view,offset,entries[id]);
            // Byte 4173 follows the result flag and the 32-byte icon digest.
            ReleaseInfo iconEntry;
            if(i>0 && (i>=count || view.ReadByte(offset+4173)==1) && entries.TryGetValue(id,out iconEntry)){
                bool fetch;
                OfferIcons.Put(view,offset,icons.Resolve(iconEntry,out fetch));
                if(fetch && requested.Add(id)){
                    // Batch operations reserve the first 4 KiB for 128 fixed-width IDs.
                    Put(view,missing++*32,id.PadRight(31,'\0'));
                }
            }else OfferIcons.Put(view,offset,null);
            view.Write(offset+4136,ahead?1:0);
            view.Write(offset+4096,state);
        }
        view.Write(4232,missing);
        icons.Prune(entries.Values);
        return 1;
    }
    // Live operations never launch an installer. Recheck disk state and ownership
    // inside the same mutex used by the scanner and the exit queue.
    internal static int InstallNew(ReleaseFeed feed,string digest,string id,string version,
        string pin,string profile,Action check){
        return ApplyLive(4,feed,digest,id,version,0,pin,profile,check);
    }
    internal static int ApplyLive(int op,ReleaseFeed feed,string digest,string id,string version,
        int installed,string pin,string profile,Action check,Action<ulong> consent=null){
        if(op<4 || op>6 || (op==4?installed!=0:installed<=0) || String.IsNullOrEmpty(id) ||
           String.Equals(id,VersionCatalog.Loader,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var package=new ModulePackage(id,installed,pin,profile);
        Action<Dictionary<string,byte[]>> commit=files=>{
            using(var gate=new Mutex(false,@"Local\NetModLoader.Setup.1")){
                bool locked=false;
                try{
                    try{locked=gate.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                    if(!locked)throw new IOException();
                    check();
                    package.Prepare(files);
                    package.Apply(files,null);
                }finally{if(locked)gate.ReleaseMutex();}
            }
        };
        if(op==6){commit(null);return 4;}
        var entries=feed.Pinned(digest);
        if(consent!=null){
            ulong item=VersionCatalog.Publication(entries,id);
            if(op!=4 || item==0)throw new InvalidDataException();
            consent(item);
        }
        var update=new Update(feed,installed.ToString(),id);
        int result=update.Run(4,version,null,x=>{},null,package,commit,entries);
        if(result==4)update.Discard(entries[id]);
        return result;
    }
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Length==3 && args[0]=="--batch")return Receive(Int32.Parse(args[1]),args[2]);
            if(args.Length!=2)return 5;
            int pid=Int32.Parse(args[0]), op=Int32.Parse(args[1]);
            if(op==8)return Receive(pid,null);
            if(op<1||op>7)return 5;
            using(var map=MemoryMappedFile.OpenExisting((op==7?@"Local\C5ML.Icons.":@"Local\C5ML.Update.")+pid))
            using(var view=map.CreateViewAccessor()){
                if(op!=6 && String.IsNullOrEmpty(Channel.Repo))return 6;
                var feed=op==6?null:LocalFeed();
                if(op==7)return new OfferIcons(feed,Channel.Modules).Download(view);
                if(op<=2)return CheckAll(view,feed,op,Channel.Version,Channel.Modules);
                string id=ReadId(view,0);
                int installed=view.ReadInt32(4132);
                if(op>=4){
                    using(var game=Process.GetProcessById(pid)){
                        var plan=LoaderPlan(game);
                        if(!String.Equals(typeof(Worker).Assembly.Location,plan.Location(WorkerFile),StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException();
                        ulong publication=0;
                        Action<ulong> consent=null;
                        if(op==4 && view.ReadByte(4220)==1)consent=item=>publication=item;
                        int result=ApplyLive(op,feed,ReadText(view,4152,64),id,ReadText(view,4,16),
                            installed,Channel.Modules,plan.Profile,()=>{
                                if(game.HasExited)throw new GameRunningException();
                                CheckGames(pid);
                            },consent);
                        // A failed Steam request must not retry a committed file operation.
                        if(result==4 && publication!=0)
                            view.Write(4216,(int)WorkshopSubscription.AfterInstall(plan.Game,publication));
                        if(op==6 && result==4)
                            view.Write(4216,(int)WorkshopSubscription.AfterRemoval(plan.Game,()=>LocalFeed().CachedPublication(id)));
                        return result;
                    }
                }
                var package=id.Length==0?null:new ModulePackage(id,installed,Channel.Modules,".");
                var u=new Update(feed,package==null?Channel.Version:installed.ToString(),package==null?null:id);
                return u.Run(3,ReadText(view,4,16),n=>{
                    if(view.ReadByte(4148)!=0)throw new OperationCanceledException();
                    view.Write(0,n);
                },x=>{},null,package,null,feed.Pinned(ReadText(view,4152,64)));
            }
        }catch(GameRunningException){return 8;}catch(InvalidDataException){return 7;}catch(CryptographicException){return 7;}catch(Exception){return 5;}
    }
}
