using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.Cryptography;
partial class Workshop {
 const string Api="steam_api64.dll";
 const uint App=8930;
 const int Private=2;
 [DllImport(Api)]static extern byte SteamAPI_Init();
 [DllImport(Api)]static extern void SteamAPI_Shutdown();
 [DllImport(Api)]static extern IntPtr SteamClient();
 [DllImport(Api)]static extern int SteamAPI_GetHSteamPipe();
 [DllImport(Api)]static extern int SteamAPI_GetHSteamUser();
 [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamUtils(IntPtr client,int pipe,string ver);
 [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamRemoteStorage(IntPtr client,int user,int pipe,string ver);
 [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamUser(IntPtr client,int user,int pipe,string ver);
 [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamApps(IntPtr client,int user,int pipe,string ver);
 [DllImport(Api)]static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr obj);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUser_BLoggedOn(IntPtr obj);
 [DllImport(Api)]static extern byte SteamAPI_ISteamApps_BIsSubscribedApp(IntPtr obj,uint id);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_IsCloudEnabledForAccount(IntPtr r);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_IsCloudEnabledForApp(IntPtr r);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_GetQuota(IntPtr r,out ulong total,out ulong available);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_EnumerateUserPublishedFiles(IntPtr r,uint start);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUtils_IsAPICallCompleted(IntPtr utils,ulong h,out byte failed);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUtils_GetAPICallResult(IntPtr utils,ulong h,[Out]byte[] bytes,int size,int id,out byte failed);
 static IntPtr utils,storage;
 static void Check(bool good,string message){if(!good)throw new Exception(message);}
 static byte[] Call(ulong h,int id,int length,int offset=0) {
  Check(h!=0,"Steam call unavailable "+id);
  var started=DateTime.UtcNow;
  byte failed;
  while(SteamAPI_ISteamUtils_IsAPICallCompleted(utils,h,out failed)==0){
   Check((DateTime.UtcNow-started).TotalSeconds<100,"Steam timed out "+id);
   Thread.Sleep(100);
  }
  var bytes=new byte[length];
  Check(SteamAPI_ISteamUtils_GetAPICallResult(utils,h,bytes,length,id,out failed)!=0 && failed==0,"Steam API call failed "+id);
  int result=BitConverter.ToInt32(bytes,offset);
  Check(result==1,"Steam callback "+id+" result "+result);
  return bytes;
 }
 static void Init(){
  var c=SteamClient();int p=SteamAPI_GetHSteamPipe(),u=SteamAPI_GetHSteamUser();
  Check(c!=IntPtr.Zero && p!=0 && u!=0,"Steam client unavailable");
  utils=SteamAPI_ISteamClient_GetISteamUtils(c,p,"SteamUtils009");
  storage=SteamAPI_ISteamClient_GetISteamRemoteStorage(c,u,p,"STEAMREMOTESTORAGE_INTERFACE_VERSION014");
  var user=SteamAPI_ISteamClient_GetISteamUser(c,u,p,"SteamUser019");
  var apps=SteamAPI_ISteamClient_GetISteamApps(c,u,p,"STEAMAPPS_INTERFACE_VERSION008");
  Check(utils!=IntPtr.Zero && storage!=IntPtr.Zero && user!=IntPtr.Zero && apps!=IntPtr.Zero,"Interface unavailable");
  Check(SteamAPI_ISteamUtils_GetAppID(utils)==App && SteamAPI_ISteamUser_BLoggedOn(user)!=0 && SteamAPI_ISteamApps_BIsSubscribedApp(apps,App)!=0,"Check the Steam client, game license and online status");
  Console.WriteLine("Civ V 8930 online, license OK");
  Check(SteamAPI_ISteamRemoteStorage_IsCloudEnabledForAccount(storage)!=0,"Steam Cloud disabled on account");
  Check(SteamAPI_ISteamRemoteStorage_IsCloudEnabledForApp(storage)!=0,"Steam Cloud disabled for Civ V");
  ulong total,available;
  Check(SteamAPI_ISteamRemoteStorage_GetQuota(storage,out total,out available)!=0,"No Steam Cloud quota");
  Console.WriteLine("Civ V Steam Cloud available: {0}/{1}",available,total);
 }


 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_FileExists(IntPtr r,string file);
 [DllImport(Api)]static extern int SteamAPI_ISteamRemoteStorage_GetFileSize(IntPtr r,string file);
 [DllImport(Api)]static extern int SteamAPI_ISteamRemoteStorage_FileRead(IntPtr r,string file,[Out]byte[] bytes,int count);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_FileWrite(IntPtr r,string file,byte[] bytes,int count);

 [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_GetPublishedFileDetails(IntPtr r,ulong id,uint age);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_UGCDownload(IntPtr r,ulong file,uint priority);
 [DllImport(Api)]static extern int SteamAPI_ISteamRemoteStorage_UGCRead(IntPtr r,ulong file,[Out]byte[] bytes,int count,uint offset,int action);
 static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");}
 static string Text(byte[] b,int at,int max){return Encoding.UTF8.GetString(b,at,max).Split('\0')[0];}
 static byte[] Details(ulong id,string title) {
  byte[] d=Call(SteamAPI_ISteamRemoteStorage_GetPublishedFileDetails(storage,id,0),1318,9760);
  Check(BitConverter.ToUInt64(d,8)==id && BitConverter.ToUInt32(d,20)==App,"Item identity mismatch");
  Check(Text(d,24,129)==title && Text(d,9223,260)==title+".civ5mod","Unexpected item or filename");
  Check(BitConverter.ToInt32(d,8192)==Private && d[8196]==0,"Item is not private or restricted");
  Console.WriteLine("{0} {1} private. Content {2}, preview {3}, tags {4}",id,title,BitConverter.ToInt32(d,9484),BitConverter.ToInt32(d,9488),Text(d,8197,1025));
  return d;
 }
 static byte[] Download(byte[] d,bool preview){
  ulong file=BitConverter.ToUInt64(d,preview?8168:8160);
  byte[] info=Call(SteamAPI_ISteamRemoteStorage_UGCDownload(storage,file,0),1317,296);
  int count=BitConverter.ToInt32(info,20);
  Check(count==BitConverter.ToInt32(d,preview?9488:9484)&&count>0&&count<16777216,"Unexpected UGC size");
  byte[] bytes=new byte[count];
  Check(SteamAPI_ISteamRemoteStorage_UGCRead(storage,file,bytes,count,0,2)==count,"Download failed");
  return bytes;
 }
 static byte[][] Inspect(ulong id,string title){
  byte[] own=Call(SteamAPI_ISteamRemoteStorage_EnumerateUserPublishedFiles(storage,0),1312,416);
  bool found=false;
  for(int i=0;i<BitConverter.ToInt32(own,4);i++)if(BitConverter.ToUInt64(own,16+8*i)==id)found=true;
  Check(found,"Not an owned item");
  var d=Details(id,title);
  var file=Download(d,false);
  var cover=Download(d,true);
  string dir=Path.Combine("snapshots",id.ToString(),BitConverter.ToUInt32(d,8188).ToString());
  Directory.CreateDirectory(dir);
  File.WriteAllBytes(Path.Combine(dir,title+".civ5mod"),file);
  File.WriteAllBytes(Path.Combine(dir,"Cover.png"),cover);
  File.WriteAllText(Path.Combine(dir,"Description.txt"),Text(d,153,8000));
  File.WriteAllText(Path.Combine(dir,"Tags.txt"),Text(d,8197,1025));
  Console.WriteLine("SHA256 "+Hash(file)+" / "+Hash(cover));
  return new byte[][]{file,cover,d};
 }

 // Steam's original Workshop file API keeps the exact .civ5mod filename for Civ V.
 [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_CreatePublishedFileUpdateRequest(IntPtr r,ulong id);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFileFile(IntPtr r,ulong handle,string filename);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFilePreviewFile(IntPtr r,ulong handle,string filename);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFileDescription(IntPtr r,ulong handle,byte[] utf8);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFileSetChangeDescription(IntPtr r,ulong handle,byte[] utf8);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFileVisibility(IntPtr r,ulong handle,int visibility);
 [DllImport(Api)]static extern byte SteamAPI_ISteamRemoteStorage_UpdatePublishedFileTags(IntPtr r,ulong handle,ref TagArray tags);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_CommitPublishedFileUpdate(IntPtr r,ulong handle);
 [StructLayout(LayoutKind.Sequential)]struct TagArray {public IntPtr strings;public int count;}
 static readonly string[] Tags={"Interface","Multiplayer","Brave New World"};
 static void SetTags(ulong edit){
  var tags=new TagArray{strings=Marshal.AllocHGlobal(Tags.Length*IntPtr.Size),count=Tags.Length};
  var strings=new IntPtr[Tags.Length];
  try{
   for(int i=0;i<Tags.Length;i++){
    strings[i]=Marshal.StringToHGlobalAnsi(Tags[i]);
    Marshal.WriteIntPtr(tags.strings,i*IntPtr.Size,strings[i]);
   }
   Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFileTags(storage,edit,ref tags)!=0,"Tags rejected");
  }finally{
   foreach(var s in strings)if(s!=IntPtr.Zero)Marshal.FreeHGlobal(s);
   Marshal.FreeHGlobal(tags.strings);
  }
 }
 static string CloudHash(string name){
  int size=SteamAPI_ISteamRemoteStorage_GetFileSize(storage,name);
  Check(size>0 && size<16777216,"Unexpected Cloud file size");
  byte[] bytes=new byte[size];
  Check(SteamAPI_ISteamRemoteStorage_FileRead(storage,name,bytes,size)==size,"Cloud read failed");
  return Hash(bytes);
 }
 static void Stage(string name,byte[] data,string previous){
  if(SteamAPI_ISteamRemoteStorage_FileExists(storage,name)!=0){
   string existing=CloudHash(name);
   if(existing==Hash(data))return;
   Check(existing==previous,"Unrecognized Cloud file: "+name);
  }
  Check(SteamAPI_ISteamRemoteStorage_FileWrite(storage,name,data,data.Length)!=0,"Cloud write failed");
  Check(CloudHash(name)==Hash(data),"Cloud mismatch");
 }
 static byte[] Utf8(string text){return Encoding.UTF8.GetBytes(text+"\0");}
 static void Update(ulong id,string title,string dir,string expected,string previous,string previousCover,bool commit){
  var current=Inspect(id,title);
  string name=title+".civ5mod",preview="Civ5NetMods-"+id+".png";
  var file=File.ReadAllBytes(Path.Combine(dir,name));
  var cover=File.ReadAllBytes(Path.Combine(dir,"Cover.png"));
  string notes=File.ReadAllText(Path.Combine(dir,"Description.bbcode")).Trim();
  string version=File.ReadAllText(Path.Combine(dir,"Version.txt")).Trim();
  Check(Hash(file)==expected && file.Length<16777216 && file.Length>100,"Package hash or size mismatch");
  Check(cover.Length<1048576 && cover.Length>100 && BitConverter.ToUInt32(cover,0)==0x474e5089,"Bad cover");
  Check(Utf8(notes).Length<=8000 && notes.Contains("Civ5NetMods") && !notes.Contains("\0"),"Bad description");
  Check(Hash(current[0])==previous && Hash(current[1])==previousCover,"Unexpected remote package or cover");
  Console.WriteLine("Validated private update for {0} v{1}",title,version);
  if(!commit)return;
  Stage(name,file,previous);
  Stage(preview,cover,previousCover);
  ulong edit=SteamAPI_ISteamRemoteStorage_CreatePublishedFileUpdateRequest(storage,id);
  Check(edit!=0 && edit!=ulong.MaxValue,"Cannot start update");
  Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFileVisibility(storage,edit,Private)!=0,"Visibility rejected");
  Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFileFile(storage,edit,name)!=0,"File rejected");
  Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFilePreviewFile(storage,edit,preview)!=0,"Cover rejected");
  Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFileDescription(storage,edit,Utf8(notes))!=0,"Description rejected");
  Check(SteamAPI_ISteamRemoteStorage_UpdatePublishedFileSetChangeDescription(storage,edit,Utf8(title+" v"+version))!=0,"Notes rejected");
  SetTags(edit);
  byte[] result=Call(SteamAPI_ISteamRemoteStorage_CommitPublishedFileUpdate(storage,edit),1316,24);
  Check(BitConverter.ToUInt64(result,8)==id,"Wrong item");
  Console.WriteLine("Private update committed: {0}, agreement required: {1}",id,result[16]);
  Thread.Sleep(2500);
  var remote=Inspect(id,title);
  Check(Hash(remote[0])==Hash(file) && Hash(remote[1])==Hash(cover),"Recheck remote files with status");
  Check(Text(remote[2],153,8000).Replace("\r","").Trim()==notes.Replace("\r",""),"Recheck description with status");
  Console.WriteLine("PASS private files and description");
 }
 static int Main(string[] args){
  try{
   foreach(var name in new[]{"CivilizationV","CivilizationV_DX11","CivilizationV_Tablet"})
    Check(System.Diagnostics.Process.GetProcessesByName(name).Length==0,"Civ V is running");
   Check(SteamAPI_Init()!=0,"Steam initialization failed");
   try{
    Init();
    if(args.Length==1 && args[0]=="status"){
      Inspect(3858250019UL,"Net Mod Loader"); Inspect(3858250185UL,"Host Guard");
    }
    else if(args.Length==6 && (args[0]=="verify" || args[0]=="update-private")){
      ulong id=ulong.Parse(args[1]);
      Check(id==3858250019UL || id==3858250185UL,"Unknown item");
      Update(id,id==3858250019UL?"Net Mod Loader":"Host Guard",args[2],args[3],args[4],args[5],args[0]=="update-private");
    }
    else if(args.Length==3)Media(args[0],ulong.Parse(args[1]),args[2]);
    else throw new Exception("Invalid command");
    return 0;
   }finally{SteamAPI_Shutdown();}
  }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
}
