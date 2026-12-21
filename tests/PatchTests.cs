using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Linq;

namespace HarnessPanel {
static partial class Tests {
    static void Reject(Action operation,string label){
        bool refused=false;
        try{operation();}
        catch(InvalidDataException){refused=true;}
        catch(FormatException){refused=true;}
        catch(CryptographicException){refused=true;}
        catch(IOException){refused=true;}
        Check(refused,label);
    }
    static byte[] ExamplePatch(string first){
        using(var ms=new MemoryStream()){
            using(var zip=new ZipArchive(ms,ZipArchiveMode.Create,true)){
                for(int i=0;i<Patch.Names.Length;i++)
                    using(var f=zip.CreateEntry(i==0?first:Patch.Names[i]).Open())f.WriteByte((byte)(i+100));
            }
            return ms.ToArray();
        }
    }
    static Release ExampleData(byte[] bytes){
        return new Release{version=new Version(2,1,0),length=bytes.Length,digest=Release.Hash(bytes),runtime=ReleaseRuntime.Id};
    }
    static void CheckPatches(){
        long now=DateTime.UtcNow.Ticks;
        Check(Pulse.CheckDue(0,now) && Pulse.CheckDue(now-TimeSpan.TicksPerDay,now) &&
           !Pulse.CheckDue(now-TimeSpan.TicksPerHour,now),"check frequency");
        Check(Release.Allowed(new Uri("https://github.com/Tylerye/codex-desk/releases/latest/download/"+Release.FeedName)) &&
            Release.Allowed(new Uri("https://release-assets.githubusercontent.com/example")),"release origins");
        foreach(string denied in new[]{"http://github.com/","https://github.com/other/project","https://github.com.invalid/",
            "https://github.com@other.invalid/","https://release-assets.githubusercontent.com:1234/file","file:///C:/test"})
            Check(!Release.Allowed(new Uri(denied)),"reject foreign location");
        var bytes=ExamplePatch(Patch.Names[0]);
        var release=ExampleData(bytes);
        using(var rsa=new RSACng(2048)){
            var pub=rsa.ExportParameters(false);
            string text="DeskPatch1 "+release.version+" "+release.runtime+" "+release.length+" "+release.digest;
            var signature=rsa.SignData(Encoding.ASCII.GetBytes(text),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var feed=Encoding.ASCII.GetBytes(text+"\n"+Convert.ToBase64String(signature));
            var parsed=Release.Parse(feed,pub);
            Check(parsed.version==release.version && parsed.length==bytes.Length && parsed.digest==release.digest,"valid signature");
            Check(parsed.NewerThan(new Version(2,0,0)) && !parsed.NewerThan(parsed.version) && !parsed.NewerThan(new Version(3,0,0)),"no downgrade");
            Reject(()=>Release.Parse(feed),"test authority not trusted");
            feed[11]^=1;
            Reject(()=>Release.Parse(feed,pub),"modified version");
            Reject(()=>Release.Parse(new byte[Release.MaxFeed+1]),"oversized feed");
        }
        var files=Patch.Unpack(release,bytes);
        Check(files.Count==Patch.Names.Length,"known files only");
        bytes[bytes.Length-1]^=1;
        Reject(()=>Patch.Unpack(release,bytes),"incorrect archive hash");
        foreach(string name in new[]{"../bad","Modules/../bad","LocalHome.txt","accounts.json","UseExistingSwitcher.flag",
            "user-settings.json","CodexDesk.exe","modules/Codex.Voice.exe","C:/bad","Engine/extra.dll"}){
            byte[] bad=ExamplePatch(name);
            Reject(()=>Patch.Unpack(ExampleData(bad),bad),"unexpected entry");
        }
        ExercisePatch(files,false);
    }
    internal static int Rehearse(string payload){
        Dictionary<string,byte[]> files;
        var manifest=Patch.ReadPackage(Path.GetFullPath(payload),out files);
        if(manifest.version!=Release.Current || Patch.Verify(Path.GetFullPath(payload))!=0)return 1;
        ExercisePatch(files,true);
        Program.Report("Simulated upgrade OK, rollback and restart checks OK");return 0;
    }
    static void ExercisePatch(Dictionary<string,byte[]> files,bool launch){
        string root=Path.Combine(Path.GetTempPath(),"Desk-Offline-"+Guid.NewGuid().ToString("N"));
        string stage=Patch.Staging(root,Guid.NewGuid());
        var bindings=new[]{"LocalHome.txt","UseExistingSwitcher.flag","user-settings.json"};
        var dirs=new[]{"Engine","Modules"};
        Directory.CreateDirectory(stage);
        try{
            foreach(var name in dirs)Directory.CreateDirectory(Path.Combine(root,name));
            foreach(var name in Patch.Names.Concat(bindings))Patch.Write(Patch.FileAt(root,name),new byte[]{42});
            Reject(()=>Patch.Replace(root,stage,files,()=>false),"reject failed restart");
            Check(Patch.Names.Concat(bindings).All(name=>File.ReadAllBytes(Patch.FileAt(root,name)).SequenceEqual(new byte[]{42})),"rollback restored old files");
            bool cancelled=false;
            try{Patch.Replace(root,stage,files,()=>{throw new System.ComponentModel.Win32Exception(1223);});}
            catch(System.ComponentModel.Win32Exception e){cancelled=e.NativeErrorCode==1223;}
            Check(cancelled,"cancelled Windows consent");
            Check(Patch.Names.All(name=>File.ReadAllBytes(Patch.FileAt(root,name)).SequenceEqual(new byte[]{42})),
                "cancelled grant rolls back the update");
            Patch.Replace(root,stage,files,()=>!launch || (UpdateProcess.Smoke(Patch.FileAt(root,"CodexDesk.exe")) &&
                GrantRenewal.Renew(root,Guid.NewGuid(),files["Modules/Skydive.Voice.exe"])));
            Check(Patch.Names.All(name=>File.ReadAllBytes(Patch.FileAt(root,name)).SequenceEqual(files[name])),"all files applied");
            Check(bindings.All(name=>File.ReadAllBytes(Patch.FileAt(root,name)).SequenceEqual(new byte[]{42})),"untouched local data");
        }finally{
            foreach(string name in Patch.Names.Concat(bindings))File.Delete(Patch.FileAt(root,name));
            for(int i=0;i<Patch.Names.Length;i++){
                File.Delete(Patch.FileAt(stage,i+".next"));File.Delete(Patch.FileAt(stage,i+".previous"));
            }
            Directory.Delete(stage,false);
            foreach(string name in dirs)Directory.Delete(Path.Combine(root,name),false);
            Directory.Delete(root,false);
        }
    }
}
}
