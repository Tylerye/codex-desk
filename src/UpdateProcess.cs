using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Principal;
using System.Windows;

namespace HarnessPanel {
// The new front end is the installer. Only start it from bytes authenticated
// by the installed version. Only the optional existing voice grant needs UAC.
internal static class UpdateProcess {
    static string Ready(Guid id){return @"Local\CodexDesk.Update.Ready."+id.ToString("N");}
    static string Acknowledged(Guid id){return @"Local\CodexDesk.Update.Started."+id.ToString("N");}
    internal static bool Elevated(){
        using(var user=WindowsIdentity.GetCurrent())return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }
    static Process Launch(string exe,string args){
        return Process.Start(new ProcessStartInfo(exe,args){
            WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true});
    }
    internal static void Prepare(Release release,byte[] data,CancellationToken token){
        if(Elevated() || !release.Compatible || !release.NewerThan(Release.Current))throw new InvalidOperationException();
        if(!VerifyEngine(DeskPaths.AppRoot))throw new InvalidDataException("runtime");
        var files=Patch.Unpack(release,data);
        var root=DeskPaths.AppRoot;
        var id=Guid.NewGuid();
        string stage=Patch.Staging(root,id);
        DeskPaths.RejectLinks(root);
        if(Directory.Exists(stage))throw new IOException();
        Directory.CreateDirectory(stage);
        try{
            string runner=Patch.FileAt(stage,"CodexDesk.exe");
            Patch.Write(Patch.FileAt(stage,Release.FeedName),release.feed);
            Patch.Write(Patch.FileAt(stage,Release.PatchName),data);
            Patch.Write(runner,files["CodexDesk.exe"]);
            Patch.Write(Patch.FileAt(stage,"CodexDesk.exe.config"),files["CodexDesk.exe.config"]);
            token.ThrowIfCancellationRequested();
            using(var current=Process.GetCurrentProcess())
            using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,Ready(id)))
            using(var binary=File.Open(runner,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var config=File.Open(runner+".config",FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!Patch.Read(stage,"CodexDesk.exe",8*1024*1024).SequenceEqual(files["CodexDesk.exe"]) ||
                   !Patch.Read(stage,"CodexDesk.exe.config",8*1024*1024).SequenceEqual(files["CodexDesk.exe.config"]) ||
                   FileVersionInfo.GetVersionInfo(runner).ProductVersion!=release.version.ToString())
                    throw new InvalidDataException();
                using(var worker=Launch(runner,"--apply-patch "+current.Id+" "+id.ToString("N"))){
                    for(int i=0;i<80;i++){
                        if(ready.WaitOne(100))return;
                        if(worker.HasExited)break;
                    }
                    throw new IOException();
                }
            }
        }catch{Patch.Clean(root,id,false);throw;}
    }
    static bool Probe(string exe,string args){
        try{
            using(var p=Launch(exe,args)){
                if(p.WaitForExit(15000))return p.ExitCode==0;
                try{p.Kill();p.WaitForExit(2000);}catch{}
                return false;
            }
        }catch{return false;}
    }
    internal static bool VerifyEngine(string root){
        var dir=Path.Combine(root,"Engine");
        var dotnet=Path.Combine(dir,"dotnet","dotnet.exe");
        var engine=Path.Combine(dir,"DeskEngine.dll");
        if(!File.Exists(dotnet) || !File.Exists(engine) || !File.Exists(Path.Combine(dir,"DeskEngine.runtimeconfig.json")))return false;
        // Reject malformed managed images before handing them to the CLR.
        try{
            if(System.Reflection.AssemblyName.GetAssemblyName(engine).Name!="DeskEngine")return false;
        }catch(BadImageFormatException){return false;}
         catch(IOException){return false;}
         catch(UnauthorizedAccessException){return false;}
        return Probe(dotnet,"\""+engine+"\" --verify-runtime");
    }
    internal static bool Smoke(string exe){
        if(!VerifyEngine(Path.GetDirectoryName(exe)))return false;
        foreach(var op in new[]{"--pipe-test","--test","--voice-test","--smoke"}){
            if(!Probe(exe,op))return false;
        }
        return true;
    }
    internal static int Apply(string[] args){
        int pid;Guid id;
        if(args.Length!=3 || !int.TryParse(args[1],out pid) || !Guid.TryParseExact(args[2],"N",out id) || Elevated())return 2;
        var stage=DeskPaths.AppRoot.TrimEnd('\\');
        var root=Directory.GetParent(stage).FullName;
        if(!DeskPaths.Same(stage,Patch.Staging(root,id)))return 3;
        var exe=Patch.FileAt(root,"CodexDesk.exe");
        Dictionary<string,byte[]> files;
        var release=Patch.ReadPackage(stage,out files);
        if(release.version!=Release.Current || !release.NewerThan(Version.Parse(FileVersionInfo.GetVersionInfo(exe).ProductVersion)) ||
            !Patch.Read(stage,"CodexDesk.exe",8*1024*1024).SequenceEqual(files["CodexDesk.exe"]))return 4;
        using(var parent=Process.GetProcessById(pid))
        using(var self=Process.GetCurrentProcess())
        using(var ready=EventWaitHandle.OpenExisting(Ready(id))){
            if(parent.SessionId!=self.SessionId || !DeskPaths.Same(parent.MainModule.FileName,exe))return 5;
            ready.Set();
            if(!parent.WaitForExit(45000))return 6;
        }
        bool first,success=false;
        using(var gate=new Mutex(true,Program.DesktopGate,out first)){
            if(!first)return 7;
            try{
                Patch.Replace(root,stage,files,()=>Smoke(exe) &&
                    GrantRenewal.Renew(root,id,files["Modules/Skydive.Voice.exe"]));
                success=true;
            }catch{
                // If recovery itself failed, preserve the staging area for repair.
                if(Directory.GetFiles(stage,"*.previous").Length>0){
                    MessageBox.Show("Не удалось завершить откат\nСохранены резервные файлы обновления","Codex Desk");
                    return 8;
                }
            }finally{gate.ReleaseMutex();}
        }
        if(success){
            try{GrantRenewal.RefreshSetup(root,Release.Hash(files["CodexDesk.exe"]),Release.Hash(files["Modules/Skydive.Voice.exe"]));}
            catch{ /* Optional first-install tool. Failure must not undo a committed grant. */ }
        }
        using(var ack=new EventWaitHandle(false,EventResetMode.AutoReset,Acknowledged(id)))
        using(var next=Launch(exe,(success?"--patch-done ":"--patch-rolled-back ")+id.ToString("N"))){
            if(!ack.WaitOne(10000))return 9;
        }
        return success?0:10;
    }
    internal static void Finish(Guid id,bool success){
        EventWaitHandle ack;
        if(!EventWaitHandle.TryOpenExisting(Acknowledged(id),out ack))return;
        using(ack)ack.Set();
        Task.Run(()=>{
            for(int i=0;i<25;i++){
                Thread.Sleep(160);
                string stage=Patch.Staging(DeskPaths.AppRoot,id);
                if(!Directory.Exists(stage))return;
                // Never retire a backup unless this installation matches the signed patch.
                try{
                    if(success && Patch.Verify(stage)!=0)return;
                    if(File.Exists(Path.Combine(stage,"CodexDesk.exe"))){
                        using(File.Open(Patch.FileAt(stage,"CodexDesk.exe"),FileMode.Open,FileAccess.Read,FileShare.None)){}
                    }
                    Patch.Clean(DeskPaths.AppRoot,id,success);
                    return;
                }catch(IOException){}catch{return;}
            }
        });
    }
}
}
