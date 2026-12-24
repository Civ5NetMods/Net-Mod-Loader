using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Xml;

// Never use a path supplied by Lua, update metadata, or a ZIP entry as a destination.
public sealed class ModulePackage {
    internal static void VerifySignature(byte[] body,byte[] sig,string publicKey,int limit=16384){
        if(body.Length>limit || sig.Length!=64)throw new InvalidDataException();
        using(var key=CngKey.Import(Convert.FromBase64String(publicKey),CngKeyBlobFormat.EccPublicBlob))
        using(var signer=new ECDsaCng(key)){
            signer.HashAlgorithm=CngAlgorithm.Sha256;
            if(key.KeySize!=256 || !signer.VerifyData(body,sig))throw new InvalidDataException();
        }
    }

    const string Record="C5ML.module";
    const int Limit=16*1024*1024;
    readonly string id,key,mods,backups;
    readonly int current;
    readonly Dictionary<string,byte[]> files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    string folder;
    static void Require(bool ok){if(!ok)throw new InvalidDataException("Invalid or changed module package");}
    public ModulePackage(string id,int version,string key,string profile,string backups){
        Require(Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z") && version>=0);
        this.id=id;this.current=version;this.key=key;
        this.mods=Path.Combine(profile,"MODS");this.backups=backups;
    }
    public static string Repository(string loaderRepo,string id){
        return loaderRepo.Split('/')[0]+"/"+Regex.Replace(id,@"(?<=[a-z0-9])(?=[A-Z])","-");
    }
    static void Safe(string path){
        if(!Regex.IsMatch(path,@"\A[A-Za-z]:\\"))throw new IOException("Local paths only");
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            try{Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0);}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static byte[] Read(string path,int limit){
        Safe(path);
        using(var s=File.OpenRead(path)){
            Require(s.Length>0 && s.Length<=limit);
            using(var reader=new BinaryReader(s))return reader.ReadBytes((int)s.Length);
        }
    }
    static string Field(byte[] record,int offset,int size){
        int end=Array.IndexOf(record,(byte)0,offset,size);
        Require(end>offset);
        return Encoding.ASCII.GetString(record,offset,end-offset);
    }
    string[] Names(){
        return new[]{"Civ5"+id+".dll","C5ML"+id+"Session.lua","C5ML"+id+"Session.xml",
            "C5ML"+id+"Lobby.lua","C5ML"+id+"Lobby.xml",
            "C5ML"+id+"InGame.lua","C5ML"+id+"InGame.xml"};
    }
    int VerifyRecord(byte[] record,int version){
        Require(record.Length==372 && BitConverter.ToInt32(record,0)==0x314c4d43 &&
            BitConverter.ToInt32(record,4)==version && Field(record,20,32)==id);
        VerifySignature(record.Take(308).ToArray(),record.Skip(308).ToArray(),key);
        int flags=BitConverter.ToInt32(record,12);
        Require(flags>=1 && flags<=63 && (flags&39)!=0 && ((flags&16)==0 || (flags&1)!=0));
        Require((flags&32)==0 || ((flags&2)==0 && ((flags&1)==0 || (flags&16)!=0)));
        return flags;
    }
    static Guid Identity(byte[] data,int version){
        var doc=new XmlDocument{XmlResolver=null};
        using(var r=XmlReader.Create(new MemoryStream(data),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576}))doc.Load(r);
        var root=doc.DocumentElement;
        Require(root!=null && root.Name=="Mod" && root.GetAttribute("version")=="1");
        // The signed record is authoritative. Original packages have no ModuleVersion property.
        var number=root.SelectSingleNode("Properties/ModuleVersion");
        if(number!=null)Require(number.InnerText==version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Guid guid=Guid.Parse(root.GetAttribute("id"));
        Require(guid!=Guid.Empty);
        return guid;
    }
    void VerifyFiles(Dictionary<string,byte[]> content,int version,bool incoming){
        byte[] record=content[Record];
        int flags=VerifyRecord(record,version);
        if(incoming){
            Require(BitConverter.ToInt32(record,8)==1);
            Require(Regex.IsMatch(Field(record,52,48),@"\A[A-Za-z0-9 ._-]{1,47}\z"));
            if(record[100]!=0)Require((flags&1)!=0 && Regex.IsMatch(Field(record,100,48),@"\A[A-Za-z][A-Za-z0-9_]{0,46}\z"));
        }
        var names=Names();
        for(int i=0;i<names.Length;i++){
            byte[] data;
            bool exists=content.TryGetValue(names[i],out data);
            Require(exists==((flags & (i==0?1:i<=2?2:i<=4?4:32))!=0));
            if(exists)using(var sha=SHA256.Create())
                Require(sha.ComputeHash(data).SequenceEqual(record.Skip(148+32*(i>=5?i-4:i)).Take(32)));
        }
        string info=id+".modinfo";
        if(content.ContainsKey(info))Identity(content[info],version);
    }
    // Staging uses the same verifier as the in-game updater, including v1.
    public static int ValidateArchive(string id,byte[] data,string publicKey){
        var package=new ModulePackage(id,1,publicKey,".",".");
        using(var stream=new MemoryStream(data)){
            var content=package.ReadArchive(stream);
            int version=BitConverter.ToInt32(content[Record],4);
            Require(version>0);
            package.VerifyFiles(content,version,true);
            return version;
        }
    }
    public Dictionary<string,byte[]> Unpack(Stream zip,int version){
        Require(version>current);
        var result=ReadArchive(zip);
        VerifyFiles(result,version,true);
        return result;
    }
    const string WorkshopSuffix=" (v 1)";
    Dictionary<string,byte[]> ReadArchive(Stream zip){
        var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var allowed=new HashSet<string>(Names()){Record,id+".modinfo"};
        string prefix=null;
        using(var a=new ZipArchive(zip,ZipArchiveMode.Read,true)){
            Require(a.Entries.Count>=2 && a.Entries.Count<=allowed.Count);
            foreach(var entry in a.Entries){
                string[] parts=entry.FullName.Split('/');
                Require(parts.Length==2 && Regex.IsMatch(parts[0],@"\A[A-Za-z0-9][A-Za-z0-9 ._-]{0,79}(?: \(v 1\))?\z"));
                if(prefix==null)prefix=parts[0];
                Require(prefix==parts[0] && allowed.Remove(parts[1]));
                int max=parts[1]==Record?372:parts[1]==id+".modinfo"?1048576:Limit;
                Require(entry.Length>0 && entry.Length<=max);
                using(var stream=entry.Open())using(var reader=new BinaryReader(stream)){
                    var bytes=reader.ReadBytes((int)entry.Length);
                    Require(bytes.Length==entry.Length && stream.ReadByte()==-1);
                    result.Add(parts[1],bytes);
                }
            }
        }
        Require(result.ContainsKey(Record) && result[Record].Length==372);
        return result;
    }
    // Locate the exact signed catalog entry, including installations in renamed folders.
    void Locate(){
        Safe(mods);
        foreach(var dir in Directory.GetDirectories(mods)){
            if(Path.GetFileName(dir).StartsWith(".") || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
            string file=Path.Combine(dir,Record);
            if(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || new FileInfo(file).Length!=372)continue;
            byte[] record=Read(file,372);
            if(BitConverter.ToInt32(record,4)!=current || Encoding.ASCII.GetString(record,20,id.Length+1)!=id+"\0")continue;
            VerifyRecord(record,current);
            Require(folder==null);
            folder=dir;
            files.Add(Record,record);
        }
        Require(folder!=null);
        foreach(string name in Names().Concat(new[]{id+".modinfo"})){
            string path=Path.Combine(folder,name);
            if(File.Exists(path))files.Add(name,Read(path,name==id+".modinfo"?1048576:Limit));
        }
        VerifyFiles(files,current,false);
    }
    public bool Installing {get{return current==0;}}
    void PrepareInstall(Dictionary<string,byte[]> next){
        Require(next!=null && next.ContainsKey(Record));
        int version=BitConverter.ToInt32(next[Record],4);
        Require(version>0);
        VerifyFiles(next,version,true);
        // Keep the Workshop directory stable across signed module revisions.
        string name=Field(next[Record],52,48);
        Require(Regex.IsMatch(name,@"\A[A-Za-z0-9]"));
        Require(!Regex.IsMatch(name,@"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z",RegexOptions.IgnoreCase));
        folder=Path.Combine(mods,name+WorkshopSuffix);
        Safe(folder);
        Require(!File.Exists(folder) && (!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any()));
        if(!Directory.Exists(mods))return;
        foreach(var dir in Directory.GetDirectories(mods)){
            if(Path.GetFileName(dir).StartsWith(".") || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
            string file=Path.Combine(dir,Record);
            if(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || new FileInfo(file).Length!=372)continue;
            byte[] record=Read(file,372);
            Require(!String.Equals(Encoding.ASCII.GetString(record,20,id.Length+1),id+"\0",StringComparison.OrdinalIgnoreCase));
        }
    }
    public void Prepare(Dictionary<string,byte[]> next){
        if(Installing){PrepareInstall(next);return;}
        Locate();
        if(next==null)return;
        string info=id+".modinfo";
        Require(files.ContainsKey(info)==next.ContainsKey(info));
        if(files.ContainsKey(info))Require(Identity(files[info],current)==Identity(next[info],BitConverter.ToInt32(next[Record],4)));
    }
    static void Write(string path,byte[] data,byte[] expected){
        Safe(path);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            if(data!=null)using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                stream.Write(data,0,data.Length);stream.Flush(true);
            }
            if(expected==null)Require(!File.Exists(path) && !Directory.Exists(path));
            else Require(Read(path,Limit).SequenceEqual(expected));
            if(data==null)File.Delete(path);
            else if(expected==null)File.Move(tmp,path);
            else File.Replace(tmp,path,null);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    // Keep staging outside MODS so Civ V never discovers a partial .modinfo or DLL.
    internal void PublishNew(Dictionary<string,byte[]> next){
        Require(Installing && folder!=null);
        string stage=Path.Combine(Path.GetDirectoryName(mods),".c5ml-"+Guid.NewGuid().ToString("N"));
        Safe(stage);
        Require(!Directory.Exists(stage));
        Directory.CreateDirectory(stage);
        var created=new List<string>();
        bool published=false;
        try{
            PrepareInstall(next);
            foreach(var pair in next){
                string path=Path.Combine(stage,pair.Key);
                Write(path,pair.Value,null);
                created.Add(path);
                Require(Read(path,Limit).SequenceEqual(pair.Value));
            }
            PrepareInstall(next);
            Directory.CreateDirectory(mods);
            if(Directory.Exists(folder))Directory.Delete(folder,false);
            Directory.Move(stage,folder);
            published=true;
        }finally{
            if(!published){
                foreach(string path in created)File.Delete(path);
                Directory.Delete(stage,false);
            }
        }
    }
    public string Apply(Dictionary<string,byte[]> next,Action<int> progress){
        Require(folder!=null);
        var fresh=new ModulePackage(id,current,key,Path.GetDirectoryName(mods),backups);
        fresh.Prepare(next);
        Require(folder==fresh.folder && files.Count==fresh.files.Count &&
            files.All(x=>fresh.files.ContainsKey(x.Key) && x.Value.SequenceEqual(fresh.files[x.Key])));
        var target=next??new Dictionary<string,byte[]>();
        bool created=Installing && !Directory.Exists(folder);
        string backup=null;
        if(Installing){
            Directory.CreateDirectory(folder);
            Safe(folder);
            Require(!Directory.EnumerateFileSystemEntries(folder).Any());
        }else{
            backup=Path.Combine(backups,Guid.NewGuid().ToString("N"),Path.GetFileName(folder));
            Safe(backup);Directory.CreateDirectory(backup);
        }
        foreach(var pair in files){
            string dest=Path.Combine(backup,pair.Key);
            Write(dest,pair.Value,null);
            Require(Read(dest,Limit).SequenceEqual(pair.Value));
        }
        string info=id+".modinfo";
        var workshop=Installing || next==null?null:WorkshopUpdate.Prepare(
            Path.GetDirectoryName(mods),Path.Combine(folder,info),info,files,target);
        var changed=new Stack<string>();
        var names=files.Keys.Union(target.Keys).OrderBy(n=>n==Record?1:0).ToArray();
        try{
            foreach(string name in names){
                byte[] before,after;
                files.TryGetValue(name,out before);target.TryGetValue(name,out after);
                if(before!=null && after!=null && before.SequenceEqual(after))continue;
                Write(Path.Combine(folder,name),after,before);
                changed.Push(name);
                if(progress!=null)progress(changed.Count);
            }
            foreach(string name in names){
                string path=Path.Combine(folder,name);
                Require(target.ContainsKey(name)?Read(path,Limit).SequenceEqual(target[name]):!File.Exists(path));
            }
            if(workshop!=null)workshop.Commit();
            if(next==null && !Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);
            return backup;
        }catch(Exception error){
            bool restored=true;
            foreach(string name in changed){
                byte[] before,after;
                files.TryGetValue(name,out before);target.TryGetValue(name,out after);
                try{
                    Write(Path.Combine(folder,name),before,after);
                    if(workshop!=null && name==info)workshop.RestoreStamp();
                }catch{restored=false;}
            }
            if(created)try{Directory.Delete(folder,false);}catch(IOException){restored=false;}
            throw new IOException((restored?"Rolled back. ":"Incomplete rollback. ")+backup,error);
        }
    }
}
