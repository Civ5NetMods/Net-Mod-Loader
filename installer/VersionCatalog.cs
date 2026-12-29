using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class ReleaseInfo {
    public string product {get;set;}
    public string version {get;set;}
    // Decimal strings preserve all bits across JavaScript and PowerShell.
    public string workshopId {get;set;}
    public ulong Publication(){
        if(workshopId==null)return VersionCatalog.Builtin(product);
        ulong id;
        if(product==VersionCatalog.Loader || !UInt64.TryParse(workshopId,out id) ||
           id==0 || id>Int64.MaxValue || id==VersionCatalog.LoaderPublication ||
           id.ToString(System.Globalization.CultureInfo.InvariantCulture)!=workshopId)
            throw new InvalidDataException("Invalid Workshop publication for "+product);
        return id;
    }
    public string releaseVersion {get;set;}
    public string DisplayVersion(){return releaseVersion??version;}
    public string sha256 {get;set;}
    public string iconSha256 {get;set;}
    internal SignedRecord signedRow;
    public const int IconSize=128+64*64*4;
    // Same single-level 64x64 BGRA texture as the native installed-module cache.
    public static bool IconFormat(byte[] dds){
        if(dds==null || dds.Length!=IconSize)return false;
        uint[] header={0x20534444,124,0x100f,64,64,256,0,0,0,0,0,0,0,0,0,0,0,0,0,
            32,0x41,0,32,0xff0000,0xff00,0xff,0xff000000,0x1000,0,0,0,0};
        for(int i=0;i<header.Length;i++)if(BitConverter.ToUInt32(dds,4*i)!=header[i])return false;
        return true;
    }
    public string notes {get;set;}
    public string notesRu {get;set;}
    public int size {get;set;}
    public static ReleaseInfo Verify(byte[] body,byte[] sig,string publicKey,string module=null){
        ModulePackage.VerifySignature(body,sig,publicKey);
        var x=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=3}.Deserialize<ReleaseInfo>(new UTF8Encoding(false,true).GetString(body));
        if(x==null || x.product!=(module??"NetModLoader"))throw new InvalidDataException();
        x.Publication();
        if(x.iconSha256!=null && (module==null || !Regex.IsMatch(x.iconSha256,@"\A[A-F0-9]{64}\z")))
            throw new InvalidDataException("Invalid icon digest");
        int number;
        if(module==null ? !Regex.IsMatch(x.version??"", @"\A(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}\z")
            : !Int32.TryParse(x.version,out number) || number<1 || number.ToString()!=x.version)throw new InvalidDataException();
        if(x.releaseVersion!=null && (module==null || !Regex.IsMatch(x.releaseVersion,@"\A(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}\z")))throw new InvalidDataException();
        if(!Regex.IsMatch(x.sha256??"",@"\A[A-F0-9]{64}\z") || x.size<=0 || x.size>16*1024*1024)throw new InvalidDataException();
        foreach(var note in new[]{x.notes,x.notesRu})
            if(String.IsNullOrWhiteSpace(note)||note.Length>600||note.Any(c=>Char.IsControl(c)||c=='['||c==']'))throw new InvalidDataException();
        return x;
    }
    public bool Valid(Stream file){
        if(file.Length!=size)return false;
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","")==sha256;
    }
}

// Sign exact UTF-8 bytes. No client-side JSON reserialization is needed.
public sealed class SignedRecord {
    public string body {get;set;}
    public string signature {get;set;}
    public string workshop {get;set;}
    public SignedRecord(){}
    public SignedRecord(byte[] data,byte[] sig){
        body=new UTF8Encoding(false,true).GetString(data);
        signature=Convert.ToBase64String(sig);
    }
    internal byte[] Bytes(){return new UTF8Encoding(false,true).GetBytes(body);}
    internal byte[] Signature(){return Convert.FromBase64String(signature);}
}

