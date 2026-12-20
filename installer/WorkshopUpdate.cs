using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

// Only the updater opens an existing database. The test fixture can also create one.
internal sealed class CivSqlite : IDisposable {
    const string Lib="winsqlite3.dll";
    IntPtr db;
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CharSet=CharSet.Unicode,ExactSpelling=true),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_bind_text16(IntPtr stmt,int index,string value,int bytes,IntPtr destructor);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr sqlite3_column_text16(IntPtr stmt,int column);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int sqlite3_changes(IntPtr db);

    internal CivSqlite(string path
#if ISOLATED_TESTS
        ,bool create=false
#endif
    ){
        int flags=2; // SQLITE_OPEN_READWRITE
#if ISOLATED_TESTS
        if(!Path.GetFullPath(path).StartsWith(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests")+"\\",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Outside database fixture");
        if(create)flags|=4;
#endif
        try{
            Check(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,flags,IntPtr.Zero));
            Check(sqlite3_busy_timeout(db,1500));
            Run("PRAGMA trusted_schema=OFF");
        }catch{Dispose();throw;}
    }
    static void Check(int code){
        if(code!=0)throw new IOException("Civ5ModsDatabase.db (SQLite "+code+")");
    }
    // One prepared statement. No paths, manifest data or identifiers are interpolated.
    internal string Run(string sql,params string[] args){
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero));
        try{
            for(int i=0;i<args.Length;i++)
                Check(sqlite3_bind_text16(stmt,i+1,args[i],-1,new IntPtr(-1)));
            int rc=sqlite3_step(stmt);
            if(rc==100)return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0));
            if(rc!=101)Check(rc);
            return null;
        }finally{sqlite3_finalize(stmt);}
    }
    internal void Change(string sql,params string[] args){
        Run(sql,args);
        if(sqlite3_changes(db)!=1)throw new IOException("Civ5ModsDatabase.db: unexpected row count");
    }
    public void Dispose(){
        // Closing with no outstanding statements rolls back an uncommitted transaction.
        if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}
    }
}

