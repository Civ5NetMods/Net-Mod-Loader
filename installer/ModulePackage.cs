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
    readonly string id,key,mods;
    readonly int current;
    readonly Dictionary<string,byte[]> files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    string folder;
    static void Require(bool ok){if(!ok)throw new InvalidDataException("Invalid or changed module package");}
    public ModulePackage(string id,int version,string key,string profile){
        Require(Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z") && version>=0);
        this.id=id;this.current=version;this.key=key;
        this.mods=Path.Combine(profile,"MODS");
    }
    // Older local packaging scripts passed a backup location as the fifth argument.
    public ModulePackage(string id,int version,string key,string profile,string backups)
        :this(id,version,key,profile){}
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
            var allowed=new HashSet<string>(Names(),StringComparer.Ordinal){Record,id+".modinfo"};
            Require(content.Keys.All(allowed.Contains));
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
        var package=new ModulePackage(id,1,publicKey,".");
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
        Require(!File.Exists(folder) && (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).All(ReplacementFile)));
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
    // ReplaceFile on Windows can leave the old file as <target>~RFxxxxxxxx.TMP.
    // Only recognize that exact suffix on this package's own top-level names.
    bool ReplacementFile(string path){
        var m=Regex.Match(Path.GetFileName(path),@"\A(.+)~RF[0-9a-fA-F]{8}\.TMP\z",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return m.Success && Names().Concat(new[]{Record,id+".modinfo"})
            .Contains(m.Groups[1].Value,StringComparer.OrdinalIgnoreCase) &&
            (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0;
    }
    void CheckPrevious(){
        var fresh=new ModulePackage(id,current,key,Path.GetDirectoryName(mods));
        fresh.Prepare(null);
        Require(folder==fresh.folder && files.Count==fresh.files.Count &&
            files.All(x=>fresh.files.ContainsKey(x.Key) && x.Value.SequenceEqual(fresh.files[x.Key])));
    }
    static void MoveExtra(string from,string to){
        Safe(from);Safe(to);
        if(Directory.Exists(from))Directory.Move(from,to);
        else File.Move(from,to);
    }
    // Never recursively delete a directory from MODS. If cleanup is blocked after
    // commit, keep the remaining files outside MODS instead of undoing a committed DB change.
    static void Cleanup(string directory,IEnumerable<string> names){
        try{
            Safe(directory);
            foreach(string name in names){
                string path=Path.Combine(directory,name);
                Safe(path);
                File.Delete(path);
            }
            if(!Directory.EnumerateFileSystemEntries(directory).Any())Directory.Delete(directory,false);
        }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    // Both live installs and the exit queue use the same directory transaction.
    // Staging alongside MODS keeps the renames on one volume, even with redirected Documents.
    public string Apply(Dictionary<string,byte[]> next,Action<int> progress){
        Require(folder!=null);
        if(Installing)PrepareInstall(next);
        else {
            CheckPrevious();
            if(next!=null){
                int version=BitConverter.ToInt32(next[Record],4);
                Require(version>current);
                VerifyFiles(next,version,true);
            }
        }
        string profile=Path.GetDirectoryName(mods),info=id+".modinfo";
        var workshop=Installing || next==null?null:WorkshopUpdate.Prepare(
            profile,Path.Combine(folder,info),info,files,next);
        string token=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(profile,".c5ml-"+token);
        string previous=Path.Combine(profile,"NetModLoader-"+id+"-"+token);
        Safe(stage);Safe(previous);
        Require(!Directory.Exists(stage) && !Directory.Exists(previous));
        var staged=new List<string>();
        var obsolete=new List<string>();
        var transferred=new Stack<string>();
        bool moved=false,published=false,created=false;
        try{
            if(next!=null){
                Directory.CreateDirectory(stage);
                created=true;
                foreach(var pair in next){
                    string path=Path.Combine(stage,pair.Key);
                    using(var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        staged.Add(pair.Key);
                        s.Write(pair.Value,0,pair.Value.Length);
                        s.Flush(true);
                    }
                    Require(Read(path,Limit).SequenceEqual(pair.Value));
                }
            }
            if(Installing){
                Directory.CreateDirectory(mods);
                PrepareInstall(next);
            }
            if(Directory.Exists(folder)){
                Safe(folder);
                Directory.Move(folder,previous);
                moved=true;
                Safe(previous);
                foreach(var pair in files)
                    Require(Read(Path.Combine(previous,pair.Key),Limit).SequenceEqual(pair.Value));
                foreach(string path in Directory.GetFileSystemEntries(previous)){
                    string name=Path.GetFileName(path);
                    if(files.ContainsKey(name) || ReplacementFile(path)){
                        Safe(path);
                        if((File.GetAttributes(path)&FileAttributes.ReadOnly)!=0)throw new IOException(path);
                        using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){}
                        obsolete.Add(name);
                    }else{
                        Require(!Installing);
                        // Preserve private additions in place on update, outside MODS on removal.
                        if(next==null)continue;
                        MoveExtra(path,Path.Combine(stage,name));
                        transferred.Push(name);
                    }
                }
            }else Require(Installing);
            if(next!=null){
                Directory.Move(stage,folder);
                published=true;
                foreach(var pair in next)
                    Require(Read(Path.Combine(folder,pair.Key),Limit).SequenceEqual(pair.Value));
            }else Require(!Directory.Exists(folder) && !File.Exists(folder));
            if(progress!=null){
                int count=next==null?files.Count:next.Count;
                for(int i=1;i<=count;i++)progress(i);
            }
            if(workshop!=null)workshop.Commit();
        }catch(Exception error){
            try{
                if(published)Directory.Move(folder,stage);
                foreach(string name in transferred)
                    MoveExtra(Path.Combine(stage,name),Path.Combine(previous,name));
                if(moved)Directory.Move(previous,folder);
            }catch(Exception rollback){
                throw new IOException("Incomplete rollback. "+previous+" "+stage,new AggregateException(error,rollback));
            }
            if(created)Cleanup(stage,staged);
            throw new IOException("Rolled back.",error);
        }
        if(moved)Cleanup(previous,obsolete);
        return moved && Directory.Exists(previous)?previous:null;
    }
}
