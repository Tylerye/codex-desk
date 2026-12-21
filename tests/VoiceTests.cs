using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HarnessPanel {
    static partial class Tests {
        static void CheckGrantReplacement(){
            string root=Path.Combine(Path.GetTempPath(),"Desk-Grant-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string helper=Path.Combine(root,"Skydive.Voice.exe"),pin=Path.Combine(root,"desk.pin");
            try{
                File.WriteAllBytes(helper,new byte[]{1});File.WriteAllBytes(pin,new byte[]{2});
                foreach(int fail in new[]{1,2,3,0}){
                    int step=0;
                    Action probe=()=>{if(++step==fail)throw new IOException();};
                    bool ok=false;
                    try{
                        GrantRenewal.ReplacePair(root,new byte[]{3},new byte[]{4},(a,b)=>probe(),probe);
                        ok=true;
                    }catch(IOException){}
                    Check(ok==(fail==0) && File.ReadAllBytes(helper)[0]==(ok?3:1) &&
                        File.ReadAllBytes(pin)[0]==(ok?4:2) && Directory.GetFiles(root).Length==2,
                        "protected pair commit or rollback");
                }
                string setup=Path.Combine(root,"Skydive-Access.ps1");
                string hash=new string('A',64),next=new string('B',64);
                GrantRenewal.RefreshSetup(root,next,next);
                Check(!File.Exists(setup),"no setup added");
                File.WriteAllText(setup,"custom");
                GrantRenewal.RefreshSetup(root,next,next);
                Check(File.ReadAllText(setup)=="custom","custom setup preserved");
                using(var reader=new StreamReader(typeof(GrantRenewal).Assembly.GetManifestResourceStream("SkySetup")))
                    File.WriteAllText(setup,reader.ReadToEnd().Replace("@@DESK_SHA256@@",hash).Replace("@@VOICE_SHA256@@",hash));
                GrantRenewal.RefreshSetup(root,next,next);
                Check(File.ReadAllText(setup).Contains("$builtDesk='"+next+"'") &&
                    File.ReadAllText(setup).Contains("$builtVoice='"+next+"'"),"setup follows signed binaries");
            }finally{Directory.Delete(root,true);}
        }
        public static int Voice(){
            try{
                VoiceKey.Validate();
                Check(Shortcuts.Problem("Alt+D1","LeftShift")!=null,"native Alt+1");
                Check(Shortcuts.Problem("Alt+D2","LeftShift")!=null,"native Alt+2");
                Check(Shortcuts.Problem("Ctrl+D","LeftShift")!=null,"native voice");
                Check(Shortcuts.Problem("Ctrl+Q","LeftShift")!=null,"native quit");
                Check(Shortcuts.Binding("LeftShift").key==160 && Shortcuts.Binding("RightShift").key==161,"physical sides");
                Check(Shortcuts.Binding("Ctrl+F9").mods==VoiceKey.Ctrl,"binding format");
                for(int mask=0;mask<32;mask++){
                    bool elevated=VoiceManager.MayElevate(mask&1,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,(mask&16)!=0);
                    Check(elevated==(mask==31),"only explicit consent for blocked, enabled Skydive");
                }
                foreach(int module in new[]{0,1}){
                    var normal=VoiceLink.LaunchInfo(module,false,false,"test",1);
                    Check(!normal.UseShellExecute && normal.Verb=="" && normal.CreateNoWindow,"never elevate at startup");
                }
                Check(VoiceLink.LaunchInfo(1,false,true,"test",1).Verb=="runas","grant access explicitly");
                int elapsed=0;
                Action<int> advance=ms=>elapsed+=ms;
                Check(VoiceLink.ReadyForLaunch(()=>3,advance) && elapsed==0,"ready task starts immediately");
                Check(!VoiceLink.ReadyForLaunch(()=>1,advance) && elapsed==0,"disabled task falls back immediately");
                Check(VoiceLink.ReadyForLaunch(()=>elapsed==0?2:elapsed<300?4:3,advance) && elapsed==300,
                      "restart waits for previous task to exit");
                elapsed=0;
                Check(!VoiceLink.ReadyForLaunch(()=>4,advance) && elapsed==2000,"busy task has a bounded wait");
                string image=typeof(VoiceLink).Assembly.Location;
                string hash=SkyAccess.Hash(image);
                Check(SkyAccess.Approved(image,new[]{image,hash}),"pinned Desk");
                Check(GrantRenewal.ForThisInstall(image,new[]{image,hash}),"existing grant");
                Check(!GrantRenewal.ForThisInstall(image,new[]{image+".other",hash}) &&
                      !GrantRenewal.ForThisInstall(image,new[]{image,new string('Z',64)}) &&
                      !GrantRenewal.ForThisInstall(image,new string[0]),"unrelated or invalid grant");
                CheckGrantReplacement();
                Check(!SkyAccess.Approved(image,new[]{image,new string('0',64)}) &&
                      !SkyAccess.Approved(image,new[]{image+".old",hash}) &&
                      !SkyAccess.Approved(image,new string[0]),"reject stale grants");
                using(var self=Process.GetCurrentProcess())Check(SkyAccess.Same(image,SkyAccess.Image(self)),"session image");
                foreach(int i in new[]{0,1}){
                    try{using(new VoiceLink(i,i==1,true))return 1;}
                    catch(InvalidOperationException){Check(true,"no task for Codex or fixtures");}
                    using(var p=Process.Start(new ProcessStartInfo(VoiceLink.FileFor(i),"--managed"){UseShellExecute=false}))
                        Check(p.WaitForExit(3000) && p.ExitCode==15,"deny managed launch outside protected path");
                }
                int[] pids=new int[2];
                using(var codex=new VoiceLink(0,true))
                using(var sky=new VoiceLink(1,true)){
                    codex.Start(new VoiceKey(160,0));sky.Start(new VoiceKey(161,0));
                    pids[0]=codex.Id;pids[1]=sky.Id;
                    Check(pids[0]!=pids[1],"separate processes");
                    Check(codex.Status()==1 && sky.Status()==1,"connected");
                    Check(codex.Pause() && codex.Status()==2 && sky.Status()==1,"independent pause");
                    Check(sky.Pause() && sky.Status()==2,"capture pause");
                    Check(codex.Command(1,32,1)==0 && sky.Command(1,68,5)==0,"protected bindings");
                    Check(codex.Status()==2 && sky.Status()==2,"no partial assignment");
                    Check(codex.Set(Shortcuts.Binding("Ctrl+F9")) && sky.Set(Shortcuts.Binding("RightShift")),"resume");
                    Check(codex.Status()==1 && sky.Status()==1,"both resumed");
                    Check(sky.Set(Shortcuts.Binding("F8")) && sky.Status()==1,"Skydive custom key");
                    Check(sky.Set(Shortcuts.Binding("Ctrl+F8")) && sky.Status()==1,"Skydive custom chord");
                    for(int i=0;i<50;i++)Check(codex.Pause() && codex.Set(new VoiceKey(160,0)),"binding stress");
                    Check(sky.DisconnectFixture(),"parent loss");
                    Check(codex.Status()==1,"isolation");
                }
                foreach(int id in pids){
                    try{using(var p=Process.GetProcessById(id))Check(p.HasExited,"module stopped");}
                    catch(ArgumentException){Check(true,"closed");}
                }
                Program.Report("Voice IPC OK {0}, no hooks or UAC",checks);
                return 0;
            }catch(Exception e){Program.Report("Voice fixture failed {0}",e);return 1;}
        }
    }
}
