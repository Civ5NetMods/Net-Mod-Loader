using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

static class ModuleTests {
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Reject(Action action){
        try{action();}catch(InvalidDataException){return;}
        throw new Exception("Unsafe module accepted");
    }
    static byte[] Utf(string s){return Encoding.UTF8.GetBytes(s);}
    internal static Dictionary<string,byte[]> Package(ECDsaCng key,string id,int version){
        var files=new Dictionary<string,byte[]>();
        var body=new byte[308];
        Utf("CML1").CopyTo(body,0);BitConverter.GetBytes(version).CopyTo(body,4);
        body[8]=1;body[12]=15;Utf(id).CopyTo(body,20);Utf(id=="SampleMod"?"Sample Network Mod":"Host Guard").CopyTo(body,52);
        int offset=148;
        foreach(string name in new[]{"Civ5"+id+".dll","C5ML"+id+"Session.lua","C5ML"+id+"Session.xml","C5ML"+id+"Lobby.lua","C5ML"+id+"Lobby.xml"}){
            files[name]=Utf(name+"/"+version);
            using(var h=SHA256.Create())h.ComputeHash(files[name]).CopyTo(body,offset);
            offset+=32;
        }
        files["C5ML.module"]=body.Concat(key.SignData(body)).ToArray();
        string props=version==1?"":"<Properties><ModuleVersion>"+version+"</ModuleVersion></Properties>";
        files[id+".modinfo"]=Utf("<Mod id=\"080499be-5da3-45a6-a2a8-6356128ba4d3\" version=\"1\">"+props+"</Mod>");
        return files;
    }
    static byte[] Zip(Dictionary<string,byte[]> files,string prefix="Host Guard"){
        using(var b=new MemoryStream()){
            using(var archive=new ZipArchive(b,ZipArchiveMode.Create,true))
                foreach(var f in files)using(var s=archive.CreateEntry(prefix+"/"+f.Key).Open())s.Write(f.Value,0,f.Value.Length);
            return b.ToArray();
        }
    }
    static void Match(string dir,Dictionary<string,byte[]> files){
        foreach(var file in files)Check(File.ReadAllBytes(Path.Combine(dir,file.Key)).SequenceEqual(file.Value),file.Key);
    }
    static void QueueTests(string docs,string backup,string cache,string pub,string pin,ECDsaCng key,
        ECDsaCng updates,SignedRecord setup,Dictionary<string,byte[]> before,Dictionary<string,byte[]> after){
        Check(!Worker.CleanExit(true,true,-1)&&!Worker.CleanExit(false,true,0)&&
            !Worker.CleanExit(true,false,0)&&Worker.CleanExit(true,true,0),"exit gate");
        var loader=new Worker.Job{Op=6,Id=""};
        var a=new Worker.Job{Op=5,Id="HostGuard",Installed=1};
        var b=new Worker.Job{Op=5,Id="SampleMod",Installed=1};
        var order=new List<string>();
        var report=Worker.Execute(new[]{loader,a,b},j=>{},j=>order.Add(j.Id));
        Check(String.Join(",",order)=="HostGuard,SampleMod," && report.Text().Contains("Host Guard, Sample Mod, Net Mod Loader"),"loader last and one report");
        report=Worker.Execute(new[]{a,b,loader},j=>{},j=>{if(j==a)throw new IOException("injected");});
        Check(report.Failed.Count==2&&report.Deleted.Single()=="Sample Mod","retain loader on failure");
        using(var map=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null,32+2*120))
        using(var view=map.CreateViewAccessor()){
            view.Write(0,2);view.Write(32,6);view.Write(152,5);view.Write(156,1);
            view.WriteArray(160,Utf("HostGuard"),0,9);
            Check(Worker.ReadJobs(view)[0].Id=="HostGuard","decode two removals");
            view.Write(152,4);view.WriteArray(192,Utf("1.0.0"),0,5);
            view.WriteArray(208,Utf(new string('A',64)),0,64);
            Reject(()=>Worker.ReadJobs(view));
            view.Write(32,5);view.Write(36,1);view.WriteArray(40,Utf("HostGuard"),0,9);
            Reject(()=>Worker.ReadJobs(view));
            view.Write(0,258);Reject(()=>Worker.ReadJobs(view));
            view.Write(0,1);view.Write(32,14);view.Write(36,0);
            view.WriteArray(72,Utf("1.0.0"),0,5);
            view.WriteArray(88,Utf(new string('A',64)),0,64);
            var consent=Worker.ReadJobs(view).Single();
            Check(consent.Subscribe && consent.Op==4 && consent.Id=="HostGuard","subscribe on queued first install");
            view.Write(36,1);Reject(()=>Worker.ReadJobs(view));
            view.Write(36,0);view.Write(32,4);
            Check(!Worker.ReadJobs(view).Single().Subscribe,"no consent inferred from install");
        }
        var first=Zip(before);
        var second=Zip(after,"Host Guard (v 1)");
        var sample=Package(key,"SampleMod",1);
        var another=Zip(sample);
        Func<string,byte[],int,SignedRecord> sign=(id,bytes,v)=>{
            var meta=new ReleaseInfo{product=id,workshopId=id=="SampleMod"?"8589934634":null,version=v.ToString(),releaseVersion="1.0."+(v-1),size=bytes.Length,
                sha256=Engine.Sha(bytes),notes="Changes",notesRu="Изменения"};
            var raw=Utf(new JavaScriptSerializer().Serialize(meta));
            return new SignedRecord(raw,key.SignData(raw));
        };
        var catalog=VersionCatalog.Sign(new[]{setup,sign("HostGuard",first,1),sign("SampleMod",another,1)},updates);
        int downloads=0;
        bool offline=false;
        var feed=new ReleaseFeed(cache,"Test/Queue",pub,pin,(url,max,progress)=>{
            if(url.EndsWith("versions.json"))return catalog;
            downloads++;
            if(offline)throw new IOException("offline");
            progress(100);
            if(url.EndsWith("SampleMod.zip"))return another;
            return url.Contains("v1.0.1/")?second:first;
        });
        feed.Load(true);
        string indexPath=Path.Combine(feed.Root,"workshop.bin");
        var index=File.ReadAllBytes(indexPath);
        Check(index.Length==148 && Encoding.ASCII.GetString(index,0,4)=="NMW1" &&
            BitConverter.ToUInt64(index,76)==8589934634UL,"signed Workshop index with two publications");
        File.SetLastWriteTimeUtc(feed.Cache,DateTime.UtcNow.AddDays(-3));
        Check(feed.CachedPublication("SampleMod")==8589934634UL && feed.CachedPublication("NetModLoader")==0 &&
              feed.CachedPublication("OtherMod")==0,"offline Workshop mapping");
        var x=new Worker.Job{Id=a.Id,Op=4,Version="1.0.0",Digest=feed.Snapshot};
        var y=new Worker.Job{Id=b.Id,Op=4,Version="1.0.0",Digest=feed.Snapshot};
        catalog=VersionCatalog.Sign(new[]{setup,sign("HostGuard",second,2)},updates);
        feed.Load(true);
        var plan=new Plan{Profile=docs};
        string host=Path.Combine(docs,@"MODS\Host Guard (v 1)"),other=Path.Combine(docs,@"MODS\Sample Network Mod (v 1)");
        Func<Worker.Job[],Worker.Summary> run=jobs=>Worker.ApplyQueue(jobs,plan,null,backup,pin,()=>feed,(label,value)=>{},()=>{});
        Check(feed.CachedPublication("SampleMod")==0 && File.ReadAllBytes(indexPath).Length==108,"catalog refresh");
        ulong subscribed=0;
        y.Subscribe=true;
        var added=Worker.ApplyQueue(new[]{x,y},plan,null,backup,pin,()=>feed,(label,value)=>{},()=>{},null,
            item=>{Check(Directory.Exists(other),"subscribe before commit");subscribed=item;return WorkshopSubscription.Result.Added;});
        Check(added.Added.Count==2 && downloads==2 && subscribed==8589934634UL,"pinned install and second publication");
        y.Subscribe=false;
        Console.WriteLine("PASS signed Workshop index, offline, refresh, pinned install consent for second mod");
        Match(host,before);Match(other,sample);
        Check(!Directory.Exists(Path.Combine(feed.Root,Engine.Sha(first))) &&
            !Directory.Exists(Path.Combine(feed.Root,Engine.Sha(another))),"clean successful installs");
        var upgrade=new Worker.Job{Id=a.Id,Op=4,Version="1.0.1",Installed=1,Digest=feed.Snapshot};
        offline=true;
        report=run(new[]{upgrade,b});
        Check(report.Deleted.Count==1&&report.Failed.Count==1&&!Directory.Exists(other),"offline does not block removal");
        Match(host,before);
        offline=false;
        string folder=Path.Combine(feed.Root,Engine.Sha(second)),zip=Path.Combine(folder,"HostGuard.zip");
        string dll=Path.Combine(host,"Civ5HostGuard.dll");
        File.WriteAllText(dll,"changed");
        Check(run(new[]{upgrade}).Failed.Count==1 && File.ReadAllBytes(zip).SequenceEqual(second),
            "keep verified download on failed apply");
        File.WriteAllBytes(dll,before["Civ5HostGuard.dll"]);
        string sentinel=Path.Combine(folder,"keep.txt");
        File.WriteAllText(sentinel,"other");
        report=run(new[]{y,upgrade});
        Check(report.Changed.Count==1&&report.Added.Count==1&&downloads==5,"cache reuse and retry");
        Check(!File.Exists(zip) && File.ReadAllText(sentinel)=="other" && File.Exists(feed.Cache) &&
            feed.Pinned(upgrade.Digest).ContainsKey("HostGuard"),"remove only applied archive");
        Match(host,after);
        Check(!Directory.Exists(Path.Combine(docs,@"MODS\Host Guard (v 2)")),"no duplicate on upgrade");
        a.Installed=2;
        var requested=new List<string>();
        report=Worker.ApplyQueue(new[]{a,b},plan,null,backup,pin,()=>feed,(label,value)=>{},()=>{},id=>{
            Check(!Directory.Exists(id==a.Id?host:other),"Steam before file removal");
            requested.Add(id);
            return id==a.Id?WorkshopSubscription.Result.Unknown:WorkshopSubscription.Result.Unmanaged;
        });
        Check(requested.Count==2 && report.WorkshopWarnings.Count==1 && report.Failed.Count==0,"Steam warning independent from local removal");
        Check(report.Deleted.Count==2&&!Directory.Exists(host)&&!Directory.Exists(other),"two real removals");
        var u=new Update(feed,"0",a.Id);
        var fresh=new ModulePackage(a.Id,0,pin,docs,backup);
        Check(u.Run(3,x.Version,p=>{},r=>{},null,fresh,null,feed.Pinned(x.Digest))==3,"download for live install");
        Func<string,int> install=id=>Worker.InstallNew(feed,x.Digest,id,x.Version,pin,docs,()=>{});
        Reject(()=>install(""));
        Reject(()=>install(VersionCatalog.Loader));
        Reject(()=>Worker.InstallNew(feed,x.Digest,a.Id,x.Version,pin,docs,()=>{throw new InvalidDataException();}));
        Check(!Directory.Exists(host),"no write on failure");
        Directory.CreateDirectory(host);
        string keep=Path.Combine(host,"keep");
        File.WriteAllText(keep,"existing");
        Reject(()=>install(a.Id));
        Check(File.ReadAllText(keep)=="existing","never overwrite existing directory");
        File.Delete(keep);
        Check(install(a.Id)==4,"live install from pinned verified package");
        Match(host,before);
        Check(!Directory.Exists(Path.Combine(feed.Root,Engine.Sha(first))) &&
            !Directory.GetDirectories(docs,".c5ml-*").Any(),"clean archive and stage");
        Check(u.Run(3,x.Version,p=>{},r=>{},null,fresh,null,feed.Pinned(x.Digest))==3,"download again");
        Reject(()=>install(a.Id));
        Match(host,before);
        var current=new ModulePackage(a.Id,1,pin,docs,backup);
        var live=new Update(feed,"1",a.Id);
        Check(live.Run(3,upgrade.Version,p=>{},r=>{},null,current,null,feed.Pinned(upgrade.Digest))==3,"download signed revision");
        Func<int,int,int> apply=(op,v)=>Worker.ApplyLive(op,feed,upgrade.Digest,a.Id,upgrade.Version,v,pin,docs,()=>{});
        Reject(()=>apply(5,0));
        Reject(()=>apply(6,0));
        Reject(()=>Worker.ApplyLive(6,null,null,VersionCatalog.Loader,null,1,pin,docs,()=>{}));
        Reject(()=>Worker.ApplyLive(5,feed,upgrade.Digest,a.Id,upgrade.Version,1,pin,docs,()=>{throw new InvalidDataException();}));
        Match(host,before);
        using(var locked=File.Open(dll,FileMode.Open,FileAccess.Read,FileShare.Read)){
            bool failed=false;
            try{apply(5,1);}catch(IOException){failed=true;}
            Check(failed && File.Exists(zip),"locked live module was replaced or download discarded");
        }
        Match(host,before);
        Check(apply(5,1)==4 && !File.Exists(zip),"live update");
        Match(host,after);
        Reject(()=>apply(6,1));
        Match(host,after);
        File.WriteAllText(keep,"private");
        File.WriteAllBytes(dll+"~RF176fc930.TMP",before["Civ5HostGuard.dll"]);
        Check(Worker.ApplyLive(6,null,null,a.Id,null,2,pin,docs,()=>{})==4,"offline live removal");
        Check(!Directory.Exists(host),"live removal left an occupied directory");
        var saved=Directory.GetDirectories(docs,"NetModLoader-HostGuard-*")
            .Single(d=>File.Exists(Path.Combine(d,"keep")));
        Check(File.ReadAllText(Path.Combine(saved,"keep"))=="private" &&
            Directory.GetFileSystemEntries(saved).Length==1,"only private file retained");
        Check(install(a.Id)==4,"reinstall after live removal");
        Match(host,before);
        Console.WriteLine("PASS live install, update, lock rollback, stale revision, offline removal and reinstall");
        Console.WriteLine("PASS queue, exit gate, loader last, signed snapshots, offline retry, batch installs and removals");
    }
    static void Subscriptions(){
        const ulong guard=3858250185UL,loader=3858250019UL;
        var list=new HashSet<ulong>{loader};
        int calls=0;
        Action<ulong> add=x=>{calls++;list.Add(x);};
        Check(WorkshopSubscription.Change(VersionCatalog.Builtin("OtherMod"),list.Contains,add,ms=>{},true)==WorkshopSubscription.Result.Unmanaged &&
            calls==0,"no subscription for unknown ID");
        Check(WorkshopSubscription.Change(guard,list.Contains,add,ms=>{},true)==WorkshopSubscription.Result.Added &&
            calls==1 && list.SetEquals(new[]{guard,loader}),"subscribe after successful first install");
        Check(WorkshopSubscription.Change(guard,list.Contains,add,ms=>{},true)==WorkshopSubscription.Result.Present &&
            calls==1,"do not repeat subscription");
        list.Remove(guard);calls=0;
        Action<ulong> remove=x=>{calls++;list.Remove(x);};
        Check(WorkshopSubscription.Change(guard,list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Absent && calls==0,"absent");
        list.Add(guard);
        Check(WorkshopSubscription.Change(VersionCatalog.Builtin("OtherMod"),list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Unmanaged && calls==0,"unknown module");
        Check(WorkshopSubscription.Change(guard,x=>{throw new IOException();},remove,ms=>{})==WorkshopSubscription.Result.Unknown && calls==0,"Steam offline");
        Check(WorkshopSubscription.Change(guard,list.Contains,x=>{},ms=>{})==WorkshopSubscription.Result.Unknown,"missing confirmation");
        Check(WorkshopSubscription.Change(guard,list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Removed &&
            calls==1 && list.SetEquals(new[]{loader}),"exact subscription removed without a Civ V link");
        Check(WorkshopSubscription.Change(guard,list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Absent && calls==1,"idempotent");
        int reads=0,sends=0,pauses=0;
        Check(WorkshopSubscription.Change(loader,list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Unmanaged &&
            list.Contains(loader),"module cannot unsubscribe the loader");
        int loaderRequests=0;
        var loaderResult=WorkshopSubscription.RemoveLoader(list.Contains,id=>{
            loaderRequests++;Check(id==loader,"wrong loader publication");list.Remove(id);
        },ms=>{});
        Check(loaderResult==WorkshopSubscription.Result.Removed && loaderRequests==1 && !list.Contains(loader),"loader unsubscribe");
        Check(WorkshopSubscription.RemoveLoader(list.Contains,remove,ms=>{})==WorkshopSubscription.Result.Absent,"loader already absent");
        Check(WorkshopSubscription.RemoveLoader(id=>{throw new IOException();},remove,ms=>{})==WorkshopSubscription.Result.Unknown,"loader offline");
        list.Add(loader);
        var delayed=WorkshopSubscription.Change(guard,item=>++reads<4,
            item=>sends++,ms=>pauses++);
        Check(delayed==WorkshopSubscription.Result.Removed && sends==1 && reads==4 && pauses==2,
            "stale Steam list after unsubscribe");
        reads=sends=0;
        var lost=WorkshopSubscription.Change(guard,item=>{
            if(++reads==2)throw new IOException();
            return reads==1;
        },item=>{sends++;throw new TimeoutException();},ms=>{});
        Check(lost==WorkshopSubscription.Result.Removed && sends==1 && reads==3,"lost Steam reply");
        reads=sends=0;
        var stale=WorkshopSubscription.Change(guard,item=>{reads++;return true;},item=>sends++,ms=>{});
        Check(stale==WorkshopSubscription.Result.Unknown && sends==1 && reads==6,"bounded confirmation without resending");
        Func<uint,byte[]> page=start=>{
            var bytes=new byte[616];
            bytes[0]=1;bytes[4]=1;bytes[8]=2;
            BitConverter.GetBytes(start==0?loader:guard).CopyTo(bytes,16);
            return bytes;
        };
        Check(WorkshopSubscription.Contains(guard,page) && !WorkshopSubscription.Contains(42,page),"pagination");
        Reject(()=>WorkshopSubscription.Contains(guard,start=>new byte[616]));
        Reject(()=>WorkshopSubscription.Contains(guard,start=>{var data=page(start);data[4]=0;return data;}));
        Console.WriteLine("PASS Steam subscription without Civ V link, absent, offline, delayed list, lost callback, single request, pagination");
    }
    public static void Run(string root){
        Subscriptions();
        string docs=Path.Combine(root,"ModuleProfile"),mods=Path.Combine(docs,"MODS"),
            folder=Path.Combine(mods,"Renamed package"),backup=Path.Combine(root,"ModuleBackups"),
            user=Path.Combine(docs,"ModUserData"),cache=Path.Combine(root,"ModuleCache");
        Directory.CreateDirectory(user);Directory.CreateDirectory(folder);
        var data=new Dictionary<string,byte[]>{
            {"Civ5HostGuard-1.db",Utf("Ban1=synthetic")},
            {"Civ5HostGuardNames-1.db",Utf("Names_test=HG1\n007\nАнна")},
            {"Civ5ModLoader-1.db",Utf("Enabled_HostGuard=0")}};
        foreach(var d in data)File.WriteAllBytes(Path.Combine(user,d.Key),d.Value);
        using(var updates=new ECDsaCng(256))
        using(var key=new ECDsaCng(256)){
            updates.HashAlgorithm=CngAlgorithm.Sha256;
            string pub=Convert.ToBase64String(updates.Key.Export(CngKeyBlobFormat.EccPublicBlob));
            key.HashAlgorithm=CngAlgorithm.Sha256;
            string pin=Convert.ToBase64String(key.Key.Export(CngKeyBlobFormat.EccPublicBlob));
            WorkshopTests.Run(root,key,pin);
            const string id="HostGuard";
            var before=Package(key,id,1);var after=Package(key,id,2);
            foreach(var pair in before)File.WriteAllBytes(Path.Combine(folder,pair.Key),pair.Value);
            File.WriteAllText(Path.Combine(folder,"local.txt"),"keep");
            var mod=new ModulePackage(id,1,pin,docs,backup);
            var repo=ModulePackage.Repository("Civ5NetMods/Net-Mod-Loader",id);
            Check(repo=="Civ5NetMods/Host-Guard","repo");
            var bytes=Zip(after,"Host Guard (v 1)");
            var meta=new ReleaseInfo{product=id,version="2",releaseVersion="1.0.1",size=bytes.Length,sha256=Engine.Sha(bytes),notes="Host notes",notesRu="Тест"};
            var json=Utf(new JavaScriptSerializer().Serialize(meta));var sig=key.SignData(json);
            var loader=new ReleaseInfo{product="NetModLoader",version="1.0.0",size=5,sha256=Engine.Sha(bytes),notes="Test",notesRu="Тест"};
            var raw=Utf(new JavaScriptSerializer().Serialize(loader));
            var setup=new SignedRecord(raw,updates.SignData(raw));
            string baseUrl="https://github.com/"+repo+"/releases/";
            int hits=0;
            Update.Get fetch=delegate(string url,int max,Action<int> progress){
                hits++;
                if(url=="https://raw.githubusercontent.com/Civ5NetMods/Net-Mod-Loader/main/versions.json")
                    return VersionCatalog.Sign(new[]{setup,new SignedRecord(json,sig)},updates);
                Check(url==baseUrl+"download/v1.0.1/HostGuard.zip" && max==bytes.Length,"module URL");
                progress(100);return bytes;
            };
            var u=new Update(new ReleaseFeed(cache,"Civ5NetMods/Net-Mod-Loader",pub,pin,fetch),"1",id);
            Dictionary<string,byte[]> prepared=null;
            Func<int,string,int> run=(op,version)=>u.Run(op,version,n=>Check(n==100,"progress"),
                x=>Check(x.notesRu=="Тест","localized notes"),null,mod,d=>prepared=d);
            Check(run(1,"")==2 && run(1,"")==2 && hits==1,"module cache");
            sig[0]^=1;Reject(()=>run(2,""));sig[0]^=1;
            Reject(()=>ReleaseInfo.Verify(json,sig,pin,"OtherMod"));
            Check(run(3,"9")==2 && !u.Ready(meta),"release changed");
            bytes[0]^=1;Reject(()=>run(3,"1.0.1"));bytes[0]^=1;
            Check(run(3,"1.0.1")==3 && prepared==null,"module download");
            Match(folder,before);
            File.WriteAllText(u.FileFor(meta),"tampered");
            Check(run(4,"1.0.1")==2 && prepared==null,"tampered cache");
            Check(run(3,"1.0.1")==3 && run(4,"1.0.1")==4 && prepared!=null,"verified handoff");
            Reject(()=>mod.Unpack(new MemoryStream(Zip(before)),1));
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after,"Host Guard (v 2)")),2));
            string info=Encoding.UTF8.GetString(after[id+".modinfo"]);
            after[id+".modinfo"]=Utf(info.Replace("version=\"1\"","version=\"2\""));
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));
            after[id+".modinfo"]=Utf(info.Replace(">2<",">3<"));
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));
            after[id+".modinfo"]=Utf(info);
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after,"Host Guard (v bad)")),2));
            Reject(()=>mod.Unpack(new MemoryStream(Zip(Package(key,"OtherMod",2))),2));
            after["../out.txt"]=Utf("foreign");
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after.Remove("../out.txt");
            after["Civ5HostGuard.dll"][0]^=1;
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after["Civ5HostGuard.dll"][0]^=1;
            after["C5ML.module"][310]^=1;
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after["C5ML.module"][310]^=1;
            var install=new ModulePackage(id,0,pin,docs,backup);
            Reject(()=>install.Prepare(null));
            Reject(()=>install.Prepare(prepared)); // already installed in a renamed directory
            mod.Prepare(prepared);
            string dll=Path.Combine(folder,"Civ5HostGuard.dll");
            File.WriteAllText(dll,"changed");Reject(()=>mod.Apply(prepared,null));
            File.WriteAllBytes(dll,before["Civ5HostGuard.dll"]);
            Action<int> fail=i=>{if(i==3)throw new IOException("injected");};
            try{mod.Apply(prepared,fail);throw new Exception("no rollback");}catch(IOException){}
            Match(folder,before);Match(user,data);
            Check(File.ReadAllText(Path.Combine(folder,"local.txt"))=="keep","update rollback lost extra");
            string orphan=dll+"~RF176fc930.TMP";
            File.WriteAllBytes(orphan,before["Civ5HostGuard.dll"]);
            Check(mod.Apply(prepared,null)==null && !File.Exists(orphan),"update left temporary files");
            Match(folder,after);Match(user,data);
            Check(File.ReadAllText(Path.Combine(folder,"local.txt"))=="keep","update lost extra");
            Directory.CreateDirectory(Path.Combine(folder,"private"));
            File.WriteAllText(Path.Combine(folder,@"private\notes.txt"),"custom");
            File.WriteAllBytes(orphan,before["Civ5HostGuard.dll"]);
            var removal=new ModulePackage(id,2,pin,docs,backup);
            removal.Prepare(null);
            try{removal.Apply(null,fail);throw new Exception("no delete rollback");}catch(IOException){}
            Match(folder,after);Match(user,data);
            Check(File.Exists(orphan),"failed removal did not restore original directory");
            string saved=removal.Apply(null,null);
            Match(user,data);
            Check(!Directory.Exists(folder) && Directory.GetFileSystemEntries(saved).Length==2 &&
                File.ReadAllText(Path.Combine(saved,"local.txt"))=="keep" &&
                File.ReadAllText(Path.Combine(saved,@"private\notes.txt"))=="custom","preserve private files outside MODS");
            var first=new Update(new ReleaseFeed(cache,"Civ5NetMods/Net-Mod-Loader",pub,pin,fetch),"0",id);
            var dest=Path.Combine(mods,"Host Guard (v 1)");
            prepared=null;
            Check(first.Run(4,"1.0.1",null,x=>{},null,install,d=>prepared=d)==4 && prepared!=null,"install handoff");
            install.Prepare(prepared);
            Directory.CreateDirectory(dest);
            string foreign=Path.Combine(dest,"unrelated.txt");
            File.WriteAllText(foreign,"keep");
            Reject(()=>install.Apply(prepared,null));
            Check(File.ReadAllText(foreign)=="keep","overwrote existing contents");
            File.Delete(foreign);Directory.Delete(dest);
            try{install.Apply(prepared,fail);throw new Exception("no install rollback");}catch(IOException){}
            Check(!Directory.Exists(dest),"failed install not rolled back");
            Check(install.Apply(prepared,null)==null,"unexpected first install backup");
            Match(dest,after);Match(user,data);
            Reject(()=>install.Apply(prepared,null));
            var uninstall=new ModulePackage(id,2,pin,docs,backup);
            uninstall.Prepare(null);uninstall.Apply(null,null);
            Check(!Directory.Exists(dest),"uninstall after install");
            Directory.CreateDirectory(dest);
            string leftover=Path.Combine(dest,"Civ5HostGuard.dll~RF176fc930.TMP");
            File.WriteAllBytes(leftover,before["Civ5HostGuard.dll"]);
            string otherTmp=Path.Combine(dest,"Civ5Other.dll~RF176fc930.TMP");
            File.WriteAllText(otherTmp,"private");
            Reject(()=>install.Prepare(prepared));
            Check(File.Exists(leftover) && File.ReadAllText(otherTmp)=="private","foreign temp touched");
            File.Delete(otherTmp);
            install.Prepare(prepared);
            try{install.Apply(prepared,fail);throw new Exception("legacy install rollback missed");}catch(IOException){}
            Check(File.Exists(leftover) && Directory.GetFiles(dest).Length==1,"rollback lost legacy residue");
            Check(install.Apply(prepared,null)==null && !File.Exists(leftover),"legacy residue blocked install");
            Match(dest,after);
            var clean=new ModulePackage(id,2,pin,docs);
            clean.Prepare(null);
            Check(clean.Apply(null,null)==null && !Directory.Exists(dest),"clean removal");
            Check(!Directory.Exists(backup) && Directory.GetDirectories(docs,"NetModLoader-HostGuard-*").Single()==saved &&
                !Directory.GetDirectories(docs,".c5ml-*").Any(),"temporary copies retained");
            Console.WriteLine("PASS directory rollback, private files, legacy DLL residue, reinstall and no persistent backups");
            var sample=Package(key,"OtherMod",1);
            string second=Path.Combine(mods,"Another");
            Directory.CreateDirectory(second);
            foreach(var pair in sample)File.WriteAllBytes(Path.Combine(second,pair.Key),pair.Value);
            var secondMod=new ModulePackage("OtherMod",1,pin,docs,backup);
            secondMod.Prepare(null);secondMod.Apply(null,null);
            Check(!Directory.Exists(second),"empty folder left behind");
            QueueTests(docs,backup,cache,pub,pin,key,updates,setup,before,after);
            Match(user,data);
        }
        Console.WriteLine("PASS signed module install, updates and removal, package checks, stale files, backup, rollback, bans, aliases, preferences");
    }
}
