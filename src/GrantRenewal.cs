using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace HarnessPanel {
internal static class GrantRenewal {
    const string Voice="Modules/Skydive.Voice.exe";
    internal static bool ForThisInstall(string exe,string[] pin){
        return pin.Length==2 && SkyAccess.Same(exe,pin[0]) && pin[1].Length==64 &&
            pin[1].All(c=>c>='0' && c<='9' || c>='A' && c<='F');
    }
    static bool Eligible(string exe){
        if(!File.Exists(SkyAccess.Helper))return false;
        DeskPaths.RejectLinks(SkyAccess.Folder);
        string pin=Patch.FileAt(SkyAccess.Folder,"desk.pin");
        if(!File.Exists(pin) || new FileInfo(pin).Length>8192)return false;
        return ForThisInstall(exe,File.ReadAllLines(pin));
    }
    static void RequireReadyTask(){
        dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        scheduler.Connect();
        dynamic task=scheduler.GetFolder(@"\").GetTask(SkyAccess.TaskName);
        dynamic def=task.Definition;
        string account=def.Principal.UserId;
        using(var identity=WindowsIdentity.GetCurrent()){
            if(account!=identity.User.Value && !identity.User.Equals(
                new NTAccount(account).Translate(typeof(SecurityIdentifier))))throw new InvalidDataException();
        }
        if(def.Triggers.Count!=0 || def.Actions.Count!=1 || def.Principal.RunLevel!=1 ||
           def.Principal.LogonType!=3 || !def.Settings.AllowDemandStart)throw new InvalidDataException();
        dynamic action=def.Actions.Item(1);
        if(action.Type!=0 || !SkyAccess.Same(action.Path,SkyAccess.Helper) ||
           !SkyAccess.Same(action.WorkingDirectory,SkyAccess.Folder) || action.Arguments!="--managed")
            throw new InvalidDataException();
        for(int i=0;i<20 && (int)task.State==4;i++)Thread.Sleep(100);
        if((int)task.State!=3)throw new IOException();
    }

    // Only fixed files inside the protected directory are replaced. Keep both
    // backups until the new pair has been read back and checked.
    internal static void ReplacePair(string folder,byte[] voice,byte[] pin,Action<string,string> protect,Action verify){
        string[] targets={Patch.FileAt(folder,"Skydive.Voice.exe"),Patch.FileAt(folder,"desk.pin")};
        string suffix="."+Guid.NewGuid().ToString("N");
        int done=0;
        try{
            for(int i=0;i<2;i++){
                string path=targets[i];
                Patch.Write(path+suffix,i==0?voice:pin);
                protect(path,path+suffix);
            }
            foreach(string path in targets){
                File.Replace(path+suffix,path,path+suffix+".old");
                done++;
            }
            verify();
        }catch{
            for(int i=done-1;i>=0;i--){
                string path=targets[i];
                File.Replace(path+suffix+".old",path,null);
            }
            throw;
        }finally{
            foreach(string path in targets)try{File.Delete(path+suffix);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        foreach(string path in targets)try{File.Delete(path+suffix+".old");}catch(IOException){}catch(UnauthorizedAccessException){}
    }
#if SKY_RENEW
    static void CheckProtection(FileSystemSecurity acl){
        if(!acl.AreAccessRulesProtected || acl.GetOwner(typeof(SecurityIdentifier)).Value!="S-1-5-32-544")
            throw new UnauthorizedAccessException();
        foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            string who=rule.IdentityReference.Value;
            if(rule.AccessControlType==AccessControlType.Allow && who!="S-1-5-18" && who!="S-1-5-32-544" &&
                (rule.FileSystemRights & ~(FileSystemRights.ReadAndExecute|FileSystemRights.Synchronize))!=0)
                throw new UnauthorizedAccessException();
        }
    }
    static void Protect(string existing,string next){
        var acl=File.GetAccessControl(existing);
        CheckProtection(acl);
        var copy=new FileSecurity();
        copy.SetSecurityDescriptorBinaryForm(acl.GetSecurityDescriptorBinaryForm(),AccessControlSections.Access|AccessControlSections.Owner);
        File.SetAccessControl(next,copy);
        CheckProtection(File.GetAccessControl(next));
    }
    internal static int Run(string[] args){
        Guid id;
        if(args.Length!=3 || !Guid.TryParseExact(args[1],"N",out id))return 2;
        using(var identity=WindowsIdentity.GetCurrent())
            if(identity.User.Value!=args[2] || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 3;
        var root=Directory.GetParent(DeskPaths.AppRoot.TrimEnd('\\')).FullName;
        var exe=Patch.FileAt(root,"CodexDesk.exe");
        var source=Patch.FileAt(root,Voice);
        if(!SkyAccess.Same(typeof(GrantRenewal).Assembly.Location,source) || !Eligible(exe))return 4;
        CheckProtection(Directory.GetAccessControl(SkyAccess.Folder));
        RequireReadyTask();
        // Read the signed payload independently. Never take a file path, executable
        // bytes or a replacement hash from the caller.
        var stage=Patch.Staging(root,id);
        var release=Release.Parse(Patch.Read(stage,Release.FeedName,Release.MaxFeed));
        if(release.version!=Release.Current)return 5;
        var files=Patch.Unpack(release,Patch.Read(stage,Release.PatchName,release.length));
        string hash=Release.Hash(files["CodexDesk.exe"]);
        string voiceHash=Release.Hash(files[Voice]);
        using(File.OpenRead(exe))
        using(File.OpenRead(source)){
            if(SkyAccess.Hash(exe)!=hash || SkyAccess.Hash(source)!=voiceHash ||
               !Patch.Read(root,"CodexDesk.exe.config",65536).SequenceEqual(files["CodexDesk.exe.config"]))return 6;
            var pin=Encoding.UTF8.GetBytes(exe+"\r\n"+hash+"\r\n");
            ReplacePair(SkyAccess.Folder,files[Voice],pin,Protect,()=>{
                if(!SkyAccess.Approved(exe) || SkyAccess.Hash(SkyAccess.Helper)!=voiceHash)throw new IOException();
                CheckProtection(File.GetAccessControl(SkyAccess.Helper));
                CheckProtection(File.GetAccessControl(Path.Combine(SkyAccess.Folder,"desk.pin")));
            });
        }
        return 0;
    }
#else
    // The legacy nine-file format cannot carry a separate setup script. Refresh
    // only an unmodified vendor copy from the signed runner. Never execute it.
    internal static void RefreshSetup(string root,string deskHash,string voiceHash){
        string path=Patch.FileAt(root,"Skydive-Access.ps1");
        if(!File.Exists(path))return;
        string template;
        using(var reader=new StreamReader(typeof(GrantRenewal).Assembly.GetManifestResourceStream("SkySetup")))
            template=reader.ReadToEnd();
        string old=Encoding.ASCII.GetString(Patch.Read(root,"Skydive-Access.ps1",65536));
        string normalized=System.Text.RegularExpressions.Regex.Replace(old,
            @"(?m)^\$built(Desk|Voice)='[A-F0-9]{64}'",match=>match.Groups[1].Value=="Desk"?
                "$builtDesk='@@DESK_SHA256@@'":"$builtVoice='@@VOICE_SHA256@@'");
        if(normalized.Replace("\r\n","\n")!=template.Replace("\r\n","\n"))return;
        string next=path+"."+Guid.NewGuid().ToString("N");
        try{
            Patch.Write(next,Encoding.ASCII.GetBytes(template.Replace("@@DESK_SHA256@@",deskHash)
                .Replace("@@VOICE_SHA256@@",voiceHash)));
            File.Replace(next,path,null);
        }finally{File.Delete(next);}
    }
    internal static bool Configured(){
        try{return Eligible(Path.Combine(DeskPaths.AppRoot,"CodexDesk.exe"));}catch{return false;}
    }
    internal static bool Renew(string root,Guid id,byte[] expected){
        string exe=Patch.FileAt(root,"CodexDesk.exe");
        if(!Eligible(exe))return true;
        RequireReadyTask();
        string source=Patch.FileAt(root,Voice);
        if(File.Exists(source+".config"))return false;
        using(var identity=WindowsIdentity.GetCurrent())
        using(File.OpenRead(source)){
            if(!Patch.Read(root,Voice,8*1024*1024).SequenceEqual(expected))return false;
            var start=new ProcessStartInfo(source,"--renew-access "+id.ToString("N")+" "+identity.User.Value){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory,
                WindowStyle=ProcessWindowStyle.Hidden
            };
            using(var child=Process.Start(start)){
                child.WaitForExit();
                return child.ExitCode==0;
            }
        }
    }
#endif
}
}
