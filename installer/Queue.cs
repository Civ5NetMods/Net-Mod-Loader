using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static partial class Worker {
    internal sealed class Job {
        internal string Id,Version,Digest;
        internal int Op,Installed;
        internal bool Subscribe;
        internal bool Loader {get{return Id.Length==0;}}
        internal bool Remove {get{return Op==5||Op==6;}}
        internal int Order {get{return Loader?3:Remove?0:Installed>0?1:2;}}
        internal string Name {get{return Loader?"Net Mod Loader":Regex.Replace(Id,@"(?<=[a-z0-9])(?=[A-Z])"," ");}}
    }
    static string ReadText(MemoryMappedViewAccessor view,long start,int length){
        byte[] bytes=new byte[length];
        view.ReadArray(start,bytes,0,length);
        return Encoding.ASCII.GetString(bytes).TrimEnd('\0');
    }
    internal static Job[] ReadJobs(MemoryMappedViewAccessor view){
        int count=view.ReadInt32(0);
        if(count<1||count>257||view.Capacity<32+count*120)throw new InvalidDataException();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs=new List<Job>();
        for(int i=0;i<count;i++){
            int p=32+i*120;
            var job=new Job{Op=view.ReadInt32(p),Installed=view.ReadInt32(p+4),Id=ReadText(view,p+8,32),
                Version=ReadText(view,p+40,16),Digest=ReadText(view,p+56,64)};
            if(job.Op==14){
                if(job.Installed!=0 || job.Loader)throw new InvalidDataException();
                job.Op=4;
                job.Subscribe=true;
            }
            if(!seen.Add(job.Id)||job.Installed<0||
               (job.Loader?job.Installed!=0:!Regex.IsMatch(job.Id,@"\A[A-Za-z][A-Za-z0-9_]{0,30}\z")||
                 String.Equals(job.Id,VersionCatalog.Loader,StringComparison.OrdinalIgnoreCase))||
               (job.Op==4 ? !Regex.IsMatch(job.Digest,@"\A[A-F0-9]{64}\z")||job.Version.Length==0 :
                job.Loader?job.Op!=6:job.Op!=5||job.Installed==0))throw new InvalidDataException();
            jobs.Add(job);
        }
        if(jobs.Any(x=>x.Op==6)&&jobs.Any(x=>!x.Remove))throw new InvalidDataException();
        return jobs.OrderBy(j=>j.Order).ToArray();
    }
    internal static ReleaseFeed LocalFeed(){
        if(String.IsNullOrEmpty(Channel.Repo))throw new InvalidDataException();
        return new ReleaseFeed(Engine.UpdatesRoot,Channel.Repo,Channel.Public,Channel.Modules,Update.Fetch,Update.FetchCatalog);
    }
    internal static bool CleanExit(bool committed,bool ended,int code){
        return committed && ended && code==0;
    }
    internal static bool AwaitExit(Process game,MemoryMappedViewAccessor view,int timeout){
        var watch=Stopwatch.StartNew();
        while(view.ReadByte(8)!=2 && watch.ElapsedMilliseconds<timeout){
            if(game.WaitForExit(100))return CleanExit(view.ReadByte(8)==1,true,game.ExitCode);
        }
        return false;
    }
    // Only the confirmed-exit handler opens this map. No pending job survives a crash.
    static int Receive(int pid,string token){
        using(var map=MemoryMappedFile.OpenExisting(@"Local\C5ML.Queue."+pid))
        using(var view=map.CreateViewAccessor())
        using(var game=Process.GetProcessById(pid)){
            var jobs=ReadJobs(view);
            var plan=LoaderPlan(game);
            bool self=jobs.Any(j=>j.Loader);
            if(jobs.Any(j=>j.Op==6))Engine.PrepareRemoval(plan);
            string backup=null;
            string path=typeof(Worker).Assembly.Location;
            if(token==null){
                if(!String.Equals(path,plan.Location(WorkerFile),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                if(self){
                    // The running image must be outside DLC when the loader is replaced or removed.
                    backup=Engine.CreateBackup(plan,LoaderBackups);
                    string copy=Path.Combine(backup,WorkerFile);
                    using(var locked=File.OpenRead(copy)){
                        Engine.VerifyBackup(plan,LoaderBackups,backup);
                        StartSetup(copy,pid,true);
                    }
                    return 0;
                }
            }else{
                string suffix="\\"+WorkerFile;
                if(!self||!Regex.IsMatch(token,@"\A[a-f0-9]{32}\z")||
                    !path.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                backup=path.Substring(0,path.Length-suffix.Length);
                Engine.VerifyBackup(plan,LoaderBackups,backup);
            }
            // Acquire the process handle before acknowledging. Never reopen a recycled PID.
            if(game.Handle==IntPtr.Zero)throw new InvalidOperationException();
            view.Write(4,1);
            if(token!=null)using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+token))ready.Set();
            if(!AwaitExit(game,view,120000))return 5;
            RunWindow(jobs,plan,backup,view.ReadByte(12)==1,view.ReadInt32(16));
            return 0;
        }
    }
    internal sealed class Summary {
        internal readonly List<string> Added=new List<string>(),Changed=new List<string>(),
            Deleted=new List<string>(),Failed=new List<string>(),WorkshopWarnings=new List<string>();
        internal string Text(){
            var lines=new List<string>();
            if(Added.Count>0)lines.Add(UiText.InstalledList+String.Join(", ",Added));
            if(Changed.Count>0)lines.Add(UiText.UpdatedList+String.Join(", ",Changed));
            if(Deleted.Count>0)lines.Add(UiText.RemovedList+String.Join(", ",Deleted));
            if(WorkshopWarnings.Count>0)lines.Add(UiText.WorkshopWarning+String.Join(", ",WorkshopWarnings));
            if(Failed.Count>0)lines.Add(UiText.FailedList+String.Join("\n",Failed));
            return String.Join("\n\n",lines);
        }
    }
    static string Reason(Exception e){
        if(e is GameRunningException)return UiText.Restarted;
        return UiText.Describe(e);
    }
    internal static Summary Execute(Job[] jobs,Action<Job> prepare,Action<Job> apply){
        var summary=new Summary();
        var ready=new List<Job>();
        foreach(var job in jobs){
            try{prepare(job);ready.Add(job);}
            catch(Exception e){summary.Failed.Add(job.Name+" — "+Reason(e));}
        }
        foreach(var job in ready.OrderBy(j=>j.Order)){
            if(job.Op==6&&summary.Failed.Count!=0){
                summary.Failed.Add(job.Name+UiText.LoaderKept);
                continue;
            }
            try{
                apply(job);
                (job.Remove?summary.Deleted:job.Loader||job.Installed>0?summary.Changed:summary.Added).Add(job.Name);
            }catch(Exception e){summary.Failed.Add(job.Name+" — "+Reason(e));}
        }
        return summary;
    }
    internal static void WaitForSetup(ProcessStartInfo start,Action<int> progress){
        start.RedirectStandardOutput=true;
        using(var setup=Process.Start(start)){
            // Read while setup runs. Only its exit code confirms the update.
            int previous=0;
            string line;
            while((line=setup.StandardOutput.ReadLine())!=null){
                int value;
                if(!line.StartsWith("C5ML ",StringComparison.Ordinal) ||
                    !Int32.TryParse(line.Substring(5),out value) || value<=previous || value>100)continue;
                previous=value;
                progress(value);
            }
            setup.WaitForExit();
            if(setup.ExitCode!=0)throw new SetupFileError(UiText.UpdateFailed);
        }
    }
    static void RunSetup(string path,Plan plan,string backup,Action<int> progress){
        Engine.VerifyBackup(plan,LoaderBackups,backup);
        WaitForSetup(new ProcessStartInfo(path,"--queued-update "+Process.GetCurrentProcess().Id){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=plan.Game},progress);
    }
    internal static Summary ApplyQueue(Job[] jobs,Plan plan,string backup,string backups,string pin,
        Func<ReleaseFeed> source,Action<string,int> progress,Action check,
        Func<string,WorkshopSubscription.Result> unsubscribe=null,
        Func<ulong,WorkshopSubscription.Result> subscribe=null,
        Func<string,WorkshopSubscription.Result> unsubscribeLoader=null){
        ReleaseFeed feed=null;
        int n=0,done=0;
        var packages=new Dictionary<Job,ModulePackage>();
        var catalogs=new Dictionary<string,Dictionary<string,ReleaseInfo>>();
        var updates=new Dictionary<Job,Update>();
        var warnings=new List<string>();
        var result=Execute(jobs,job=>{
            string label=(++n)+" / "+jobs.Length+"   "+job.Name;
            progress(UiText.Checking+label,-1);
            check();
            ModulePackage package=job.Loader?null:new ModulePackage(job.Id,job.Installed,pin,plan.Profile);
            packages.Add(job,package);
            if(job.Remove){
                if(job.Loader)Engine.VerifyBackup(plan,backups,backup);
                else package.Prepare(null);
                return;
            }
            if(feed==null)feed=source();
            Dictionary<string,ReleaseInfo> entries;
            if(!catalogs.TryGetValue(job.Digest,out entries))catalogs.Add(job.Digest,entries=feed.Pinned(job.Digest));
            if(job.Subscribe && (job.Loader || job.Installed!=0 || VersionCatalog.Publication(entries,job.Id)==0))
                throw new InvalidDataException();
            var u=new Update(feed,job.Loader?Engine.Release:job.Installed.ToString(),job.Loader?null:job.Id);
            // Ready packages are reused. Incomplete downloads have no cache file.
            int state=u.Run(3,job.Version,p=>progress(UiText.Downloading+label+"   "+p+"%",p),
                x=>{},null,package,null,entries);
            if(state!=3)throw new InvalidDataException();
            updates.Add(job,u);
        },job=>{
            string label=(++done)+" / "+jobs.Length+"   "+job.Name;
            progress(UiText.Applying+label,-1);
            check();
            ModulePackage package=packages[job];
            Action<Dictionary<string,byte[]>> write=files=>{
                using(var gate=new Mutex(false,@"Local\NetModLoader.Setup.1")){
                    bool locked=false;
                    try{
                        try{locked=gate.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                        if(!locked)throw new SetupFileError(UiText.Busy);
                        check();
                        if(files!=null)package.Prepare(files);
                        package.Apply(files,null);
                    }finally{if(locked)gate.ReleaseMutex();}
                }
            };
            if(job.Op==6){
                FinishRemoval(plan,backups,backup,()=>true,unsubscribeLoader);
                if(plan.Subscription==WorkshopSubscription.Result.Unknown)warnings.Add(job.Name);
            }
            else if(job.Op==5){
                write(null);
                if(unsubscribe!=null && unsubscribe(job.Id)==WorkshopSubscription.Result.Unknown)
                    warnings.Add(job.Name);
            }
            else{
                var update=updates[job];
                var entries=catalogs[job.Digest];
                Action<int> files=p=>{
                    if(p==100)progress(UiText.Checking+label,-1);
                    else progress(UiText.Applying+label+"   "+p+"%",p);
                };
                if(update.Run(4,job.Version,null,x=>{},path=>RunSetup(path,plan,backup,files),
                    package,write,entries)!=4)throw new InvalidDataException();
                if(job.Subscribe && !job.Loader && job.Installed==0 && subscribe!=null &&
                   subscribe(VersionCatalog.Publication(entries,job.Id))==WorkshopSubscription.Result.Unknown)warnings.Add(job.Name);
                // Apply returned, or setup exited successfully and the verification handle is closed.
                update.Discard(entries[job.Loader?VersionCatalog.Loader:job.Id]);
            }
            progress(job.Name,100);
        });
        result.WorkshopWarnings.AddRange(warnings);
        return result;
    }
    static void WaitForDownload(int pid,Plan plan){
        if(pid<=0)return;
        try{
            using(var child=Process.GetProcessById(pid)){
                if(String.Equals(child.MainModule.FileName,plan.Location(WorkerFile),StringComparison.OrdinalIgnoreCase))
                    child.WaitForExit(15000);
            }
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    internal static void ShowProgress(ProgressBar bar,int percent){
        // Unknown duration (preparation, legacy setup or final verification).
        var style=percent<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
        if(bar.Style!=style)bar.Style=style;
        if(percent>=0)bar.Value=percent;
    }
    static void RunWindow(Job[] jobs,Plan plan,string backup,bool ru,int downloader){
        Engine.Russian=ru;
        Application.EnableVisualStyles();
        using(var form=new Form{Text="Net Mod Loader",Width=500,Height=166,ControlBox=false,
            FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterScreen}){
            var label=new Label{Left=20,Top=16,Width=450,Height=25,AutoEllipsis=true};
            var bar=new ProgressBar{Left=20,Top=48,Width=442,Height=18,MarqueeAnimationSpeed=25};
            ShowProgress(bar,-1);
            var hint=new Label{Left=20,Top=82,Width=450,Height=36,
                Text=UiText.Wait};
            form.Controls.AddRange(new Control[]{label,bar,hint});
            bool finished=false;
            form.FormClosing+=(s,e)=>{if(!finished&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
            Action<string,int> progress=(s,p)=>form.BeginInvoke(new Action(()=>{label.Text=s;ShowProgress(bar,p);}));
            form.Shown+=async (sender,args)=>{
                try{
                    label.Text=UiText.Preparing;
                    var result=await Task.Run(()=>{
                        if(backup!=null)WaitForDownload(downloader,plan);
                        return ApplyQueue(jobs,plan,backup,LoaderBackups,Channel.Modules,LocalFeed,progress,()=>CheckGames(-1),
                            id=>WorkshopSubscription.AfterRemoval(plan.Game,()=>LocalFeed().CachedPublication(id)),
                            publication=>WorkshopSubscription.AfterInstall(plan.Game,publication));
                    });
                    form.Hide();
                    Notify(result.Text(),result.Failed.Count==0 && result.WorkshopWarnings.Count==0);
                }catch(Exception e){Notify(Reason(e),false);}
                finally{finished=true;form.Close();}
            };
            Application.Run(form);
        }
    }
}
