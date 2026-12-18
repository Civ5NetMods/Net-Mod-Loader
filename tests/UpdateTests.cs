using System;
using System.IO;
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
    static void Put(string file,byte[] content){
        Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllBytes(file,content);
    }
    public static void Run(string root,string game,string other,string docs,string backups,string output){
        // Recreate a pre-setup copy and a managed 0.9.1 copy using v9 templates and a test DLL marker.
        var old=Engine.Build(game,true);
        old[Engine.DLC+"\\"+Engine.Lib]=Encoding.UTF8.GetBytes("mock v9 DLL");
        var original=Engine.Inspect(game,docs);
        var second=Engine.Inspect(other,docs);
        foreach(var x in old)Put(original.Location(x.Key),x.Value);
        var first=Engine.Inspect(game,docs);
        Check(first.Mode==Mode.Update && first.Version=="0.9.1","v9 without receipt");
        string action=first.Location(Engine.Helper+@"\Action.lua");
        var helper=File.ReadAllBytes(action);
        File.AppendAllText(action,"-- foreign");Reject<InvalidOperationException>(()=>Engine.Inspect(game,docs));
        File.WriteAllBytes(action,helper);
        string a=first.Location(Engine.DLC+"\\"+Engine.Lib);
        string b=second.Location(Engine.DLC+"\\"+Engine.Lib);
        foreach(var x in Engine.Build(other,true).Where(x=>x.Key.StartsWith(Engine.DLC)))Put(second.Location(x.Key),x.Value);
        Put(second.Location(Engine.DLC+"\\"+Engine.Receipt),Encoding.UTF8.GetBytes("C5ML-Setup/1\n0.9.1\n"));
        Put(b,File.ReadAllBytes(a));
        var prior=Engine.OldHelper(new[]{game,other});
        foreach(var x in prior)Put(first.Location(x.Key),x.Value);
        var plan=Engine.Inspect(other,docs);
        Check(plan.Mode==Mode.Update && plan.Remaining.Count==2,"shared v9 migration");
        Reject<TimeoutException>(()=>Handoff.Finish(plan,backups,()=>false));
        Check(File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b)),"timeout changed file");
        using(var key=new ECDsaCng(256)){
            key.HashAlgorithm=CngAlgorithm.Sha256;
            string pub=Convert.ToBase64String(key.Key.Export(CngKeyBlobFormat.EccPublicBlob));
            byte[] exe=File.ReadAllBytes(Path.Combine(output,Update.SetupName));
            var meta=new ReleaseInfo{product="Civ5ModLoader",version=Engine.Release,size=exe.Length,sha256=Engine.Sha(exe),notes="Test",notesRu="Тест"};
            byte[] json=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(meta));
            byte[] sig=key.SignData(json);
            int hits=0,progress=0,launches=0;
            string prefix="https://github.com/Test/Loader/releases/";
            Update.Get fetch=delegate(string url,int max,Action<int> onProgress){
                hits++;
                if(url==prefix+"latest/download/update.json")return json;
                if(url==prefix+"latest/download/update.sig")return sig;
                Check(url==prefix+"download/v"+Engine.Release+"/"+Update.SetupName && max==exe.Length,"asset URL");
                onProgress(100);return exe;
            };
            string cache=Path.Combine(root,"Cache");
            var u=new Update(cache,"Test/Loader",pub,"0.9.1",fetch);
            Action<ReleaseInfo> show=x=>Check(x.notesRu=="Тест","notes");
            Action<string> block=path=>{throw new Exception("unrequested launch");};
            Func<int,int> run=op=>u.Run(op,Engine.Release,i=>progress=i,show,block);
            Check(run(1)==2 && run(1)==2 && hits==2,"cache");
            Check(run(2)==2 && hits==4,"refresh");
            File.SetLastWriteTimeUtc(Path.Combine(cache,"last.bin"),DateTime.UtcNow.AddDays(-2));
            Check(run(1)==2 && hits==6,"expired cache");
            sig[0]^=1;Reject<InvalidDataException>(()=>run(2));sig[0]^=1;
            json[0]^=1;Reject<InvalidDataException>(()=>run(2));json[0]^=1;
            var flat=new Update(cache,"Test/Loader",pub,Engine.Release,fetch);
            var newer=new Update(cache,"Test/Loader",pub,"99999.0.0",fetch);
            Check(flat.Run(3,Engine.Release,null,show,block)==1 && newer.Run(4,Engine.Release,null,show,block)==1,"no downgrade");
            Check(u.Run(3,"9.9.9",null,show,block)==2 && !u.Ready(meta),"release changed");
            var broken=new Update(cache,"Test/Loader",pub,"0.9.1",delegate{throw new EndOfStreamException();});
            Reject<EndOfStreamException>(()=>broken.Run(3,Engine.Release,null,show,block));
            exe[0]^=1;Reject<InvalidDataException>(()=>run(3));exe[0]^=1;
            Check(!File.Exists(u.FileFor(meta)),"bad download staged");
            Check(run(3)==3 && progress==100 && u.Ready(meta),"verified download");
            File.WriteAllText(u.FileFor(meta),"tampered");Check(run(4)==2,"tamper rejection");
            Check(run(3)==3,"retry");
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
        }
        Check(Engine.Inspect(other,docs).Healthy && Engine.Inspect(game,docs).Mode==Mode.Update,"mixed versions");
        Check(!File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b)) && File.ReadAllText(action).Contains(a),"old copy preserved");
        var migrated=Engine.Inspect(game,docs);
        Engine.Apply(migrated,Mode.Update,backups,null);
        Check(Engine.Inspect(game,docs).Healthy && Engine.Inspect(other,docs).Healthy,"both healthy");
        foreach(string name in new[]{"MainMenu.lua","MainMenu.xml"})
            File.Copy(migrated.Location(Engine.DLC+@"\UI\"+name),Path.Combine(output,"helper-tests",name),true);
        Console.WriteLine("PASS signed local release, daily cache, refresh, corruption, interruption, replay, staged setup, process exit, timeout");
        Console.WriteLine("PASS original v9, 0.9.1, mixed copies, new DLL and helper, unknown script rejected");
    }
}
static partial class Engine {
    public static System.Collections.Generic.Dictionary<string,byte[]> OldHelper(string[] games){
        var bytes=HelperAction(games.Select(CatalogPath),true);
        return new System.Collections.Generic.Dictionary<string,byte[]>{{Helper+@"\Action.lua",bytes},{Helper+"\\"+Info,HelperManifest(bytes)}};
    }
}