public static class VersionCatalog {
    public const int Limit=2*1024*1024;
    public const string Loader="NetModLoader";
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=5};}
    static void Require(bool ok){if(!ok)throw new InvalidDataException("Invalid versions.json");}

    public const ulong LoaderPublication=WorkshopUpdate.LoaderPublication;
    // The first published catalog predates workshopId. Keep this identity reserved.
    public static ulong Builtin(string product){return product=="HostGuard"?3858250185UL:0;}
    internal static ulong Publication(Dictionary<string,ReleaseInfo> entries,string product){
        ReleaseInfo x;
        return entries.TryGetValue(product,out x) && x.product==product?x.Publication():Builtin(product);
    }

    // Compact signed copy of the exact mappings for the x86 reader. Never parse
    // JSON in the game. A module record cannot authorize a different publication.
    public static byte[] WorkshopIndex(IEnumerable<ReleaseInfo> entries){
        var ids=new SortedDictionary<string,ulong>(StringComparer.Ordinal);
        ids.Add("HostGuard",Builtin("HostGuard"));
        foreach(var x in entries){
            ulong item=x.Publication();
            if(item==0)continue;
            Require(Regex.IsMatch(x.product??"",@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z") &&
                !String.Equals(x.product,Loader,StringComparison.OrdinalIgnoreCase));
            if(String.Equals(x.product,"HostGuard",StringComparison.OrdinalIgnoreCase))
                Require(x.product=="HostGuard" && item==Builtin(x.product));
            ids[x.product]=item;
        }
        Require(ids.Count<=129 && ids.Values.Distinct().Count()==ids.Count);
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)){
            w.Write(Encoding.ASCII.GetBytes("NMW1"));
            foreach(var pair in ids){
                w.Write(Encoding.ASCII.GetBytes(pair.Key.PadRight(32,'\0')));
                w.Write(pair.Value);
            }
            return stream.ToArray();
        }
    }
    static Dictionary<string,ReleaseInfo> Validate(SignedRecord[] rows,string updates,string modules){
        Require(rows!=null && rows.Length>=1 && rows.Length<=129 && updates!=modules);
        var entries=new Dictionary<string,ReleaseInfo>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<rows.Length;i++){
            var row=rows[i];
            Require(row!=null && row.body!=null && row.body.Length<=16384 && row.signature!=null);
            // The first row is always the installer. An entry cannot choose its own key.
            string id=null;
            if(i!=0){
                var data=Json().Deserialize<ReleaseInfo>(row.body);
                Require(data!=null && Regex.IsMatch(data.product??"",@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z"));
                id=data.product;
            }
            var info=ReleaseInfo.Verify(row.Bytes(),row.Signature(),i==0?updates:modules,id);
            info.signedRow=row;
            Require(!entries.ContainsKey(info.product));
            entries.Add(info.product,info);
        }
        return entries;
    }
    public static Dictionary<string,ReleaseInfo> Verify(byte[] file,string updates,string modules){
        byte[] index;
        return Verify(file,updates,modules,out index);
    }
    internal static Dictionary<string,ReleaseInfo> Verify(byte[] file,string updates,string modules,out byte[] index){
        index=null;
        try{
            Require(file!=null && file.Length>0 && file.Length<=Limit);
            var wrapper=Json().Deserialize<SignedRecord>(new UTF8Encoding(false,true).GetString(file));
            Require(wrapper!=null && wrapper.body!=null && wrapper.signature!=null);
            ModulePackage.VerifySignature(wrapper.Bytes(),wrapper.Signature(),updates,Limit);
            var entries=Validate(Json().Deserialize<SignedRecord[]>(wrapper.body),updates,modules);
            var expected=WorkshopIndex(entries.Values);
            if(wrapper.workshop!=null){
                index=Convert.FromBase64String(wrapper.workshop);
                Require(index.Length==expected.Length+64 && expected.SequenceEqual(index.Take(expected.Length)));
                ModulePackage.VerifySignature(expected,index.Skip(expected.Length).ToArray(),updates);
            }else Require(entries.Values.All(x=>x.workshopId==null));
            return entries;
        }catch(InvalidDataException){throw;}
        catch(Exception e){throw new InvalidDataException("Invalid versions.json",e);}
    }
    internal static byte[] Sign(SignedRecord[] rows,ECDsaCng key){
        var bytes=Encoding.UTF8.GetBytes(Json().Serialize(rows));
        var wrapper=new SignedRecord(bytes,key.SignData(bytes));
        var index=WorkshopIndex(rows.Select(r=>Json().Deserialize<ReleaseInfo>(r.body)));
        wrapper.workshop=Convert.ToBase64String(index.Concat(key.SignData(index)).ToArray());
        return Encoding.UTF8.GetBytes(Json().Serialize(wrapper));
    }
    // Release preparation replaces only the supplied products. All other signed
    // records are carried over verbatim, so their archives need not be present.
    public static byte[] Stage(string loader,string[] folders,byte[] previous,ECDsaCng key,string updates,string modules){
        var rows=new List<SignedRecord>();
        var entries=new Dictionary<string,ReleaseInfo>(StringComparer.OrdinalIgnoreCase);
        if(previous!=null){
            entries=Verify(previous,updates,modules);
            var wrapper=Json().Deserialize<SignedRecord>(Encoding.UTF8.GetString(previous));
            rows.AddRange(Json().Deserialize<SignedRecord[]>(wrapper.body));
        }
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasLoader=!String.IsNullOrEmpty(loader);
        if(!hasLoader && rows.Count==0)throw new InvalidDataException("Stage Net Mod Loader first.");
        if(hasLoader)folders=new[]{loader}.Concat(folders).ToArray();
        Require(folders.Length>0 && folders.Length<=129);
        for(int i=0;i<folders.Length;i++){
            bool setup=hasLoader && i==0;
            string prefix=Path.Combine(folders[i],setup?"update":"module");
            Require(new FileInfo(prefix+".json").Length<=16384 && new FileInfo(prefix+".sig").Length==64);
            var row=new SignedRecord(File.ReadAllBytes(prefix+".json"),File.ReadAllBytes(prefix+".sig"));
            string id=Json().Deserialize<ReleaseInfo>(row.body).product;
            Require(id!=null && seen.Add(id) && (setup?id==Loader:
                !String.Equals(id,Loader,StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(id,@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z")));
            var info=ReleaseInfo.Verify(row.Bytes(),row.Signature(),setup?updates:modules,setup?null:id);
            string path=Path.Combine(folders[i],setup?"NetModLoaderSetup.exe":id+".zip");
            using(var f=File.OpenRead(path))Require(info.Valid(f));
            ReleaseInfo old;
            if(entries.TryGetValue(id,out old)){
                if(old.Publication()!=0 && old.Publication()!=info.Publication())
                    throw new InvalidDataException("Workshop publication changed or missing for "+id);
                int order=setup?new Version(info.version).CompareTo(new Version(old.version)):
                    Int32.Parse(info.version).CompareTo(Int32.Parse(old.version));
                if(old.releaseVersion!=null && (info.releaseVersion==null ||
                    Math.Sign(new Version(info.releaseVersion).CompareTo(new Version(old.releaseVersion)))!=Math.Sign(order)))
                    throw new InvalidDataException("Release and package versions must advance together for "+id);
                if(old.product!=id || order<0 || (order==0 && (old.sha256!=info.sha256 || old.size!=info.size)))
                    throw new InvalidDataException("Conflicting version for "+id+" v"+info.version);
                int index=rows.FindIndex(r=>Json().Deserialize<ReleaseInfo>(r.body).product==id);
                rows[index]=row;
            }else rows.Add(row);
        }
        var result=Sign(rows.ToArray(),key);
        Verify(result,updates,modules);
        return result;
    }
}
