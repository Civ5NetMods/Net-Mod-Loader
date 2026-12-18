using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Diagnostics;
using System.Text.RegularExpressions;

static class Handoff {
    public static void Finish(Plan plan,string backup,Func<bool> wait) {
        if(plan.Mode!=Mode.Update)throw new InvalidOperationException(Engine.T("Установка не требует обновления.","Update not applicable."));
        if(!wait())throw new TimeoutException(Engine.T("Игра ещё работает. Обновление отложено.","Game still running. Update postponed."));
        Engine.Apply(plan,Mode.Update,backup,null);
        if(!Engine.Inspect(plan.Game,plan.Profile).Healthy)throw new IOException(Engine.T("Проверьте установку.","Check the installation."));
    }
    internal static void ApplyTo(Process game,EventWaitHandle ready,string dir,string profile,string backup){
        var plan=Engine.Inspect(dir,profile);
        if(game.Handle==IntPtr.Zero)throw new InvalidOperationException();
        Finish(plan,backup,delegate{ready.Set();return game.WaitForExit(120000)&&game.ExitCode==0;});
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
            Finish(Engine.Inspect(dir,profile),root,()=>true);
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
            MessageBox.Show(Engine.T("Загрузчик обновлён. Можно снова запустить игру.","Loader updated. You can start the game again."),title);
        }catch(Exception e){
            MessageBox.Show(e.Message,title,MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
}
