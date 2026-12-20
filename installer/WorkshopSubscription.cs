using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Only after a committed installation with consent or a committed removal.
// A Civ V ModID can lose its Workshop link. Never accept a publication ID
// from a mod, a save file, Lua, or the worker command line.
internal static class WorkshopSubscription {
    internal enum Result { Unmanaged=0, Absent=1, Removed=2, Unknown=3, Present=4, Added=5 }
    internal static Result Change(ulong publication,Func<ulong,bool> subscribed,Action<ulong> send,Action<int> pause,bool install=false){
        if(publication==0 || publication==WorkshopUpdate.LoaderPublication)return Result.Unmanaged;
        return ChangeCore(publication,subscribed,send,pause,install);
    }
    internal static Result RemoveLoader(Func<ulong,bool> subscribed,Action<ulong> send,Action<int> pause){
        return ChangeCore(WorkshopUpdate.LoaderPublication,subscribed,send,pause,false);
    }
    static Result ChangeCore(ulong item,Func<ulong,bool> subscribed,Action<ulong> send,Action<int> pause,bool install){
        try{
            if(subscribed(item)==install)return install?Result.Present:Result.Absent;
            // Steam may have committed the change even if the reply was lost.
            // Send once. Only the read-only subscription check may be repeated.
            try{send(item);}
            catch(IOException){}
            catch(TimeoutException){}
            foreach(int delay in new[]{0,250,500,1000,1500}){
                if(delay!=0)pause(delay);
                try{if(subscribed(item)==install)return install?Result.Added:Result.Removed;}
                catch(IOException){}
            }
            return Result.Unknown;
        }catch(Exception){return Result.Unknown;}
    }

    // Steamworks RemoteStorage v014 as shipped with Civ V LaunchPad on Windows.
    // 50 uint64 IDs followed by 50 timestamps. An incomplete list is not "absent".
    internal static bool Contains(ulong id,Func<uint,byte[]> page){
        int total=-1,start=0;
        for(;;){
            var data=page((uint)start);
            if(data==null || data.Length!=616 || BitConverter.ToInt32(data,0)!=1)throw new InvalidDataException();
            int n=BitConverter.ToInt32(data,4),count=BitConverter.ToInt32(data,8);
            if(count<0 || count>100000 || (total>=0 && count!=total) || n<0 || n>50 ||
                start+n>count || (n==0 && start<count))throw new InvalidDataException();
            total=count;
            for(int i=0;i<n;i++)if(BitConverter.ToUInt64(data,16+8*i)==id)return true;
            start+=n;
            if(start==total)return false;
        }
    }

