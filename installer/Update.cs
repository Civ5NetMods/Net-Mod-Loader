using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class ReleaseInfo {
    public string product {get;set;}
    public string version {get;set;}
    public string sha256 {get;set;}
    public string notes {get;set;}
    public string notesRu {get;set;}
    public int size {get;set;}
    public static ReleaseInfo Verify(byte[] body,byte[] sig,string publicKey){
        if(body.Length>16384 || sig.Length!=64)throw new InvalidDataException();
        using(var key=CngKey.Import(Convert.FromBase64String(publicKey),CngKeyBlobFormat.EccPublicBlob))
        using(var signer=new ECDsaCng(key)){
            signer.HashAlgorithm=CngAlgorithm.Sha256;
            if(key.KeySize!=256 || !signer.VerifyData(body,sig))throw new InvalidDataException();
        }
        var x=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=3}.Deserialize<ReleaseInfo>(new UTF8Encoding(false,true).GetString(body));
        if(x==null || x.product!="Civ5ModLoader" || !Regex.IsMatch(x.version??"", @"\A(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}\z")
          || !Regex.IsMatch(x.sha256??"",@"\A[A-F0-9]{64}\z") || x.size<=0 || x.size>16*1024*1024)throw new InvalidDataException();
        foreach(var note in new[]{x.notes,x.notesRu})
            if(String.IsNullOrWhiteSpace(note)||note.Length>600||note.Any(c=>Char.IsControl(c)||c=='['||c==']'))throw new InvalidDataException();
        return x;
    }
    public bool Valid(Stream file){
        if(file.Length!=size)return false;
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","")==sha256;
    }
}

sealed class Update {
    readonly string root,source,publicKey;
    readonly Version current;
    public const string SetupName="Civ5ModLoaderSetup.exe";
    public delegate byte[] Get(string url,int max,Action<int> progress);
    readonly Get get;
    public Update(string root,string repo,string key,string version,Get get){
        if(!Regex.IsMatch(repo,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z"))throw new InvalidDataException();
        this.root=root;source="https://github.com/"+repo+"/releases/";publicKey=key;current=new Version(version);
        this.get=get;Directory.CreateDirectory(root);
    }
    public static byte[] Fetch(string url,int max,Action<int> progress){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var clock=Stopwatch.StartNew();
        for(int hops=0;hops<6;hops++){
            var uri=new Uri(url);
            if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
               (uri.Host!="github.com" && !uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="Civ5ModLoader/"+Channel.Version;req.AllowAutoRedirect=false;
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
    static void Save(string dest,byte[] bytes){
        string temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
            if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    string Cache {get{return Path.Combine(root,"last.bin");}}
    public ReleaseInfo Check(bool refresh){
        var fi=new FileInfo(Cache);
        if(!refresh && fi.Exists && fi.Length>=65 && fi.Length<=16448){
            try{
                var age=DateTime.UtcNow-fi.LastWriteTimeUtc;
                if(age>=TimeSpan.Zero && age<TimeSpan.FromHours(24)){
                    var b=File.ReadAllBytes(Cache);
                    return ReleaseInfo.Verify(b.Skip(64).ToArray(),b.Take(64).ToArray(),publicKey);
                }
            }catch(Exception){ /* Revalidate corrupted cache from the server. */ }
        }
        byte[] body=get(source+"latest/download/update.json",16384,null);
        byte[] sig=get(source+"latest/download/update.sig",64,null);
        var x=ReleaseInfo.Verify(body,sig,publicKey);
        Save(Cache,sig.Concat(body).ToArray());
        return x;
    }
    public string FileFor(ReleaseInfo x){
        return Path.Combine(root,x.sha256,SetupName);
    }
    public bool Ready(ReleaseInfo x){
        if(!File.Exists(FileFor(x)))return false;
        using(var f=File.OpenRead(FileFor(x)))return x.Valid(f);
    }
    public int Run(int op,string expected,Action<int> progress,Action<ReleaseInfo> show,Action<string> launch){
        var x=Check(op==2);
        show(x);
        if(new Version(x.version)<=current)return 1;
        if(op>=3 && expected!=x.version)return 2;
        if(op==3 && !Ready(x)){
            byte[] data=get(source+"download/v"+x.version+"/"+SetupName,x.size,progress);
            using(var f=new MemoryStream(data))if(!x.Valid(f))throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(FileFor(x)));
            Save(FileFor(x),data);
        }
        if(!Ready(x))return 2;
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
    internal static void StartSetup(string path,int pid){
        string token=Guid.NewGuid().ToString("N");
        using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\C5ML.Setup."+token)){
            var start=new ProcessStartInfo(path,"--update "+pid+" "+token){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)};
            using(var setup=Process.Start(start)){
                for(int i=0;i<120;i++){
                    if(ready.WaitOne(250))return;
                    if(setup.HasExited)break;
                }
                throw new IOException("Setup did not acknowledge the handoff");
            }
        }
    }
    public static int Main(string[] args){
        try{
            if(args.Length!=2)return 5;
            int pid=Int32.Parse(args[0]), op=Int32.Parse(args[1]);
            if(op<1||op>4)return 5;
            using(var map=MemoryMappedFile.OpenExisting(@"Local\C5ML.Update."+pid))
            using(var view=map.CreateViewAccessor(0,4096)){
                if(String.IsNullOrEmpty(Channel.Repo))return 6;
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Civ5ModLoader","Updates",Channel.Repo);
                var u=new Update(dir,Channel.Repo,Channel.Public,Channel.Version,Update.Fetch);
                byte[] before=new byte[16];view.ReadArray(4,before,0,16);
                return u.Run(op,Encoding.ASCII.GetString(before).TrimEnd('\0'),n=>view.Write(0,n),x=>{
                    Put(view,4,x.version);Put(view,32,x.notes);Put(view,2048,x.notesRu);
                },path=>StartSetup(path,pid));
            }
        }catch(InvalidDataException){return 7;}catch(CryptographicException){return 7;}catch(Exception){return 5;}
    }
}
