using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

static class UpdateTests {
    public static int Child(string[] args){
        try{
            string token=Environment.GetEnvironmentVariable("C5ML_FIXTURE");
            if(args[0]=="--fixture-remove" || args[0]=="--remove-copy"){
                string docs=Environment.GetEnvironmentVariable("C5ML_FIXTURE_DOCS");
                string root=Environment.GetEnvironmentVariable("C5ML_FIXTURE_BACKUP");
                if(args[0]=="--fixture-remove")
                    return Handoff.StartRemoval(Engine.Inspect(Environment.GetEnvironmentVariable("C5ML_FIXTURE_DIR"),docs),root)?0:1;
                string backup;
                var plan=Handoff.ReceiveRemoval(args,docs,root,out backup);
                using(var original=File.Open(plan.Location(Engine.WorkshopExe),FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(original.Length>0,"original EXE still locked");
                using(var done=EventWaitHandle.OpenExisting(token+"--remove-copy"))done.Set();
                return 0;
            }
            using(var gate=EventWaitHandle.OpenExisting(token+args[0])){
                if(args[0]=="--fixture-wait")return gate.WaitOne(25000)?0:2;
                if(args[0]=="--fixture-progress"){
                    var plan=Engine.Inspect(Environment.GetEnvironmentVariable("C5ML_FIXTURE_DIR"),
                        Environment.GetEnvironmentVariable("C5ML_FIXTURE_DOCS"));
                    bool waiting=true;
                    Handoff.Finish(plan,Environment.GetEnvironmentVariable("C5ML_FIXTURE_BACKUP"),()=>true,p=>{
                        Handoff.ReportProgress(p);
                        // The parent must receive an intermediate value before setup can finish.
                        if(waiting && p>=10){
                            Check(gate.WaitOne(5000),"progress buffered until exit");
                            waiting=false;
                        }
                        Thread.Sleep(12);
                    });
                    return 0;
                }
                using(var game=Process.GetProcessById(Int32.Parse(args[1])))
                using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+args[2])){
                    Handoff.ApplyTo(game,ready,Environment.GetEnvironmentVariable("C5ML_FIXTURE_DIR"),
                        Environment.GetEnvironmentVariable("C5ML_FIXTURE_DOCS"),Environment.GetEnvironmentVariable("C5ML_FIXTURE_BACKUP"));
                }
                gate.Set();return 0;
            }
        }catch(Exception e){
            if(args[0]=="--remove-copy" || args[0]=="--fixture-remove")
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"handoff-error.txt"),e.ToString());
            Console.Error.WriteLine(e);return 1;
        }
    }
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    static void Reject<T>(Action f) where T:Exception {
        try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);
    }
    static string Md5(byte[] data){
        using(var md5=MD5.Create())return BitConverter.ToString(md5.ComputeHash(data)).Replace("-","");
    }
    static void Icons(string root,ECDsaCng key,ECDsaCng modules,SignedRecord loader,string pub,string pin){
        byte[] art=new byte[ReleaseInfo.IconSize];
        uint[] header={0x20534444,124,0x100f,64,64,256,0,0,0,0,0,0,0,0,0,0,0,0,0,32,0x41,0,32,0xff0000,0xff00,0xff,0xff000000,0x1000};
        Buffer.BlockCopy(header,0,art,0,header.Length*4);
        string first=Engine.Sha(art);
        var json=new JavaScriptSerializer();
        Func<string,string,SignedRecord> sign=(id,hash)=>{
            var info=new ReleaseInfo{product=id,version="1",releaseVersion="2.1.0",size=5,
                sha256=first,notes="Test",notesRu="Test",iconSha256=hash};
            string text=json.Serialize(info);
            if(id=="LegacyMod")text=text.Replace("\"iconSha256\":null,","");
            var raw=Encoding.UTF8.GetBytes(text);
            return new SignedRecord(raw,modules.SignData(raw));
        };
        Func<string,byte[]> catalog=hash=>VersionCatalog.Sign(new[]{loader,sign("SampleMod",hash),
            sign("LegacyMod",null),sign("NoIcon",null)},key);
        Reject<InvalidDataException>(()=>VersionCatalog.Verify(catalog("../icon"),pub,pin));
        byte[] current=catalog(first),response=art;
        int requests=0;
        string requested=null;
        var feed=new ReleaseFeed(Path.Combine(root,"IconTest"),"Test/Loader",pub,pin,delegate(string url,int max,Action<int> progress){
            if(url.EndsWith("/versions.json"))return current;
            requested=url;requests++;
            if(response==null)throw new IOException();
            return response;
        });
        var icons=new OfferIcons(feed,pin);
        using(var map=MemoryMappedFile.CreateNew(null,Worker.Header+Worker.Stride*6))
        using(var view=map.CreateViewAccessor()){
            int offer=Worker.Header+3*Worker.Stride;
            Action check=()=>{
                view.Write(4140,1);
                Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1,"icon catalog");
            };
            Func<int> download=()=>{
                view.Write(4140,view.ReadInt32(4232));
                return icons.Download(view);
            };
            check();
            Check(requests==0 && view.ReadInt32(4232)==1 && view.ReadByte(offer+4140)==0,"only missing icon scheduled");
            Check(download()==1 && requests==1 && requested=="https://raw.githubusercontent.com/Test/Sample-Mod/v2.1.0/src/Icon.dds","release asset URL");
            check();
            Check(view.ReadInt32(4232)==0 && view.ReadByte(offer+4140)==1 && requests==1,"cache hit");
            File.WriteAllText(icons.Texture(first),"invalid");
            check();
            Check(view.ReadInt32(4232)==1 && download()==1 && requests==2,"repair corrupt cache");
            byte[] updated=(byte[])art.Clone();updated[128]=3;
            string second=Engine.Sha(updated);
            current=catalog(second);response=null;
            check();
            Check(download()==2 && requests==3,"offline icon");
            check();
            Check(view.ReadInt32(4232)==0 && view.ReadByte(offer+4140)==1 && File.Exists(icons.Texture(first)),"fallback and cooldown");
            string retry=Path.Combine(Path.GetDirectoryName(icons.Texture(second)),second+".retry");
            File.SetLastWriteTimeUtc(retry,DateTime.UtcNow.AddHours(-1));
            response=art;
            check();
            Check(download()==2 && !File.Exists(icons.Texture(second)),"wrong bytes rejected");
            File.SetLastWriteTimeUtc(retry,DateTime.UtcNow.AddHours(-1));
            response=updated;
            check();
            Check(download()==1 && requests==5,"icon change");
            check();
            Check(!File.Exists(icons.Texture(first)) && File.Exists(icons.Texture(second)),"unused icon pruned");
            current=VersionCatalog.Sign(new[]{loader,sign("SampleMod",null),sign("SecondMod",second)},key);
            check();
            Check(view.ReadInt32(4232)==0 && File.Exists(icons.Texture(second)),"shared icon preserved");
            current=catalog(null);check();
            Check(!File.Exists(icons.Texture(second)) && view.ReadInt32(4232)==0 && requests==5,"null and legacy never fetch");
            response=new byte[ReleaseInfo.IconSize];current=catalog(Engine.Sha(response));check();
            Check(download()==2 && !File.Exists(icons.Texture(Engine.Sha(response))),"signed hash with invalid DDS header");
            view.Write(4140,2);
            byte[] name=Encoding.ASCII.GetBytes("SampleMod".PadRight(32,'\0'));
            view.WriteArray(Worker.Header+Worker.Stride+4100,name,0,32);
            view.Write(Worker.Header+Worker.Stride+4132,1);
            current=catalog(first);
            Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1 && view.ReadInt32(4232)==0,"installed mod does not download an icon");
            int local=Worker.Header+Worker.Stride;
            view.Write(local+4173,(byte)1);
            response=art;
            Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1 && view.ReadInt32(4232)==1 &&
                view.ReadByte(local+4140)==0,"installed without a package icon");
            int beforeDownload=requests;
            Check(download()==1 && requests==beforeDownload+1,"installed fallback download");
            view.Write(4140,2);
            Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1 && view.ReadInt32(4232)==0 &&
                view.ReadByte(local+4140)==1 && requests==beforeDownload+1,"installed fallback cache hit");
            view.Write(local+4173,(byte)0);
            Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1 && view.ReadByte(local+4140)==0,
                "local icon takes priority again");
            view.Write(local+4173,(byte)1);
            current=catalog(null);
            Check(Worker.CheckAll(view,feed,2,Engine.Release,pin)==1 && view.ReadInt32(4232)==0 &&
                view.ReadByte(local+4140)==0,"installed without a catalog icon");
        }
        Console.WriteLine("PASS signed offer icons, cache and retry, update, shared fallback, null, legacy, malformed image, installed modules");
    }
    public static void Run(string root,string game,string other,string docs,string backups,string output){
        var selfPath=typeof(UpdateTests).Assembly.Location;
        foreach(int result in new[]{0,1}){
            using(var queue=MemoryMappedFile.CreateNew(null,32))
            using(var view=queue.CreateViewAccessor())
            using(var child=Process.Start(new ProcessStartInfo(selfPath,"--fixture-exit "+result){UseShellExecute=false,CreateNoWindow=true})){
                view.Write(8,1);
                Check(Worker.AwaitExit(child,view,10000)==(result==0),"reject abnormal exit");
                view.Write(8,2);
                Check(!Worker.AwaitExit(child,view,1000),"reject revoked exit");
            }
        }
        const string fixtureVersion="0.0.0";
        Engine.Apply(Engine.Inspect(game,docs),Mode.Install,backups,null);
        Engine.Apply(Engine.Inspect(other,docs),Mode.Install,backups,null);
        var target=Engine.Inspect(other,docs);
        string receipt=target.Location(Engine.DLC+"\\"+Engine.Receipt);
        string fixture=File.ReadAllText(receipt).Replace(Engine.Release,fixtureVersion);
        File.WriteAllText(receipt,fixture);
        var plan=Engine.Inspect(other,docs);
        Check(plan.Mode==Mode.Update,"update available");
        string setupPath=plan.Location(Engine.Helper+"\\"+Update.SetupName);
        string infoPath=plan.Location(Engine.Helper+@"\NetModLoaderSetup.modinfo");
        byte[] oldSetup=Encoding.ASCII.GetBytes("old installer");
        string info="<Mod id=\"cee21563-6b59-45f2-90cf-3fba847c37b1\" version=\"1\">"+
            "<Properties><Description>Contains NetModLoaderSetup.exe 0.0.0 for manual installation.</Description></Properties>"+
            "<Files><File md5=\""+Md5(oldSetup)+"\" import=\"0\">NetModLoaderSetup.exe</File></Files></Mod>";
        File.WriteAllBytes(setupPath,oldSetup);
        File.WriteAllText(infoPath,info.Replace("cee21563","00000000"));
        Reject<InvalidOperationException>(()=>Engine.Apply(plan,Mode.Update,backups,null));
        File.WriteAllText(infoPath,info);
        File.WriteAllText(setupPath,"foreign");
        Reject<InvalidOperationException>(()=>Engine.Apply(plan,Mode.Update,backups,null));
        Check(File.ReadAllText(setupPath)=="foreign","unrelated installer overwritten");
        File.WriteAllBytes(setupPath,oldSetup);
        WorkshopTests.Seed(docs,infoPath);
        Reject<IOException>(()=>Engine.Apply(plan,Mode.Update,backups,i=>{
            if(i==100){
                Check(File.ReadAllBytes(setupPath).SequenceEqual(File.ReadAllBytes(selfPath)) &&
                    File.ReadAllText(infoPath).Contains(Md5(File.ReadAllBytes(selfPath))),"staged workshop pair");
                throw new IOException("injected");
            }
        }));
        Check(File.ReadAllBytes(setupPath).SequenceEqual(oldSetup) && File.ReadAllText(infoPath)==info &&
            File.ReadAllText(receipt)==fixture,"rollback workshop pair and receipt");
        Reject<TimeoutException>(()=>Handoff.Finish(plan,backups,()=>false));
        Check(File.ReadAllText(receipt)==fixture,"timeout changed file");
        using(var key=new ECDsaCng(256)){
            key.HashAlgorithm=CngAlgorithm.Sha256;
            string pub=Convert.ToBase64String(key.Key.Export(CngKeyBlobFormat.EccPublicBlob));
            byte[] exe=File.ReadAllBytes(Path.Combine(output,String.IsNullOrEmpty(Channel.Repo)?"NetModLoaderSetup-Dev.exe":Update.SetupName));
            var meta=new ReleaseInfo{product="NetModLoader",version=Engine.Release,size=exe.Length,sha256=Engine.Sha(exe),notes="Test",notesRu="Тест"};
            byte[] json=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(meta));
            byte[] sig=key.SignData(json);
            var loader=new SignedRecord(json,sig);
            string pin;
            byte[] catalog;
            using(var modules=new ECDsaCng(256)){
                modules.HashAlgorithm=CngAlgorithm.Sha256;
                pin=Convert.ToBase64String(modules.Key.Export(CngKeyBlobFormat.EccPublicBlob));
                Icons(root,key,modules,loader,pub,pin);
                var mod=new ReleaseInfo{product="HostGuard",version="2",size=5,sha256=Engine.Sha(exe),notes="Host",notesRu="Тест"};
                var raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(mod));
                var host=new SignedRecord(raw,modules.SignData(raw));
                catalog=VersionCatalog.Sign(new[]{loader,host},key);
                var serializer=new JavaScriptSerializer();
                Func<string,SignedRecord> signPublication=id=>{
                    var item=new ReleaseInfo{product="SecondMod",workshopId=id,version="1",size=5,
                        sha256=meta.sha256,notes="Test",notesRu="Тест"};
                    var data=Encoding.UTF8.GetBytes(serializer.Serialize(item));
                    return new SignedRecord(data,modules.SignData(data));
                };
                foreach(string bad in new[]{"0","01","-1"," 2","3858250019","3858250185","9223372036854775808"})
                    Reject<InvalidDataException>(()=>VersionCatalog.Verify(VersionCatalog.Sign(new[]{loader,host,signPublication(bad)},key),pub,pin));
                var ok=VersionCatalog.Sign(new[]{loader,host,signPublication("8589934634")},key);
                Check(VersionCatalog.Verify(ok,pub,pin)["SecondMod"].Publication()==8589934634UL,"64-bit publication");
                var wrapper=serializer.Deserialize<SignedRecord>(Encoding.UTF8.GetString(ok));
                Action rejectIndex=()=>Reject<InvalidDataException>(()=>VersionCatalog.Verify(Encoding.UTF8.GetBytes(serializer.Serialize(wrapper)),pub,pin));
                var brokenIndex=Convert.FromBase64String(wrapper.workshop);
                brokenIndex[brokenIndex.Length-1]^=1;
                wrapper.workshop=Convert.ToBase64String(brokenIndex);rejectIndex();
                wrapper.workshop=serializer.Deserialize<SignedRecord>(Encoding.UTF8.GetString(catalog)).workshop;rejectIndex();
                wrapper.workshop=null;rejectIndex();
                Console.WriteLine("PASS invalid, duplicate, loader, tampered, swapped and missing Workshop IDs");
                Reject<InvalidDataException>(()=>VersionCatalog.Verify(VersionCatalog.Sign(new[]{loader,host},modules),pub,pin));
                Reject<InvalidDataException>(()=>VersionCatalog.Verify(VersionCatalog.Sign(new[]{loader,new SignedRecord(raw,key.SignData(raw))},key),pub,pin));
                Reject<InvalidDataException>(()=>VersionCatalog.Verify(VersionCatalog.Sign(new[]{loader,host,host},key),pub,pin));
                Reject<InvalidDataException>(()=>VersionCatalog.Verify(VersionCatalog.Sign(new[]{host},key),pub,pin));
            }
            int hits=0,progress=0,launches=0;
            string prefix="https://github.com/Test/Loader/releases/";
            Update.Get fetch=delegate(string url,int max,Action<int> onProgress){
                hits++;
                if(url=="https://raw.githubusercontent.com/Test/Loader/main/versions.json")return catalog;
                Check(url==prefix+"download/v"+Engine.Release+"/"+Update.SetupName && max==exe.Length,"asset URL");
                onProgress(100);return exe;
            };
            string cache=Path.Combine(root,"Cache");
            var feed=new ReleaseFeed(cache,"Test/Loader",pub,pin,fetch);
            var u=new Update(feed,fixtureVersion);
            using(var map=MemoryMappedFile.CreateNew(null,Worker.Header+Worker.Stride*Worker.MaxTargets))
            using(var view=map.CreateViewAccessor()){
                view.Write(4140,Worker.MaxTargets);
                for(int i=1;i<Worker.MaxTargets;i++){
                    int offset=Worker.Header+i*Worker.Stride;
                    var name=Encoding.ASCII.GetBytes(i==1?"HostGuard":"Sample"+i);
                    view.WriteArray(offset+4100,name,0,name.Length);
                    view.Write(offset+4132,1);
                }
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==1 && view.ReadInt32(4224)==0,"one request for all targets");
                int first=Worker.Header+4096;
                Check(view.ReadInt32(first)==2 && view.ReadInt32(first+Worker.Stride)==2 &&
                    view.ReadInt32(first+128*Worker.Stride)==9,"batch states");
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==1 && view.ReadInt32(4224)==1,"local pass requests revalidation");
                Check(Worker.CheckAll(view,feed,2,fixtureVersion,pin)==1 && hits==2 && view.ReadInt32(4224)==0 && view.ReadInt32(4144)==0,"manual refresh all");
                view.Write(4228,(byte)1);
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==2 &&
                    view.ReadInt32(4224)==0 && view.ReadInt32(first+Worker.Stride)==2,"pinned inventory comparison");
                var absent=Encoding.ASCII.GetBytes(new string('F',64));
                view.WriteArray(4152,absent,0,64);
                bool missingSnapshot=false;
                try{Worker.CheckAll(view,feed,1,fixtureVersion,pin);}
                catch(FileNotFoundException){missingSnapshot=true;}
                Check(missingSnapshot && hits==2,"no fallback request for missing snapshot");
                view.Write(4228,(byte)0);
                int host=Worker.Header+Worker.Stride;
                view.Write(host+4132,9999);
                view.Write(host+4,(byte)0);
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && view.ReadInt32(host+4096)==1 &&
                    view.ReadInt32(host+4136)==1 && view.ReadByte(host+4)!=0,"keep catalog version for reinstall only");
                view.Write(4140,1);
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==2 && view.ReadInt32(4144)==1,"discover missing module");
                int offer=Worker.Header+Worker.Stride;
                byte[] product=new byte[32];view.ReadArray(offer+4100,product,0,32);
                Check(view.ReadInt32(offer+4096)==2 && view.ReadInt32(offer+4132)==0 &&
                    Encoding.ASCII.GetString(product).TrimEnd('\0')=="HostGuard","offer metadata");
            }
            Action<ReleaseInfo> show=x=>Check(x.notesRu=="Тест","notes");
            Action<string> block=path=>{throw new Exception("unrequested launch");};
            Func<int,int> run=op=>u.Run(op,Engine.Release,i=>progress=i,show,block);
            Check(run(1)==2 && hits==2,"cache");
            File.SetLastWriteTimeUtc(feed.Cache,DateTime.UtcNow.AddDays(-2));
            Check(run(1)==2 && hits==2 && feed.Local,"old catalog available offline");
            File.WriteAllText(feed.Cache,"bad cache");
            Check(run(1)==2 && hits==2 && File.ReadAllBytes(feed.Cache).SequenceEqual(catalog),"repair cache from signed snapshot");
            var good=catalog;
            catalog=(byte[])good.Clone();catalog[catalog.Length/2]^=1;
            Reject<InvalidDataException>(()=>run(2));
            Check(File.ReadAllBytes(feed.Cache).SequenceEqual(good) && run(1)==2 && hits==3,"invalid refresh preserved cache");
            catalog=good;
            var all=VersionCatalog.Verify(good,pub,pin);
            var subset=all.Where(pair=>pair.Key==VersionCatalog.Loader).ToDictionary(pair=>pair.Key,pair=>pair.Value);
            Check(ReleaseFeed.Advances(subset,all) && !ReleaseFeed.Advances(all,subset) &&
                  !ReleaseFeed.Advances(all,all),"prefer a newer complete embedded catalog only");
            var newerLocal=VersionCatalog.Verify(good,pub,pin);
            newerLocal[VersionCatalog.Loader].version="9999.0.0";
            Check(!ReleaseFeed.Advances(newerLocal,all),"keep a newer cache across reinstall");
            int conditional=0;
            var checkedFeed=new ReleaseFeed(cache,"Test/Conditional",pub,pin,fetch,
                delegate(string url,string validator,out string tag){
                    conditional++;
                    tag="\"test-v1\"";
                    Check(validator==(conditional==2?tag:null),"only revalidate matching signed data");
                    return conditional==2?null:good;
                });
            checkedFeed.Load(true);
            string previous=checkedFeed.Snapshot;
            checkedFeed.Load(true);
            Check(previous==checkedFeed.Snapshot && !checkedFeed.Local,"304 uses same snapshot without recheck loop");
            File.WriteAllText(checkedFeed.Cache,"broken");
            checkedFeed.Load(true);
            Check(conditional==3 && File.ReadAllBytes(checkedFeed.Cache).SequenceEqual(good),"corruption bypasses ETag");
            var sandbox=Path.Combine(root,"Trim");
            var snapshots=Directory.CreateDirectory(Path.Combine(sandbox,"Catalog")).FullName;
            string keep=Path.Combine(snapshots,feed.Snapshot+".json");
            string old=Path.Combine(snapshots,new string('A',64)+".json");
            string part=Path.Combine(sandbox,"versions.json."+Guid.NewGuid().ToString("N")+".part");
            string otherFile=Path.Combine(sandbox,"settings.json");
            var owned=new[]{keep,old,part,Path.Combine(sandbox,"versions.json"),Path.Combine(sandbox,"workshop.bin")};
            foreach(string f in owned.Concat(new[]{otherFile})){
                File.WriteAllText(f,"test");
                File.SetLastWriteTimeUtc(f,DateTime.UtcNow.AddDays(-35));
            }
            Engine.TrimUpdates(sandbox,feed.Snapshot,false);
            Check(!File.Exists(old) && !File.Exists(part) && File.Exists(keep) && File.Exists(owned[3]) &&
                  File.Exists(owned[4]) && File.Exists(otherFile),"retention and current snapshot");
            Engine.TrimUpdates(sandbox,null,true);
            Check(!owned.Any(File.Exists) && File.Exists(otherFile),"last uninstall respects unrelated files");
            var flat=new Update(feed,Engine.Release);
            var newer=new Update(feed,"99999.0.0");
            Check(flat.Run(3,Engine.Release,null,show,block)==1 && newer.Run(4,Engine.Release,null,show,block)==1,"no downgrade");
            Check(u.Run(3,"9.9.9",null,show,block)==2 && !u.Ready(meta),"release changed");
            var broken=new Update(new ReleaseFeed(cache,"Test/Loader",pub,pin,delegate{throw new EndOfStreamException();}),fixtureVersion);
            Reject<EndOfStreamException>(()=>broken.Run(3,Engine.Release,null,show,block));
            exe[0]^=1;Reject<InvalidDataException>(()=>run(3));exe[0]^=1;
            Check(!File.Exists(u.FileFor(meta)),"bad download staged");
            Check(run(3)==3 && progress==100 && u.Ready(meta),"verified download");
            File.WriteAllText(u.FileFor(meta),"tampered");Check(run(4)==2,"tamper rejection");
            Check(run(3)==3,"retry");
            Reject<IOException>(()=>u.Run(4,Engine.Release,null,show,path=>{throw new IOException("setup failed");}));
            Check(u.Ready(meta),"failed setup keeps installer");
            Check(u.Run(4,Engine.Release,null,show,path=>{
                launches++;
                Check(File.ReadAllBytes(path).SequenceEqual(exe),"setup contents");
                // Use the test assembly as both the waiting process and the installer,
                // to keep ISOLATED_TESTS write boundaries and suppress production dialogs.
                string token=@"Local\C5ML.Test."+Guid.NewGuid().ToString("N");
                string self=typeof(UpdateTests).Assembly.Location;
                Environment.SetEnvironmentVariable("C5ML_FIXTURE",token);
                Environment.SetEnvironmentVariable("C5ML_FIXTURE_DIR",other);
                Environment.SetEnvironmentVariable("C5ML_FIXTURE_DOCS",docs);
                Environment.SetEnvironmentVariable("C5ML_FIXTURE_BACKUP",backups);
                using(var exit=new EventWaitHandle(false,EventResetMode.AutoReset,token+"--fixture-wait"))
                using(var done=new EventWaitHandle(false,EventResetMode.AutoReset,token+"--update"))
                using(var child=Process.Start(new ProcessStartInfo(self,"--fixture-wait"){UseShellExecute=false,CreateNoWindow=true})){
                    try{
                        Worker.StartSetup(self,child.Id);
                        Check(!child.HasExited && Engine.Inspect(other,docs).Mode==Mode.Update,"write before exit");
                    }finally{exit.Set();}
                    Check(child.WaitForExit(5000) && done.WaitOne(15000),"setup after process exit");
                }
            })==4 && launches==1,"handoff");
            WorkshopTests.Verify(docs,infoPath);
            Console.WriteLine("PASS Workshop database: installer handoff, metadata and link preserved");
            byte[] updated=File.ReadAllBytes(setupPath);
            Check(updated.SequenceEqual(File.ReadAllBytes(selfPath)) && File.ReadAllText(infoPath)==
                info.Replace(Md5(oldSetup),Md5(updated)).Replace("0.0.0",Engine.Release),"refresh Workshop EXE and MD5");
            using(var locked=File.OpenRead(u.FileFor(meta))){
                u.Discard(meta);
                Check(File.Exists(u.FileFor(meta)),"locked cache retained");
            }
            Check(flat.Run(1,"",null,show,block)==1 && !Directory.Exists(Path.GetDirectoryName(u.FileFor(meta))) &&
                File.Exists(feed.Cache),"retry cleanup after old worker releases setup");
            // Keep the Workshop pair for the shared and final removal tests.
            Console.WriteLine("PASS Workshop installer refresh, ownership, MD5, rollback and cache cleanup");
        }
        Check(Engine.Inspect(other,docs).Healthy && Engine.Inspect(game,docs).Healthy,"both installations healthy");
        File.WriteAllText(receipt,fixture);
        using(var gate=new EventWaitHandle(false,EventResetMode.AutoReset,Environment.GetEnvironmentVariable("C5ML_FIXTURE")+"--fixture-progress"))
        using(var bar=new System.Windows.Forms.ProgressBar()){
            Worker.ShowProgress(bar,-1);
            Check(bar.Style==System.Windows.Forms.ProgressBarStyle.Marquee,"activity while preparing");
            int previous=0,count=0;
            string self=typeof(UpdateTests).Assembly.Location;
            Worker.WaitForSetup(new ProcessStartInfo(self,"--fixture-progress"){UseShellExecute=false,CreateNoWindow=true},p=>{
                Check(p>previous && p<=100,"ordered progress");
                previous=p;
                if(p==100){Worker.ShowProgress(bar,-1);return;}
                Worker.ShowProgress(bar,p);
                Check(bar.Style==System.Windows.Forms.ProgressBarStyle.Continuous && bar.Value==p,"install progress");
                if(p>=10)gate.Set();
                count++;
            });
            Check(previous==100 && count>10 && bar.Style==System.Windows.Forms.ProgressBarStyle.Marquee &&
                Engine.Inspect(other,docs).Healthy,"verified update after file progress");
            Worker.ShowProgress(bar,100);
            Check(bar.Value==100,"completed progress");
            Worker.WaitForSetup(new ProcessStartInfo(self,"--fixture-exit 0"){UseShellExecute=false,CreateNoWindow=true},
                p=>{throw new Exception("legacy setup emitted progress");});
            Reject<SetupFileError>(()=>Worker.WaitForSetup(new ProcessStartInfo(self,"--fixture-exit 1"){
                UseShellExecute=false,CreateNoWindow=true},p=>{}));
            Console.WriteLine("PASS slow setup, "+count+" intermediate values before exit, verification, silent and failed setup");
        }
        foreach(string name in new[]{"MainMenu.lua","MainMenu.xml","ExitConfirm.lua","GameMenu.lua","InstalledPanel.lua","StagingRoom.lua","InGame.lua","MPList.lua",Engine.CityStateScreen})
            File.Copy(target.Location(Engine.DLC+@"\UI\"+name),Path.Combine(output,"helper-tests",name),true);
        var removal=Engine.Inspect(other,docs);
        string backup=Engine.CreateBackup(removal,backups);
        Reject<TimeoutException>(()=>Worker.FinishRemoval(removal,backups,backup,()=>false));
        Check(Engine.Inspect(other,docs).Healthy,"removal timeout changed installation");
        string saved=Path.Combine(backup,Engine.DLC,"C5MLUpdate.exe");
        var original=File.ReadAllBytes(saved);
        File.WriteAllText(saved,"changed");
        Reject<InvalidOperationException>(()=>Worker.FinishRemoval(removal,backups,backup,()=>true));
        File.WriteAllBytes(saved,original);
        Reject<InvalidOperationException>(()=>Worker.FinishRemoval(removal,backups,backup,delegate{
            File.WriteAllText(saved,"changed");return true;
        }));
        File.WriteAllBytes(saved,original);
        int unsubscribed=0;
        Func<string,WorkshopSubscription.Result> unsubscribe=dir=>{
            unsubscribed++;
            return WorkshopSubscription.Result.Removed;
        };
        Worker.FinishRemoval(removal,backups,backup,delegate{
            Check(Engine.Inspect(other,docs).Healthy,"loader removed before exit");return true;
        },unsubscribe);
        Check(unsubscribed==0 && File.Exists(setupPath) && File.Exists(infoPath),"shared delivery and subscription retained");
        Check(!Directory.Exists(Path.Combine(other,Engine.DLC)) && Engine.Inspect(game,docs).Healthy,"shared loader removal");
        var last=Engine.Inspect(game,docs);
        string valid=File.ReadAllText(infoPath);
        File.WriteAllText(infoPath,valid.Replace("cee21563","11111111"));
        var foreign=Engine.Inspect(game,docs);
        Engine.PrepareRemoval(foreign);
        Check(!foreign.Before.ContainsKey(Engine.WorkshopExe) && !foreign.Before.ContainsKey(Engine.WorkshopManifest),
            "foreign delivery claimed");
        File.WriteAllText(infoPath,valid);
        Reject<IOException>(()=>Engine.Apply(last,Mode.Remove,backups,i=>{
            if(i==100)throw new IOException("injected removal rollback");
        },null,unsubscribe));
        Check(unsubscribed==0 && File.Exists(setupPath) && File.ReadAllText(infoPath)==valid,"restore delivery before commit");
        Environment.SetEnvironmentVariable("C5ML_FIXTURE_DIR",game);
        var priorBackups=Directory.GetDirectories(backups);
        using(var done=new EventWaitHandle(false,EventResetMode.AutoReset,Environment.GetEnvironmentVariable("C5ML_FIXTURE")+"--remove-copy"))
        using(var child=Process.Start(new ProcessStartInfo(setupPath,"--fixture-remove"){UseShellExecute=false,CreateNoWindow=true})){
            Check(child.WaitForExit(40000) && child.ExitCode==0,"self-removal parent");
            Check(done.WaitOne(12000),"self-removal child did not release installer");
        }
        string savedSetup=Directory.GetDirectories(backups).Except(priorBackups).Single();
        Check(File.Exists(Path.Combine(savedSetup,Engine.WorkshopExe)),"setup missing in rollback copy");
        var job=new Worker.Job{Op=6,Id=""};
        var removalReport=Worker.ApplyQueue(new[]{job},last,savedSetup,backups,Channel.Modules,null,(s,p)=>{},()=>{},null,null,dir=>{
            unsubscribed++;
            Check(dir==game && !File.Exists(setupPath) && !File.Exists(infoPath),"unsubscribe before commit");
            return WorkshopSubscription.Result.Removed;
        });
        Check(unsubscribed==1 && removalReport.Deleted.Count==1 && removalReport.Failed.Count==0 && removalReport.WorkshopWarnings.Count==0,
            "queued loader removal: "+removalReport.Text());
        Check(!Directory.Exists(Path.Combine(docs,Engine.Helper)) && Engine.Inspect(game,docs).Mode==Mode.Install,"last loader removal");
        Engine.Apply(Engine.Inspect(game,docs),Mode.Install,backups,null);
        File.Copy(selfPath,setupPath);
        File.WriteAllText(infoPath,valid);
        string userFile=Path.Combine(docs,Engine.Helper,"user.txt");
        File.WriteAllText(userFile,"keep");
        var standalone=Engine.Inspect(game,docs);
        Engine.Apply(standalone,Mode.Remove,backups,null,null,dir=>{throw new IOException("offline");});
        Check(standalone.Subscription==WorkshopSubscription.Result.Unknown && !File.Exists(setupPath) &&
            !File.Exists(infoPath) && File.ReadAllText(userFile)=="keep","offline standalone cleanup");
        Console.WriteLine("PASS loader removal, self handoff, Workshop delivery and subscription, shared copy, rollback, offline and unrelated files");
        Console.WriteLine("PASS signed catalog, 129 targets in one fetch, separate keys, missing entries, signed local release, offline snapshot, refresh, corruption, interruption, replay, staged setup, process exit, timeout");
    }
}
