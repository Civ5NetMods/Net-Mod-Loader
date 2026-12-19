using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Collections.Generic;
using System.Security.Cryptography;

static class WorkshopTests {
    static void Check(bool ok,string what){if(!ok)throw new Exception("Workshop: "+what);}
    static string Database(string profile){return Path.Combine(profile,@"cache\Civ5ModsDatabase.db");}
    static string Hash(byte[] bytes){
        using(var md5=MD5.Create())return BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-","");
    }
    static string High(string path){return (File.GetLastWriteTimeUtc(path).ToFileTimeUtc()>>32).ToString();}
    static string Low(string path){return unchecked((int)File.GetLastWriteTimeUtc(path).ToFileTimeUtc()).ToString();}
    internal static void Seed(string profile,string path){
        Directory.CreateDirectory(Path.GetDirectoryName(Database(profile)));
        var xml=new XmlDocument{XmlResolver=null};
        xml.Load(path);
        string id=xml.DocumentElement.GetAttribute("id");
        using(var db=new CivSqlite(Database(profile),true)){
            db.Run("CREATE TABLE Mods(ModID TEXT,Version TEXT,Installed BOOL,Enabled BOOL)");
            db.Run("CREATE TABLE ScannedFiles(FileName TEXT PRIMARY KEY,HighDateTime INTEGER,LowDateTime INTEGER)");
            db.Run("CREATE TABLE ModFiles(ModID TEXT,Version INTEGER,Path TEXT,md5 TEXT,EvaluatedPath TEXT,Import INTEGER,PRIMARY KEY(ModID,Version,Path))");
            db.Run("CREATE TABLE ModProperties(ModID TEXT,Version INTEGER,Name TEXT,Value TEXT,PRIMARY KEY(ModID,Version,Name))");
            db.Run("CREATE TABLE SteamWorkshopMods(PublishedFileId INTEGER,ModId TEXT,Version INTEGER)");
            db.Run("CREATE TABLE SteamWorkshopSubscribedFiles(PublishedFileId INTEGER PRIMARY KEY,State TEXT,LastUpdated INTEGER)");
            db.Run("CREATE TRIGGER OnDeleteScannedFile AFTER DELETE ON ScannedFiles BEGIN DELETE FROM Mods WHERE ModID IN (SELECT ModID FROM ModFiles WHERE EvaluatedPath=old.FileName); END");
            db.Run("CREATE TRIGGER OnDeleteMod AFTER DELETE ON Mods BEGIN DELETE FROM SteamWorkshopMods WHERE ModId=old.ModID AND Version=old.Version; END");
            db.Run("CREATE TRIGGER OnDeleteSteamWorkshopMod AFTER DELETE ON SteamWorkshopMods BEGIN UPDATE SteamWorkshopSubscribedFiles SET State='Invalid' WHERE PublishedFileId=old.PublishedFileId; END");
            db.Run("INSERT INTO Mods VALUES(?, '1',1,0)",id);
            db.Run("INSERT INTO SteamWorkshopMods VALUES(7777777777,?,1)",id);
            db.Run("INSERT INTO SteamWorkshopSubscribedFiles VALUES(7777777777,'Installed',111)");
            db.Run("INSERT INTO SteamWorkshopSubscribedFiles VALUES(8,'NeedsUpdate',222)");
            db.Run("INSERT INTO ModProperties VALUES('foreign',1,'Description','unrelated')");
            db.Run("INSERT INTO ScannedFiles VALUES(?,?,?)",path,High(path),Low(path));
            db.Run("INSERT INTO ModFiles VALUES(?,1,?,NULL,?,0)",id,Path.GetFileName(path),path);
            foreach(XmlElement f in xml.SelectNodes("Mod/Files/File"))
                db.Run("INSERT INTO ModFiles VALUES(?,1,?,?,?,0)",id,f.InnerText,f.GetAttribute("md5"),Path.Combine(Path.GetDirectoryName(path),f.InnerText));
            foreach(XmlElement p in xml.SelectNodes("Mod/Properties/*"))
                db.Run("INSERT INTO ModProperties VALUES(?,1,?,?)",id,p.Name,p.InnerText);
        }
    }
    internal static void Verify(string profile,string path){
        var xml=new XmlDocument{XmlResolver=null};
        xml.Load(path);
        string id=xml.DocumentElement.GetAttribute("id");
        using(var db=new CivSqlite(Database(profile))){
            Check(db.Run("SELECT count(*) FROM ScannedFiles WHERE FileName=? AND HighDateTime=? AND LowDateTime=?",path,High(path),Low(path))=="1","manifest stamp");
            Check(db.Run(@"SELECT count(*) FROM SteamWorkshopMods w JOIN SteamWorkshopSubscribedFiles s USING(PublishedFileId)
                JOIN Mods m ON m.ModID=w.ModId AND m.Version=w.Version WHERE w.ModId=? AND w.PublishedFileId=7777777777
                AND s.State='Installed' AND s.LastUpdated=111 AND m.Installed=1 AND m.Enabled=0",id)=="1","link preserved");
            foreach(XmlElement f in xml.SelectNodes("Mod/Files/File"))
                Check(db.Run("SELECT md5 FROM ModFiles WHERE ModID=? AND Path=?",id,f.InnerText)==
                    Hash(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path),f.InnerText))),"hash "+f.InnerText);
            foreach(XmlElement p in xml.SelectNodes("Mod/Properties/*"))
                Check(db.Run("SELECT Value FROM ModProperties WHERE ModID=? AND Name=?",id,p.Name)==p.InnerText,"property "+p.Name);
            Check(db.Run("SELECT State FROM SteamWorkshopSubscribedFiles WHERE PublishedFileId=8")=="NeedsUpdate" &&
                db.Run("SELECT Value FROM ModProperties WHERE ModID='foreign'")=="unrelated","unrelated rows");
            Check(db.Run("PRAGMA integrity_check")=="ok","database integrity");
        }
    }
    static void Manifest(Dictionary<string,byte[]> files,string id,string guid,int version){
        string key=id+".modinfo";
        string properties=version==1?"<ReleaseVersion>1.0.0</ReleaseVersion>":
            "<ReleaseVersion>1.0.1</ReleaseVersion><ModuleVersion>2</ModuleVersion>";
        string entries=String.Concat(files.Where(f=>f.Key!=key).Select(f=>
            "<File import=\"0\" md5=\""+Hash(f.Value)+"\">"+f.Key+"</File>"));
        files[key]=Encoding.UTF8.GetBytes("<Mod id=\""+guid+"\" version=\"1\"><Properties><Description>Профиль '"+
            version+"'</Description>"+properties+"</Properties><Files>"+entries+"</Files></Mod>");
    }
    internal static void Run(string root,ECDsaCng key,string pin){
        foreach(string scenario in new[]{"normal","add","remove","missing","unlinked","pending","wrongPath","property","error","locked"}){
            string id=scenario=="normal"?"HostGuard":"SampleMod";
            string guid=Guid.NewGuid().ToString();
            string profile=Path.Combine(root,"База ' "+scenario);
            string folder=Path.Combine(profile,@"MODS\Renamed ' module (v 1)");
            Directory.CreateDirectory(folder);
            var old=ModuleTests.Package(key,id,1);
            var next=ModuleTests.Package(key,id,2);
            if(scenario=="add" || scenario=="remove"){
                var subset=scenario=="add"?old:next;
                subset.Remove("C5ML"+id+"Lobby.lua");
                subset.Remove("C5ML"+id+"Lobby.xml");
                var record=subset["C5ML.module"].Take(308).ToArray();
                record[12]&=0xfb;
                Array.Clear(record,148+3*32,64);
                subset["C5ML.module"]=record.Concat(key.SignData(record)).ToArray();
            }
            Manifest(old,id,guid,1);Manifest(next,id,guid,2);
            foreach(var pair in old)File.WriteAllBytes(Path.Combine(folder,pair.Key),pair.Value);
            string info=Path.Combine(folder,id+".modinfo");
            File.SetLastWriteTimeUtc(info,DateTime.UtcNow.AddDays(-1));
            string original=High(info)+"/"+Low(info);
            var package=new ModulePackage(id,1,pin,profile,Path.Combine(profile,"backups"));
            package.Prepare(next);
            if(scenario=="missing"){
                package.Apply(next,null);
                Check(!File.Exists(Database(profile)),"database created");
                continue;
            }
            Seed(profile,info);
            using(var db=new CivSqlite(Database(profile))){
                if(scenario=="unlinked")db.Run("DELETE FROM SteamWorkshopMods");
                if(scenario=="pending")db.Run("UPDATE SteamWorkshopSubscribedFiles SET State='NeedsUpdate' WHERE PublishedFileId=7777777777");
                if(scenario=="wrongPath")db.Run("UPDATE ModFiles SET EvaluatedPath='foreign' WHERE Path='C5ML.module'");
                if(scenario=="property")db.Run("UPDATE ModProperties SET Value='changed' WHERE Name='Description' AND ModID<>'foreign'");
                if(scenario=="error")db.Run("CREATE TRIGGER FailLast BEFORE UPDATE ON ScannedFiles BEGIN SELECT RAISE(ABORT,'test'); END");
                if(scenario=="locked")db.Run("BEGIN EXCLUSIVE");
                if(scenario=="error" || scenario=="locked"){
                    try{package.Apply(next,null);throw new Exception("expected database rollback");}
                    catch(IOException e){Check(e.InnerException.Message.Contains("SQLite"),"unexpected failure "+e);}
                    if(scenario=="locked")db.Run("ROLLBACK");
                    foreach(var f in old)Check(File.ReadAllBytes(Path.Combine(folder,f.Key)).SequenceEqual(f.Value),"rollback "+f.Key);
                    Check(original==High(info)+"/"+Low(info),"restore time");
                    Verify(profile,info);
                    if(scenario=="error")db.Run("DROP TRIGGER FailLast");
                }
                package.Apply(next,null);
                if(scenario=="unlinked" || scenario=="pending" || scenario=="wrongPath" || scenario=="property"){
                    Check(db.Run("SELECT HighDateTime||'/'||LowDateTime FROM ScannedFiles")==original,"ineligible scan");
                    Check(db.Run("SELECT Value FROM ModProperties WHERE Name='ReleaseVersion'")=="1.0.0","ineligible metadata");
                    if(scenario=="unlinked")Check(db.Run("SELECT count(*) FROM SteamWorkshopMods")=="0","created link");
                }else{
                    Verify(profile,info);
                    Check(db.Run("SELECT count(*) FROM ModFiles WHERE ModID=?",guid)==next.Count.ToString(),"file set");
                }
            }
        }
        Console.WriteLine("PASS Workshop database: generic signed modules, renamed folders, non-ASCII, existing links, missing database, pending, mismatch, transaction and file rollback");
    }
}
