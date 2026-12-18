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
        Finish(plan,backup,delegate{ready.Set();return game.WaitForExit(120000);});
    }
    public static void Run(string[] args,string profile){
        string title="Civ5 Mod Loader "+Engine.Release;
        try{
            if(args.Length!=3 || args[0]!="--update" || !Regex.IsMatch(args[2],@"\A[a-f0-9]{32}\z"))return;
            using(var game=Process.GetProcessById(Int32.Parse(args[1])))
            using(var ready=EventWaitHandle.OpenExisting(@"Local\C5ML.Setup."+args[2])){
                string path=game.MainModule.FileName;
                if(!new[]{"CivilizationV.exe","CivilizationV_DX11.exe","CivilizationV_Tablet.exe"}.Contains(Path.GetFileName(path),StringComparer.OrdinalIgnoreCase))return;
                string dir=Path.GetDirectoryName(path);
                string backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Civ5ModLoader\Backups");
                ApplyTo(game,ready,dir,profile,backup);
            }
            MessageBox.Show(Engine.T("Загрузчик обновлён. Можно снова запустить игру.","Loader updated. You can start the game again."),title);
        }catch(Exception e){
            MessageBox.Show(e.Message,title,MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
}
