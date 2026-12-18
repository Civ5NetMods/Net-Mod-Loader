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
    static Dictionary<string,byte[]> Package(ECDsaCng key,string id,int version){
        var files=new Dictionary<string,byte[]>();
        var body=new byte[308];
        Utf("CML1").CopyTo(body,0);BitConverter.GetBytes(version).CopyTo(body,4);
        body[8]=1;body[12]=15;Utf(id).CopyTo(body,20);Utf("Host Guard").CopyTo(body,52);
        int offset=148;
        foreach(string name in new[]{"Civ5"+id+".dll","C5ML"+id+"Session.lua","C5ML"+id+"Session.xml","C5ML"+id+"Lobby.lua","C5ML"+id+"Lobby.xml"}){
            files[name]=Utf(name+"/"+version);
            using(var h=SHA256.Create())h.ComputeHash(files[name]).CopyTo(body,offset);
            offset+=32;
        }
        files["C5ML.module"]=body.Concat(key.SignData(body)).ToArray();
        files[id+".modinfo"]=Utf("<Mod id=\"080499be-5da3-45a6-a2a8-6356128ba4d3\" version=\""+version+"\"/>");
        return files;
    }
    static byte[] Zip(Dictionary<string,byte[]> files){
        using(var b=new MemoryStream()){
            using(var archive=new ZipArchive(b,ZipArchiveMode.Create,true))
                foreach(var f in files)using(var s=archive.CreateEntry("Host Guard/"+f.Key).Open())s.Write(f.Value,0,f.Value.Length);
            return b.ToArray();
        }
    }
    static void Match(string dir,Dictionary<string,byte[]> files){
        foreach(var file in files)Check(File.ReadAllBytes(Path.Combine(dir,file.Key)).SequenceEqual(file.Value),file.Key);
    }
    public static void Run(string root){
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
            const string id="HostGuard";
            var before=Package(key,id,1);var after=Package(key,id,2);
            foreach(var pair in before)File.WriteAllBytes(Path.Combine(folder,pair.Key),pair.Value);
            File.WriteAllText(Path.Combine(folder,"local.txt"),"keep");
            var mod=new ModulePackage(id,1,pin,docs,backup);
            var repo=ModulePackage.Repository("Civ5NetMods/Net-Mod-Loader",id);
            Check(repo=="Civ5NetMods/Host-Guard","repo");
            var bytes=Zip(after);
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
            Reject(()=>mod.Unpack(new MemoryStream(Zip(Package(key,"OtherMod",2))),2));
            after["../out.txt"]=Utf("foreign");
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after.Remove("../out.txt");
            after["Civ5HostGuard.dll"][0]^=1;
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after["Civ5HostGuard.dll"][0]^=1;
            after["C5ML.module"][310]^=1;
            Reject(()=>mod.Unpack(new MemoryStream(Zip(after)),2));after["C5ML.module"][310]^=1;
            mod.Prepare(prepared);
            string dll=Path.Combine(folder,"Civ5HostGuard.dll");
            File.WriteAllText(dll,"changed");Reject(()=>mod.Apply(prepared,null));
            File.WriteAllBytes(dll,before["Civ5HostGuard.dll"]);
            Action<int> fail=i=>{if(i==3)throw new IOException("injected");};
            try{mod.Apply(prepared,fail);throw new Exception("no rollback");}catch(IOException){}
            Match(folder,before);Match(user,data);
            string saved=mod.Apply(prepared,null);
            Match(saved,before);Match(folder,after);Match(user,data);
            var removal=new ModulePackage(id,2,pin,docs,backup);
            removal.Prepare(null);
            try{removal.Apply(null,fail);throw new Exception("no delete rollback");}catch(IOException){}
            Match(folder,after);Match(user,data);
            Match(removal.Apply(null,null),after);Match(user,data);
            Check(Directory.GetFiles(folder).Length==1 && File.ReadAllText(Path.Combine(folder,"local.txt"))=="keep","foreign file removed");
            var sample=Package(key,"OtherMod",1);
            string second=Path.Combine(mods,"Another");
            Directory.CreateDirectory(second);
            foreach(var pair in sample)File.WriteAllBytes(Path.Combine(second,pair.Key),pair.Value);
            var secondMod=new ModulePackage("OtherMod",1,pin,docs,backup);
            secondMod.Prepare(null);secondMod.Apply(null,null);
            Check(!Directory.Exists(second),"empty folder left behind");
            Match(user,data);
        }
        Console.WriteLine("PASS signed module updates and removal, package checks, stale files, backup, rollback, bans, aliases, preferences");
    }
}