// Civ V invalidates a Workshop association when a scanned .modinfo row is deleted.
// Keep that row and the existing association, updating only our flat package's metadata.
internal sealed class WorkshopUpdate {
    internal const ulong LoaderPublication=3858250019UL;
    readonly string path,database;
    readonly DateTime stamp;
    readonly Manifest before,after;
    sealed class Manifest {
        internal string Id,Version;
        internal readonly Dictionary<string,string> Hashes=new Dictionary<string,string>(StringComparer.Ordinal);
        internal readonly Dictionary<string,string> Properties=new Dictionary<string,string>();
        internal static Manifest Parse(byte[] xml,Func<string,byte[]> file){
            var doc=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(new MemoryStream(xml),new XmlReaderSettings{
                DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576}))doc.Load(reader);
            var root=doc.DocumentElement;
            Guid id;
            if(root==null || root.Name!="Mod" || !Guid.TryParse(root.GetAttribute("id"),out id) || id==Guid.Empty)return null;
            var m=new Manifest{Id=id.ToString("D"),Version=root.GetAttribute("version")};
            // Other package formats need Civ V's full scanner (actions, dependencies, imports, etc).
            if(m.Version!="1" || root.SelectSingleNode("*[not(self::Properties or self::Files) and *]")!=null)return null;
            foreach(XmlElement p in root.SelectNodes("Properties/*")){
                if(p.SelectSingleNode("*")!=null || m.Properties.ContainsKey(p.Name))return null;
                m.Properties.Add(p.Name,p.InnerText);
            }
            foreach(XmlElement f in root.SelectNodes("Files/*")){
                string name=f.InnerText;
                if(f.Name!="File" || f.GetAttribute("import")!="0" || name.Length==0 ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || m.Hashes.ContainsKey(name))return null;
                byte[] data=file(name);
                if(data==null)return null;
                string hash;
                using(var h=MD5.Create())hash=BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
                if(!String.Equals(hash,f.GetAttribute("md5"),StringComparison.OrdinalIgnoreCase))return null;
                m.Hashes.Add(name,hash);
            }
            return m.Hashes.Count==0?null:m;
        }
    }
    WorkshopUpdate(string path,string database,Manifest before,Manifest after){
        this.path=path;this.database=database;this.before=before;this.after=after;
        stamp=File.GetLastWriteTimeUtc(path);
    }
    internal static WorkshopUpdate Prepare(string profile,string path,string key,
        IDictionary<string,byte[]> oldFiles,IDictionary<string,byte[]> newFiles){
        byte[] oldXml,newXml;
        if(!oldFiles.TryGetValue(key,out oldXml) || !newFiles.TryGetValue(key,out newXml) ||
            oldXml==null || newXml==null || oldXml.SequenceEqual(newXml))return null;
        string database=Path.Combine(profile,@"cache\Civ5ModsDatabase.db");
        if(!File.Exists(database))return null;
        string prefix=key.Substring(0,key.Length-Path.GetFileName(key).Length);
        Func<IDictionary<string,byte[]>,string,byte[]> lookup=(files,name)=>{
            byte[] data;
            return files.TryGetValue(prefix+name,out data)?data:null;
        };
        Manifest before=Manifest.Parse(oldXml,n=>lookup(oldFiles,n));
        Manifest after=Manifest.Parse(newXml,n=>lookup(newFiles,n));
        if(before==null || after==null || before.Id!=after.Id || before.Version!=after.Version)return null;
        return new WorkshopUpdate(path,database,before,after);
    }
    static string High(DateTime time){return (time.ToFileTimeUtc()>>32).ToString(System.Globalization.CultureInfo.InvariantCulture);}
    static string Low(DateTime time){return unchecked((int)time.ToFileTimeUtc()).ToString(System.Globalization.CultureInfo.InvariantCulture);}
    internal void RestoreStamp(){File.SetLastWriteTimeUtc(path,stamp);}
    bool Matches(CivSqlite db){
        // No guessed publication IDs, new subscriptions, stale rows or pending Steam updates.
        if(db.Run(@"SELECT count(*) FROM Mods m
            JOIN SteamWorkshopMods w ON w.ModId=m.ModID AND w.Version=m.Version
            JOIN SteamWorkshopSubscribedFiles s ON s.PublishedFileId=w.PublishedFileId
            JOIN ModFiles f ON f.ModID=m.ModID AND f.Version=m.Version
            JOIN ScannedFiles a ON a.FileName=f.EvaluatedPath
            WHERE m.ModID=?1 AND m.Version=?2 AND m.Installed=1 AND s.State='Installed'
              AND f.Path=?3 AND a.FileName=?4 AND a.HighDateTime=?5 AND a.LowDateTime=?6",
            before.Id,before.Version,Path.GetFileName(path),path,High(stamp),Low(stamp))!="1")return false;
        if(db.Run("SELECT count(*) FROM ModFiles WHERE ModID=? AND Version=?",before.Id,before.Version)
            !=(before.Hashes.Count+1).ToString())return false;
        foreach(var f in before.Hashes){
            if(db.Run(@"SELECT 1 FROM ModFiles WHERE ModID=? AND Version=? AND Path=?
                AND EvaluatedPath=? AND md5=? COLLATE NOCASE AND Import=0",
                before.Id,before.Version,f.Key,Path.Combine(Path.GetDirectoryName(path),f.Key),f.Value)!="1")return false;
        }
        foreach(var p in before.Properties){
            if(db.Run("SELECT Value FROM ModProperties WHERE ModID=? AND Version=? AND Name=?",
                before.Id,before.Version,p.Key)!=p.Value)return false;
        }
        foreach(string name in after.Properties.Keys.Except(before.Properties.Keys)){
            if(db.Run("SELECT 1 FROM ModProperties WHERE ModID=? AND Version=? AND Name=?",
                before.Id,before.Version,name)!=null)return false;
        }
        return true;
    }
    void Apply(CivSqlite db){
        string id=before.Id,v=before.Version;
        foreach(string name in before.Hashes.Keys.Except(after.Hashes.Keys))
            db.Change("DELETE FROM ModFiles WHERE ModID=? AND Version=? AND Path=?",id,v,name);
        foreach(var f in after.Hashes){
            string hash;
            if(!before.Hashes.TryGetValue(f.Key,out hash))
                db.Change("INSERT INTO ModFiles(ModID,Version,Path,md5,EvaluatedPath,Import) VALUES(?,?,?,?,?,0)",
                    id,v,f.Key,f.Value,Path.Combine(Path.GetDirectoryName(path),f.Key));
            else if(hash!=f.Value)
                db.Change("UPDATE ModFiles SET md5=? WHERE ModID=? AND Version=? AND Path=?",f.Value,id,v,f.Key);
        }
        foreach(string name in before.Properties.Keys.Except(after.Properties.Keys))
            db.Change("DELETE FROM ModProperties WHERE ModID=? AND Version=? AND Name=?",id,v,name);
        foreach(var p in after.Properties){
            string previous;
            if(!before.Properties.TryGetValue(p.Key,out previous))
                db.Change("INSERT INTO ModProperties(ModID,Version,Name,Value) VALUES(?,?,?,?)",id,v,p.Key,p.Value);
            else if(previous!=p.Value)
                db.Change("UPDATE ModProperties SET Value=? WHERE ModID=? AND Version=? AND Name=?",p.Value,id,v,p.Key);
        }
        DateTime current=File.GetLastWriteTimeUtc(path);
        db.Change("UPDATE ScannedFiles SET HighDateTime=?,LowDateTime=? WHERE FileName=?",High(current),Low(current),path);
    }
    internal void Commit(){
        foreach(string suffix in new[]{"","-journal","-wal","-shm"}){
            for(string p=database+suffix;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
                try{if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException(p);}
                catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            }
        }
        try{
            using(var db=new CivSqlite(database)){
                db.Run("BEGIN");
                if(db.Run(@"SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN
                    ('Mods','ModFiles','ModProperties','ScannedFiles','SteamWorkshopMods','SteamWorkshopSubscribedFiles')")!="6")return;
                if(!Matches(db))return;
                Apply(db);
                db.Run("COMMIT");
            }
        }catch(DllNotFoundException){ /* Older Windows: leave scanning to Civ V. */ }
        catch(EntryPointNotFoundException){ /* No compatible system SQLite. */ }
    }
}
