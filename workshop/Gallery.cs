using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// x64 Steamworks interface supplied by the Civ V launcher. Only metadata and
// extra preview images are managed here. Keep the legacy .civ5mod payload.
partial class Workshop {
 [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamUGC(IntPtr client,int user,int pipe,string ver);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest(IntPtr u,ref ulong id,uint n);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_SetReturnAdditionalPreviews(IntPtr u,ulong q,byte enabled);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_SetReturnChildren(IntPtr u,ulong q,byte enabled);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamUGC_SendQueryUGCRequest(IntPtr u,ulong q);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_ReleaseQueryUGCRequest(IntPtr u,ulong q);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_GetQueryUGCChildren(IntPtr u,ulong q,uint row,[Out]ulong[] ids,uint count);
 [DllImport(Api)]static extern uint SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews(IntPtr u,ulong q,uint row);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview(IntPtr u,ulong q,uint row,uint index,[Out]byte[] url,uint capacity,[Out]byte[] name,uint size,out int type);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamUGC_AddDependency(IntPtr u,ulong item,ulong dependency);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamUGC_StartItemUpdate(IntPtr u,uint app,ulong id);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_SetItemVisibility(IntPtr u,ulong edit,int visibility);
 [DllImport(Api)]static extern byte SteamAPI_ISteamUGC_AddItemPreviewFile(IntPtr u,ulong edit,byte[] filename,int type);
 [DllImport(Api)]static extern ulong SteamAPI_ISteamUGC_SubmitItemUpdate(IntPtr u,ulong edit,string label);

 static IntPtr Ugc(){
  var u=SteamAPI_ISteamClient_GetISteamUGC(SteamClient(),SteamAPI_GetHSteamUser(),SteamAPI_GetHSteamPipe(),"STEAMUGC_INTERFACE_VERSION010");
  Check(u!=IntPtr.Zero,"SteamUGC unavailable");
  return u;
 }
 const ulong LoaderId=3858250019UL, GuardId=3858250185UL;
 static string[] Gallery(ulong id,out bool linked){
  var u=Ugc();
  ulong q=SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest(u,ref id,1);
  Check(q!=ulong.MaxValue,"Query unavailable");
  try{
   Check(SteamAPI_ISteamUGC_SetReturnAdditionalPreviews(u,q,1)!=0 && SteamAPI_ISteamUGC_SetReturnChildren(u,q,1)!=0,"Query options rejected");
   var result=Call(SteamAPI_ISteamUGC_SendQueryUGCRequest(u,q),3401,24,8);
   Check(BitConverter.ToUInt64(result,0)==q && BitConverter.ToUInt32(result,12)==1,"No Workshop details");
   var children=new ulong[32];
   bool read=SteamAPI_ISteamUGC_GetQueryUGCChildren(u,q,0,children,(uint)children.Length)!=0;
   linked=read && Array.IndexOf(children,LoaderId)>=0;
   uint n=SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews(u,q,0);
   Check(n<100,"Unexpected preview count");
   var names=new string[n];
   for(uint i=0;i<n;i++){
    var url=new byte[4096];var name=new byte[1024];int kind;
    Check(SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview(u,q,0,i,url,(uint)url.Length,name,(uint)name.Length,out kind)!=0,"Cannot read preview");
    names[i]=Text(name,0,name.Length);
   }
   Console.WriteLine("{0}: requires loader={1}, extra previews={2} {3}",id,linked,n,String.Join(", ",names));
   return names;
  }finally{SteamAPI_ISteamUGC_ReleaseQueryUGCRequest(u,q);}
 }
 static void Media(string action,ulong id,string folder){
  Check(id==LoaderId || id==GuardId,"Unknown Workshop ID");
  string title=id==LoaderId?"Net Mod Loader":"Host Guard";
  var before=Inspect(id,title);
  bool linked;
  var names=Gallery(id,out linked);
  if(action=="gallery")return;
  var u=Ugc();
  if(action=="require-loader"){
   Check(id==GuardId,"Dependency only applies to Host Guard");
   if(linked)return;
   Inspect(LoaderId,"Net Mod Loader");
   var add=Call(SteamAPI_ISteamUGC_AddDependency(u,GuardId,LoaderId),3412,24);
   Check(BitConverter.ToUInt64(add,8)==id && BitConverter.ToUInt64(add,16)==LoaderId,"Unexpected dependency");
  }else if(action=="add-previews"){
   Check(names.Length==0,"Existing gallery preserved");
   var files=Directory.GetFiles(Path.GetFullPath(folder),"*.png");
   Array.Sort(files,StringComparer.Ordinal);
   Check(files.Length>0 && files.Length<=8,"Check gallery contents");
   ulong edit=SteamAPI_ISteamUGC_StartItemUpdate(u,App,id);
   Check(edit!=ulong.MaxValue && SteamAPI_ISteamUGC_SetItemVisibility(u,edit,Private)!=0,"Private update rejected");
   foreach(string file in files){
    var image=File.ReadAllBytes(file);
    Check(image.Length>100 && image.Length<1048576 && BitConverter.ToUInt32(image,0)==0x474e5089,"Invalid PNG");
    Check(SteamAPI_ISteamUGC_AddItemPreviewFile(u,edit,Utf8(file),0)!=0,"Preview rejected: "+file);
   }
   byte[] change=Call(SteamAPI_ISteamUGC_SubmitItemUpdate(u,edit,"Screenshots"),3404,16);
   Console.WriteLine("Gallery submitted. Agreement required: "+change[4]);
  }else throw new Exception("Invalid media operation");
  Thread.Sleep(3000);
  var now=Inspect(id,title);
  Check(Hash(now[0])==Hash(before[0]) && Hash(now[1])==Hash(before[1]),"Legacy content changed");
  names=Gallery(id,out linked);
  Check(action=="require-loader"?linked:names.Length==Directory.GetFiles(folder,"*.png").Length,"Recheck pending Workshop changes");
 }
}
