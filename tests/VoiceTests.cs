using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HarnessPanel {
    static partial class Tests {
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
