using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Text.RegularExpressions;

// Keep remote files separate from installed textures. Only the worker touches the
// network. The game receives 32 digest bytes, never a path from catalog metadata.
sealed class OfferIcons {
    readonly string root,pin;
    readonly ReleaseFeed feed;
    internal OfferIcons(ReleaseFeed feed,string pin){
        this.feed=feed;this.pin=pin;
#if ISOLATED_TESTS
        root=Path.Combine(feed.Root,"TestIcons");
#else
        root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Civ5NetModIcons","Catalog");
#endif
    }
    internal string Texture(string hash){return Path.Combine(root,hash.ToLowerInvariant()+".dds");}
    string Reference(string id){return Path.Combine(root,"mod-"+id+".ref");}
    string Failure(string hash){return Path.Combine(root,hash+".retry");}
    static byte[] Read(string path,int limit){
        Engine.SafePath(path);
        var f=new FileInfo(path);
        if(!f.Exists || f.Length<=0 || f.Length>limit)return null;
        return File.ReadAllBytes(path);
    }
    static bool Valid(byte[] bytes,string digest){
        return ReleaseInfo.IconFormat(bytes) && Engine.Sha(bytes)==digest;
    }
    bool Cached(string digest){
        return Valid(Read(Texture(digest),ReleaseInfo.IconSize),digest);
    }
    // A previous icon is eligible only with its original signed module record.
    string Previous(string id){
        try{
            byte[] data=Read(Reference(id),16384+64);
            if(data==null || data.Length<=64)return null;
            return ReleaseInfo.Verify(data.Skip(64).ToArray(),data.Take(64).ToArray(),pin,id).iconSha256;
        }catch(Exception){return null;}
    }
    void Remember(ReleaseInfo item){
        if(item.signedRow==null)return;
        string path=Reference(item.product);
        byte[] bytes=item.signedRow.Signature().Concat(item.signedRow.Bytes()).ToArray();
        byte[] old=Read(path,16384+64);
        if(old==null || !old.SequenceEqual(bytes))Update.Save(path,bytes);
    }
    bool Retry(string hash){
        string path=Failure(hash);
        Engine.SafePath(path);
        return !File.Exists(path) || File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddMinutes(-10);
    }
    internal static void Put(MemoryMappedViewAccessor view,int offset,string hash){
        view.Write(offset+4140,(byte)0);
        if(hash==null)return;
        var digest=new byte[32];
        for(int i=0;i<32;i++)digest[i]=Convert.ToByte(hash.Substring(i*2,2),16);
        view.WriteArray(offset+4141,digest,0,32);
        view.Write(offset+4140,(byte)1);
    }
    // Called on the ordinary catalog pass. Never wait for HTTP here.
    internal string Resolve(ReleaseInfo item,out bool fetch){
        fetch=false;
        string hash=item.iconSha256;
        if(hash==null)return null;
        try{
            if(Cached(hash)){
                Remember(item);
                return hash;
            }
            fetch=Retry(hash);
            string old=Previous(item.product);
            if(old!=null && old!=hash && Cached(old))return old;
        }catch(Exception){ /* An inaccessible icon must not disable the mod. */ }
        return null;
    }
    internal bool Fetch(ReleaseInfo item){
        string hash=item.iconSha256;
        if(hash==null)return false;
        try{
            if(Cached(hash))return true;
            if(!Retry(hash))return false;
            Directory.CreateDirectory(root);
            string path=Texture(hash);
            Engine.SafePath(path);
            // Reuse a byte-identical installed icon after uninstalling a mod.
            byte[] bytes=Read(Path.Combine(Path.GetDirectoryName(root),Path.GetFileName(path)),ReleaseInfo.IconSize);
            if(!Valid(bytes,hash)){
                string repo=ModulePackage.Repository(feed.Repo,item.product);
                string url="https://raw.githubusercontent.com/"+repo+"/v"+item.DisplayVersion()+"/src/Icon.dds";
                bytes=feed.Get(url,ReleaseInfo.IconSize,null);
            }
            if(!Valid(bytes,hash))throw new InvalidDataException();
            Update.Save(path,bytes);
            if(!Cached(hash))throw new InvalidDataException();
            Remember(item);
            File.Delete(Failure(hash));
            return true;
        }catch(Exception){
            try{
                string marker=Failure(hash);
                Engine.SafePath(marker);
                Update.Save(marker,new byte[]{1});
            }catch(Exception){}
            return false;
        }
    }
    // Only prune files owned by this cache, never installed textures or a
    // previous verified image still needed as a fallback by another offer.
    internal void Prune(IEnumerable<ReleaseInfo> entries){
        try{
            Engine.SafePath(root);
            if(!Directory.Exists(root))return;
            var keep=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in entries){
                if(item.iconSha256==null)continue;
                keep.Add(Texture(item.iconSha256));
                keep.Add(Failure(item.iconSha256));
                keep.Add(Reference(item.product));
                string old=Previous(item.product);
                if(old!=null)keep.Add(Texture(old));
            }
            foreach(string path in Directory.GetFiles(root)){
                if(keep.Contains(path) || !Regex.IsMatch(Path.GetFileName(path),
                    @"\A(?:[a-f0-9]{64}\.dds|[A-F0-9]{64}\.retry|mod-[A-Za-z][A-Za-z0-9_]{0,30}\.ref)\z"))continue;
                Engine.SafePath(path);
                File.Delete(path);
            }
        }catch(Exception){}
    }
    internal int Download(MemoryMappedViewAccessor view){
        int count=view.ReadInt32(4140);
        if(count<1 || count>128)return 5;
        var digest=new byte[64];view.ReadArray(4152,digest,0,64);
        var catalog=feed.Pinned(Encoding.ASCII.GetString(digest));
        var work=new List<ReleaseInfo>();
        var seen=new HashSet<string>();
        for(int i=0;i<count;i++){
            var bytes=new byte[32];view.ReadArray(i*32,bytes,0,32);
            ReleaseInfo item;
            if(!catalog.TryGetValue(Encoding.ASCII.GetString(bytes).TrimEnd('\0'),out item) ||
               item.iconSha256==null || !seen.Add(item.iconSha256))continue;
            work.Add(item);
        }
        int changed=0;
        System.Threading.Tasks.Parallel.ForEach(work,
            new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=4},
            item=>{if(Fetch(item))Interlocked.Exchange(ref changed,1);});
        return changed==1?1:2;
    }
}
