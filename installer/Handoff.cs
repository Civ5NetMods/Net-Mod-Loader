using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Diagnostics;
using System.Text.RegularExpressions;

static class Handoff {
    // When launched from MODS, the running setup is itself a removal target.
    // Run the same verified setup from the normal rollback snapshot. No shell,
    // free-form deletion path or temporary cleanup script is needed.
    internal static bool StartRemoval(Plan plan,string backups){
        string self=typeof(Handoff).Assembly.Location;
        if(!String.Equals(self,plan.Location(Engine.WorkshopExe),StringComparison.OrdinalIgnoreCase))return false;
        Engine.PrepareRemoval(plan);
        if(!plan.Before.ContainsKey(Engine.WorkshopExe))return false;
        string backup=Engine.CreateBackup(plan,backups);
        string copy=Path.Combine(backup,Engine.WorkshopExe);
        string token=Guid.NewGuid().ToString("N");
        using(var pin=File.OpenRead(copy))
        using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\C5ML.Remove."+token))
        using(var parent=Process.GetCurrentProcess()){
            Engine.VerifyBackup(plan,backups,backup);
            var info=new ProcessStartInfo(copy,"--remove-copy "+parent.Id+" "+token+" "+(Engine.Russian?"ru":"en")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=plan.Game};
            using(var child=Process.Start(info)){
                for(int i=0;i<120;i++){
                    if(ready.WaitOne(250))return true;
                    if(child.HasExited)break;
                }
                throw new SetupFileError(UiText.HandoffFailed);
            }
        }
    }
    internal static Plan ReceiveRemoval(string[] args,string profile,string backups,out string backup){
        string self=typeof(Handoff).Assembly.Location,suffix="\\"+Engine.WorkshopExe;
        if(args.Length!=4 || args[0]!="--remove-copy" || !Regex.IsMatch(args[2],@"\A[a-f0-9]{32}\z") ||
            !self.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        backup=self.Substring(0,self.Length-suffix.Length);
        using(var parent=Process.GetProcessById(Int32.Parse(args[1])))
        using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Remove."+args[2])){
            var plan=Engine.InspectRemoval(Environment.CurrentDirectory,profile);
            if(plan.Version==null || plan.Remaining.Count!=0 ||
               !String.Equals(parent.MainModule.FileName,plan.Location(Engine.WorkshopExe),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            Engine.PrepareRemoval(plan);
            if(!plan.Before.ContainsKey(Engine.WorkshopExe))throw new InvalidDataException();
            Engine.VerifyBackup(plan,backups,backup);
            if(parent.Handle==IntPtr.Zero)throw new InvalidOperationException();
            Engine.Russian=args[3]=="ru";
            ready.Set();
            if(!parent.WaitForExit(30000) || parent.ExitCode!=0)throw new TimeoutException(UiText.RemoveTimeout);
            return plan;
        }
    }
    public static void Finish(Plan plan,string backup,Func<bool> wait,Action<int> progress=null) {
        if(plan.Mode!=Mode.Update)throw new SetupProblem(UiText.NotApplicable);
        if(!wait())throw new TimeoutException(UiText.UpdateTimeout);
        Engine.Apply(plan,Mode.Update,backup,progress);
        if(!Engine.Inspect(plan.Game,plan.Profile).Healthy)throw new SetupFileError(UiText.CheckInstall);
    }
    internal static void ApplyTo(Process game,EventWaitHandle ready,string dir,string profile,string backup){
        var plan=Engine.Inspect(dir,profile);
        if(game.Handle==IntPtr.Zero)throw new InvalidOperationException();
        Finish(plan,backup,delegate{ready.Set();return game.WaitForExit(120000)&&game.ExitCode==0;});
    }
    // Older workers have no progress pipe. A missing reader must never abort a file transaction.
    internal static void ReportProgress(int value){
        try{Console.WriteLine("C5ML "+value);}
        catch(IOException){}
    }
    // The queue worker runs from a verified backup, outside the installation it replaces.
    static void Queued(int pid,string profile){
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");
        using(var parent=Process.GetProcessById(pid)){
            string copy=parent.MainModule.FileName;
            string suffix="\\"+Engine.DLC+@"\C5MLUpdate.exe";
            if(!copy.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            string backup=copy.Substring(0,copy.Length-suffix.Length);
            if(!String.Equals(Path.GetDirectoryName(backup),root,StringComparison.OrdinalIgnoreCase)||
                !Regex.IsMatch(Path.GetFileName(backup),@"\A[0-9]{8}-[0-9]{6}-[a-f0-9]{32}\z"))throw new InvalidDataException();
            string dir=Environment.CurrentDirectory;
            string[] saved=File.ReadAllLines(Path.Combine(backup,"locations.txt"));
            if(saved.Length!=2||!String.Equals(dir,saved[0],StringComparison.OrdinalIgnoreCase)||
                !String.Equals(profile,saved[1],StringComparison.OrdinalIgnoreCase)||
                !File.ReadAllBytes(copy).SequenceEqual(File.ReadAllBytes(dir+suffix)))throw new InvalidDataException();
            Finish(Engine.Inspect(dir,profile),root,()=>true,ReportProgress);
        }
    }
    public static void Run(string[] args,string profile){
        if(args.Length==2&&args[0]=="--queued-update"){
            try{Queued(Int32.Parse(args[1]),profile);}
            catch(Exception){Environment.ExitCode=1;}
            return;
        }
        string title="Net Mod Loader "+Engine.Release;
        try{
            if(args.Length!=3 || args[0]!="--update" || !Regex.IsMatch(args[2],@"\A[a-f0-9]{32}\z"))return;
            using(var game=Process.GetProcessById(Int32.Parse(args[1])))
            using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+args[2])){
                string path=game.MainModule.FileName;
                if(!new[]{"CivilizationV.exe","CivilizationV_DX11.exe","CivilizationV_Tablet.exe"}.Contains(Path.GetFileName(path),StringComparer.OrdinalIgnoreCase))return;
                string dir=Path.GetDirectoryName(path);
                string backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"NetModLoader\Backups");
                ApplyTo(game,ready,dir,profile,backup);
            }
            MessageBox.Show(UiText.UpdateComplete,title);
        }catch(Exception e){
            MessageBox.Show(UiText.Describe(e),title,MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
}