    const string Api="steam_api64.dll";
    const string Digest="B8246E1A629B945FE526B24C3E4F002C4F6EB86AA1B5ED9744399F22A0D2CA9F";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr GetModuleHandleW(string name);
    [DllImport(Api)]static extern byte SteamAPI_Init();
    [DllImport(Api)]static extern void SteamAPI_Shutdown();
    [DllImport(Api)]static extern IntPtr SteamClient();
    [DllImport(Api)]static extern int SteamAPI_GetHSteamPipe();
    [DllImport(Api)]static extern int SteamAPI_GetHSteamUser();
    [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamUtils(IntPtr c,int p,string v);
    [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamRemoteStorage(IntPtr c,int u,int p,string v);
    [DllImport(Api)]static extern IntPtr SteamAPI_ISteamClient_GetISteamUser(IntPtr c,int u,int p,string v);
    [DllImport(Api)]static extern byte SteamAPI_ISteamUser_BLoggedOn(IntPtr user);
    [DllImport(Api)]static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr obj);
    [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_EnumerateUserSubscribedFiles(IntPtr r,uint start);
    [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_SubscribePublishedFile(IntPtr r,ulong id);
    [DllImport(Api)]static extern ulong SteamAPI_ISteamRemoteStorage_UnsubscribePublishedFile(IntPtr r,ulong id);
    [DllImport(Api)]static extern byte SteamAPI_ISteamUtils_IsAPICallCompleted(IntPtr utils,ulong h,out byte failed);
    [DllImport(Api)]static extern byte SteamAPI_ISteamUtils_GetAPICallResult(IntPtr utils,ulong h,[Out]byte[] bytes,int size,int id,out byte failed);

    static byte[] Wait(IntPtr utils,ulong handle,int callback,int size,Stopwatch timer,int limit=9000){
        if(handle==0)throw new IOException();
        byte failed;
        while(SteamAPI_ISteamUtils_IsAPICallCompleted(utils,handle,out failed)==0){
            if(timer.ElapsedMilliseconds>=limit)throw new TimeoutException();
            Thread.Sleep(50);
        }
        var result=new byte[size];
        if(failed!=0 || SteamAPI_ISteamUtils_GetAPICallResult(utils,handle,result,size,callback,out failed)==0 ||
           failed!=0 || BitConverter.ToInt32(result,0)!=1)throw new IOException();
        return result;
    }

    internal static Result AfterRemoval(string game,Func<ulong> resolve){
        try{return Sync(game,resolve(),false);}
        catch(Exception){return Result.Unknown;}
    }
    internal static Result AfterInstall(string game,ulong publication){return Sync(game,publication,true);}
    internal static Result AfterLoaderRemoval(string game){
        // A standalone setup launched from Explorer does not inherit Civ V's AppID.
        string previous=Environment.GetEnvironmentVariable("SteamAppId");
        try{
            if(String.IsNullOrEmpty(previous))Environment.SetEnvironmentVariable("SteamAppId","8930");
            return Sync(game,WorkshopUpdate.LoaderPublication,false,true);
        }finally{
            if(String.IsNullOrEmpty(previous))Environment.SetEnvironmentVariable("SteamAppId",previous);
        }
    }
    static Result Sync(string game,ulong publication,bool install,bool loader=false){
        if(publication==0 || (publication==WorkshopUpdate.LoaderPublication)!=loader || (loader && install))return Result.Unmanaged;
        try{
            if(IntPtr.Size!=8)return Result.Unknown;
            string path=Path.Combine(game,"LaunchPad",Api);
            Engine.SafePath(path);
            // Keep the verified image loaded for this short-lived worker.
            using(var file=File.OpenRead(path)){
                if(file.Length>4194304 || Engine.Sha(File.ReadAllBytes(path))!=Digest)return Result.Unknown;
                var lib=LoadLibraryExW(path,IntPtr.Zero,0x800);
                if(lib==IntPtr.Zero || GetModuleHandleW(Api)!=lib)return Result.Unknown;
            }
            if(SteamAPI_Init()==0)return Result.Unknown;
            try{
                IntPtr c=SteamClient();int p=SteamAPI_GetHSteamPipe(),u=SteamAPI_GetHSteamUser();
                if(c==IntPtr.Zero || u==0 || p==0)return Result.Unknown;
                var utils=SteamAPI_ISteamClient_GetISteamUtils(c,p,"SteamUtils009");
                if(utils==IntPtr.Zero || SteamAPI_ISteamUtils_GetAppID(utils)!=8930)return Result.Unknown;
                var user=SteamAPI_ISteamClient_GetISteamUser(c,u,p,"SteamUser019");
                if(user==IntPtr.Zero || SteamAPI_ISteamUser_BLoggedOn(user)==0)return Result.Unknown;
                var storage=SteamAPI_ISteamClient_GetISteamRemoteStorage(c,u,p,"STEAMREMOTESTORAGE_INTERFACE_VERSION014");
                if(storage==IntPtr.Zero)return Result.Unknown;
                var timer=Stopwatch.StartNew();
                Func<ulong,bool> subscribed=item=>Contains(item,start=>{
                        if(timer.ElapsedMilliseconds>=9000)throw new TimeoutException();
                        return Wait(utils,SteamAPI_ISteamRemoteStorage_EnumerateUserSubscribedFiles(storage,start),1314,616,timer);
                    });
                Action<ulong> send=item=>{
                        if(timer.ElapsedMilliseconds>=6500)throw new TimeoutException();
                        var request=install?SteamAPI_ISteamRemoteStorage_SubscribePublishedFile(storage,item):
                            SteamAPI_ISteamRemoteStorage_UnsubscribePublishedFile(storage,item);
                        var result=Wait(utils,request,install?1313:1315,16,timer,6500);
                        if(BitConverter.ToUInt64(result,8)!=item)throw new InvalidDataException();
                    };
                Action<int> pause=delay=>{
                        if(timer.ElapsedMilliseconds+delay>=9000)throw new TimeoutException();
                        Thread.Sleep(delay);
                    };
                return loader?RemoveLoader(subscribed,send,pause):Change(publication,subscribed,send,pause,install);
            }finally{SteamAPI_Shutdown();}
        }catch(Exception){return Result.Unknown;}
    }
}
