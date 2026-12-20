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
            using(var gate=EventWaitHandle.OpenExisting(token+args[0])){
                if(args[0]=="--fixture-wait")return gate.WaitOne(25000)?0:2;
                using(var game=Process.GetProcessById(Int32.Parse(args[1])))
                using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+args[2])){
                    Handoff.ApplyTo(game,ready,Environment.GetEnvironmentVariable("C5ML_FIXTURE_DIR"),
                        Environment.GetEnvironmentVariable("C5ML_FIXTURE_DOCS"),Environment.GetEnvironmentVariable("C5ML_FIXTURE_BACKUP"));
                }
                gate.Set();return 0;
            }
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    static void Reject<T>(Action f) where T:Exception {
        try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);
    }
    static string Md5(byte[] data){
        using(var md5=MD5.Create())return BitConverter.ToString(md5.ComputeHash(data)).Replace("-","");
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
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==1,"one request for all targets");
                int first=Worker.Header+4096;
                Check(view.ReadInt32(first)==2 && view.ReadInt32(first+Worker.Stride)==2 &&
                    view.ReadInt32(first+128*Worker.Stride)==9,"batch states");
                Check(Worker.CheckAll(view,feed,1,fixtureVersion,pin)==1 && hits==1,"shared batch cache");
                Check(Worker.CheckAll(view,feed,2,fixtureVersion,pin)==1 && hits==2 && view.ReadInt32(4144)==0,"manual refresh all");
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
            Check(run(1)==2 && hits==3,"expired cache");
            File.WriteAllText(feed.Cache,"bad cache");
            Check(run(1)==2 && hits==4,"repair cache");
            var good=catalog;
            catalog=(byte[])good.Clone();catalog[catalog.Length/2]^=1;
            Reject<InvalidDataException>(()=>run(2));
            Check(File.ReadAllBytes(feed.Cache).SequenceEqual(good) && run(1)==2 && hits==5,"invalid refresh preserved cache");
            catalog=good;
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
            File.Delete(setupPath);File.Delete(infoPath);
            Console.WriteLine("PASS Workshop installer refresh, ownership, MD5, rollback and cache cleanup");
        }
        Check(Engine.Inspect(other,docs).Healthy && Engine.Inspect(game,docs).Healthy,"both installations healthy");
        foreach(string name in new[]{"MainMenu.lua","MainMenu.xml","ExitConfirm.lua","GameMenu.lua","InstalledPanel.lua","StagingRoom.lua"})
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
        Worker.FinishRemoval(removal,backups,backup,delegate{
            Check(Engine.Inspect(other,docs).Healthy,"loader removed before exit");return true;
        });
        Check(!Directory.Exists(Path.Combine(other,Engine.DLC)) && Engine.Inspect(game,docs).Healthy,"shared loader removal");
        var last=Engine.Inspect(game,docs);
        Worker.FinishRemoval(last,backups,Engine.CreateBackup(last,backups),()=>true);
        Check(!Directory.Exists(Path.Combine(docs,Engine.Helper)) && Engine.Inspect(game,docs).Mode==Mode.Install,"last loader removal");
        Console.WriteLine("PASS loader removal after exit, timeout, backup verification, shared helper and last copy");
        Console.WriteLine("PASS signed catalog, 129 targets in one fetch, separate keys, missing entries, signed local release, daily cache, refresh, corruption, interruption, replay, staged setup, process exit, timeout");
    }
}
