using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace HarnessPanel {
internal sealed class OtherLauncher:IOException {}
internal sealed class MovedLauncher:IOException {}
internal static partial class TaskbarMark {
    const string LauncherDescription="Открывать Codex Desk вместе с Codex";
    internal static bool CanRepair(string path,string exe){
        try{StartupLink(path,exe,null);}
        catch(MovedLauncher){return true;}
        return false;
    }
    internal static void Repair(string path,string exe,string storage){
        if(!CanRepair(path,exe))throw new IOException();
        DeskPaths.RejectLinks(storage);
        Directory.CreateDirectory(storage);
        string prefix=Path.Combine(storage,Guid.NewGuid().ToString("N"));
        string next=prefix+".lnk",backup=prefix+".bak";
        StartupLink(next,exe,true);
        if(!StartupLink(next,exe,null) || !CanRepair(path,exe))throw new IOException();
        File.Replace(next,path,backup);
        if(!StartupLink(path,exe,null))throw new IOException();
    }
    // The opt-in launcher is a per-user Startup shortcut, independent of the pin.
    internal static bool StartupLink(string path,string exe,bool? enable){
        DeskPaths.RejectLinks(Path.GetDirectoryName(path));
        if(!File.Exists(path) && enable!=true)return false;
        var obj=new ShellLink();
        try{
            var file=(IPersistFile)obj;var link=(ILink)obj;
            if(File.Exists(path)){
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                file.Load(path,0);
                var target=new StringBuilder(2048);var args=new StringBuilder(2048);
                link.GetPath(target,target.Capacity,IntPtr.Zero,4);link.GetArguments(args,args.Capacity);
                if(args.ToString()!=Startup.Watch)throw new IOException();
                string old=target.ToString();
                if(!DeskPaths.Same(exe,old)){
                    var description=new StringBuilder(512);
                    link.GetDescription(description,description.Capacity);
                    if(DeskPaths.Local(old) && String.Equals(Path.GetFileName(old),"CodexDesk.exe",StringComparison.OrdinalIgnoreCase)
                       && description.ToString()==LauncherDescription){
                        try{File.GetAttributes(old);}
                        catch(FileNotFoundException){throw new MovedLauncher();}
                        catch(DirectoryNotFoundException){throw new MovedLauncher();}
                        throw new OtherLauncher();
                    }
                    throw new IOException();
                }
                if(enable==false){File.Delete(path);return false;}
                return true;
            }
            link.SetPath(exe);link.SetArguments(Startup.Watch);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetDescription(LauncherDescription);
            file.Save(path,true);
            return true;
        }finally{Marshal.FinalReleaseComObject(obj);}
    }
}
internal static class Startup {
    internal const string Watch="--watch-codex",Next="--watch-next-codex";
    const string WatcherGate=@"Local\CodexDesk.Startup.1",Wake=@"Local\CodexDesk.StopWaiting.1";
    static string Link {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Codex Desk.lnk");}
    }
    internal static bool Enabled {
        get{try{return TaskbarMark.StartupLink(Link,TaskbarMark.Executable,null);}catch{return false;}}
    }
    internal static bool NeedsRepair(){
        return TaskbarMark.CanRepair(Link,TaskbarMark.Executable);
    }
    internal static void Repair(){
        TaskbarMark.Repair(Link,TaskbarMark.Executable,Path.Combine(Path.GetDirectoryName(DeskSettings.FileName(false)),"Launcher"));
    }
    internal static void Set(bool enable){
        if(TaskbarMark.StartupLink(Link,TaskbarMark.Executable,enable)!=enable || Enabled!=enable)throw new IOException();
        if(!enable)StopWaiting();
    }
    internal static void StopWaiting(){
        try{
            EventWaitHandle stop;
            if(EventWaitHandle.TryOpenExisting(Wake,out stop))using(stop)stop.Set();
        }catch(UnauthorizedAccessException){}
    }
    // On explicit close, do not immediately reopen Desk while the same client is running.
    internal static bool ShouldStart(long existing,long current){return current!=0 && current!=existing;}
    internal static bool WaitForClient(long original){
        if(!Enabled)return false;
        bool first;
        using(var gate=new Mutex(true,WatcherGate,out first)){
            if(!first)return false;
            using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,Wake)){
                for(int poll=0;;poll++){
                    if(poll%10==0 && !Enabled)return false;
                    long current=ClientWindow.RunningSince();
                    if(ShouldStart(original,current))return Enabled;
                    if(stop.WaitOne(2500))return false;
                }
            }
        }
    }
    internal static void WaitAfterClose(){
        if(!Enabled)return;
        try{
            using(Process.Start(new ProcessStartInfo(TaskbarMark.Executable,Next+" "+ClientWindow.RunningSince()){
                WorkingDirectory=DeskPaths.AppRoot,UseShellExecute=false,CreateNoWindow=true
            })){}
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
}
}
