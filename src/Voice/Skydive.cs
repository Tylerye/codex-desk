using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace HarnessPanel {
    // Adapted from the working v9 handler. Only a short physical tap can initiate
    // UI Automation. There is no remote "invoke" command and no microphone capture.
    internal static class VoiceAction {
        internal const bool CanElevate=true;
        internal const string Gate=@"Local\SkyVoiceShiftV5";
        internal const string OldProcess="SkyVoiceShift";
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr prev,string cls,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int v,int size);
        struct Rect{public int l,t,r,b;}
        static bool Visible(IntPtr h,uint pid){
         int cloaked;uint owner;
         return h!=IntPtr.Zero&&IsWindowVisible(h)&&!IsIconic(h)&&GetWindowThreadProcessId(h,out owner)!=0&&owner==pid&&DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked==0;
        }
        struct Candidate {
         public IntPtr id; public Rect rect;
         public Candidate(IntPtr id,Rect r){this.id=id;rect=r;}
        }
        static System.Collections.Generic.IEnumerable<Candidate> Windows(uint pid,string cls){
         IntPtr h=IntPtr.Zero;
         for(int i=0;i<256;i++){
          h=FindWindowEx(IntPtr.Zero,h,cls,null);
          if(h==IntPtr.Zero)yield break;
          Rect r;
          if(Visible(h,pid)&&GetWindowRect(h,out r)&&r.r>r.l&&r.b>r.t)yield return new Candidate(h,r);
         }
        }
        static IntPtr SelectPanel(System.Collections.Generic.IEnumerable<Candidate> overlays,System.Collections.Generic.IEnumerable<Candidate> hosts){
         foreach(var overlay in overlays){
          if(overlay.id==IntPtr.Zero)continue;
          Rect a=overlay.rect;
          foreach(var host in hosts){
           Rect b=host.rect;
           if(host.id!=IntPtr.Zero&&b.l<=a.l&&b.r>=a.r&&b.t<=a.t+10&&b.b>=a.b-10&&b.b-b.t>=a.b-a.t)return host.id;
          }
         }
         return IntPtr.Zero;
        }
        static IntPtr Panel(uint pid){
         return SelectPanel(Windows(pid,"OpenAI.Skydive.Overlay"),Windows(pid,"WinUIDesktopWin32WindowClass"));
        }
        static bool PanelTests(){
         var hidden=new Candidate();
         var overlay=new Candidate(new IntPtr(1),new Rect{l=817,t=-5,r=1103,b=77});
         var other=new Candidate(new IntPtr(2),new Rect{l=0,t=770,r=48,b=820});
         var host=new Candidate(new IntPtr(3),new Rect{l=0,t=-8,r=1920,b=232});
         var hosts=new[]{hidden,other,host};
         return SelectPanel(new[]{hidden,overlay,hidden,hidden},hosts)==host.id
           &&SelectPanel(new[]{other,overlay},new[]{host})==host.id
           &&SelectPanel(new[]{hidden,hidden},hosts)==IntPtr.Zero
           &&SelectPanel(new[]{overlay},new[]{hidden})==IntPtr.Zero
           &&SelectPanel(new Candidate[0],hosts)==IntPtr.Zero
           &&SelectPanel(new[]{overlay},new[]{host})==host.id;
        }
        static bool Down(int k){return GetAsyncKeyState(k)<0;}
        static bool Accept(bool chord,long ms,bool sameFocus,bool samePanel){
         return !chord&&ms>=0&&ms<=650&&sameFocus&&samePanel;
        }
        static bool Speak(string n){
         return n=="Speak to Skydive" || n=="Поговорить со Skydive" || n=="Говорить со Skydive";
        }
        static int ActionFor(string n){
         if(n==null)return 0;
         if(n.EndsWith(" (Ctrl+D)",StringComparison.Ordinal) || n.EndsWith(" (Ctrl+В)",StringComparison.Ordinal))
            n=n.Substring(0,n.Length-9);
         if(Speak(n))return 5;
         if(n=="Mute microphone" || n=="Выключить микрофон" || n=="Отключить микрофон")return 12;
         if(n=="Unmute microphone" || n=="Включить микрофон")return 13;
         return 0;
        }
        static bool Fresh(long age,bool revealed=false){return age>=0&&age<=(revealed?900:450);}
        const int Expand=16, Composer=17;
        static int RevealFor(string name){
            if(name=="Expand voice input" || name=="Развернуть голосовой ввод")return Expand;
            if(name=="Control computer" || name=="Управлять компьютером")return Composer;
            return 0;
        }
        // Never turn a toggle into a new voice session if the task ends during expansion.
        static int NextAction(int action,int stage){
            if(stage==Expand && action==Composer)return Composer;
            // The WinUI tree can briefly contain disabled, duplicate or stale controls.
            if(stage!=0 && action!=12 && action!=13)return 0;
            return action;
        }
        // Expanding the pill can activate a different window. UIA stays pinned to the
        // original visible host. No keystroke is ever sent to the foreground window.
        static bool FocusAllowed(IntPtr now,IntPtr focus,IntPtr panel,bool revealed){
            return revealed || now==focus || now==panel;
        }
        static bool CanStart(long sinceLast){return sinceLast>=220;}
        static int Merge(int current,int candidate){
         if(current==0)return candidate;
         // A transitional panel can expose both mute and unmute. Never guess.
         if(current==candidate||(current>=12&&candidate>=12))return -1;
         return Math.Max(current,candidate);
        }
        static int FindButton(uint pid,IntPtr panel,out AutomationElement chosen,out object pattern){
          var root=AutomationElement.FromHandle(panel);
          var buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
          chosen=null;pattern=null;
          int action=0;
          bool mic=false;
          AutomationElement expand=null,composer=null;
          int expands=0,composers=0;
          foreach(AutomationElement b in buttons){
           if(b.Current.ProcessId!=(int)pid||b.Current.IsOffscreen)continue;
           var n=b.Current.Name??"";
           int candidate=ActionFor(n);
           if(candidate==0){
            if(RevealFor(n)==Expand){expand=b;expands++;}
            if(RevealFor(n)==Composer){composer=b;composers++;}
            if(n.IndexOf("microphone",StringComparison.OrdinalIgnoreCase)>=0 || n.IndexOf("микрофон",StringComparison.OrdinalIgnoreCase)>=0)mic=true;
            continue;
           }
           if(Merge(action,candidate)<0)return 7;
           if(candidate>action){action=candidate;chosen=b;}
          }
          if(mic&&action<12)return 15;
          if(action==0 && (expands!=0 || composers!=0)){
           if(expands>1 || (expands==0 && composers>1))return 7;
           action=expands==1?Expand:Composer;
           chosen=expands==1?expand:composer;
          }
          if(chosen!=null){
           if(!chosen.Current.IsEnabled||chosen.Current.IsOffscreen)return 9;
           if(!chosen.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))return 4;
           return action;
          }
          return 0;
        }
        // Read-only UIA probe. Never invoke a button from a status request.
        static int inspecting,observed,probeEpoch;
        static readonly object probeLock=new object();
        static long nextProbe;
        static IntPtr inspectedPanel;
        static uint inspectedPid;
        static int ButtonStatus(uint pid,IntPtr panel){
            if(inspectedPanel!=panel || inspectedPid!=pid){
                Interlocked.Increment(ref probeEpoch);
                inspectedPanel=panel;inspectedPid=pid;observed=0;nextProbe=0;
            }
            if(DateTime.UtcNow.Ticks>=Interlocked.Read(ref nextProbe) && Interlocked.CompareExchange(ref inspecting,1,0)==0){
                int epoch=Volatile.Read(ref probeEpoch);
                Interlocked.Exchange(ref nextProbe,DateTime.UtcNow.AddSeconds(3).Ticks);
                ThreadPool.QueueUserWorkItem(_=>{
                    int result=0;
                    try{
                        AutomationElement chosen;object pattern;
                        if(!VoiceHost.Stopped && Panel(pid)==panel && IsSkydive(pid))
                            result=FindButton(pid,panel,out chosen,out pattern);
                    }catch{}
                    lock(probeLock)if(epoch==Volatile.Read(ref probeEpoch) && inspectedPanel==panel && inspectedPid==pid)
                        Volatile.Write(ref observed,result==5?11:result==12||result==13?result:
                            result==Expand||result==Composer?Expand:4);
                    Volatile.Write(ref inspecting,0);
                });
            }
            int status=Volatile.Read(ref observed);
            return status==0?14:status;
        }
        static int InvokeVoice(uint pid,IntPtr panel,IntPtr focus,Stopwatch age,VoiceKey binding){

         int stage=0;
         bool revealed=false;
         while(Fresh(age.ElapsedMilliseconds,revealed)){
          if(VoiceHost.Stopped || binding!=VoiceHost.Current || !VoiceKey.NothingDown(Down))return 7;
          var current=Panel(pid);
          if(revealed){
           if(current==IntPtr.Zero){Thread.Sleep(25);continue;}
           if(!SameSession(pid,CurrentOwner()))return 7;
          }
          if(current!=panel)return 7;
          var fg=GetForegroundWindow();
          if(revealed && fg==IntPtr.Zero){Thread.Sleep(25);continue;}
          if(!FocusAllowed(fg,focus,panel,revealed))return 7;
          AutomationElement chosen;object pattern;
          int action;
          try{action=NextAction(FindButton(pid,panel,out chosen,out pattern),stage);}
          catch(ElementNotAvailableException){if(!revealed)throw;Thread.Sleep(25);continue;}
          bool reveal=action==Expand || action==Composer;
          if(!reveal && action!=0 && action!=5 && action!=12 && action!=13)return action;
          if(action!=0){
           if(!StillValid(binding,focus,panel,pid,age,revealed))return 7;
           var now=GetForegroundWindow();
           if(!FocusAllowed(now,focus,panel,revealed))return 7;
           if(!chosen.Current.IsEnabled||chosen.Current.IsOffscreen||chosen.Current.ProcessId!=(int)pid||
              (reveal?RevealFor(chosen.Current.Name):ActionFor(chosen.Current.Name))!=action||
              !StillValid(binding,focus,panel,pid,age,revealed))return 7;
           if(!Fresh(age.ElapsedMilliseconds,revealed))return 18;
           ((InvokePattern)pattern).Invoke();
           if(reveal){
            stage=action;
            revealed=true;
            Thread.Sleep(30);
            continue;
           }
           if(action==5&&now==panel)return focus==panel?10:6;
           return action;
          }
          Thread.Sleep(35);
         }
         return 4;
        }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid,out uint session);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,uint flags,System.Text.StringBuilder path,ref int size);
        static readonly string store=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "WindowsApps","OpenAI.Codex_");
        static bool TrustedPanel(string path){
            const string tail=@"__2p2nqsd0c76g0\app\resources\skydive\Skydive.exe";
            return path.StartsWith(store,StringComparison.OrdinalIgnoreCase) && path.EndsWith(tail,StringComparison.OrdinalIgnoreCase)
                && path.IndexOf('\\',store.Length)==path.Length-tail.Length+tail.IndexOf('\\');
        }
        static bool IsSkydive(uint id){
         uint sid;
         if(!ProcessIdToSessionId(id,out sid)||sid!=(uint)sessionId)return false;
         var handle=OpenProcess(0x1000,false,id);
         if(handle==IntPtr.Zero)return false;
         try{
          int n=1024;
          var path=new System.Text.StringBuilder(n);
          return QueryFullProcessImageName(handle,0,path,ref n)&&
           (VoiceHost.Privileged?TrustedPanel(path.ToString()):path.ToString().EndsWith(@"\Skydive.exe",StringComparison.OrdinalIgnoreCase));
         }finally{CloseHandle(handle);}
        }

        static uint CurrentOwner(){
         // Skip process enumeration entirely when the panel is hidden.
         IntPtr overlay=IntPtr.Zero;
         for(int i=0;i<256;i++){
          overlay=FindWindowEx(IntPtr.Zero,overlay,"OpenAI.Skydive.Overlay",null);
          if(overlay==IntPtr.Zero)break;
          uint pid;GetWindowThreadProcessId(overlay,out pid);
          if(pid==0||!Visible(overlay,pid))continue;
          if(IsSkydive(pid))return pid;
         }
         return 0;
        }
        static int sessionId;
        static bool SameSession(uint first,uint second){return first!=0&&first==second;}
        static int Tests(){
         const string package=@"1.2.3.4_x64__2p2nqsd0c76g0\app\resources\skydive\Skydive.exe";
         if(!TrustedPanel(store+package)||TrustedPanel(store+@"fake\"+package)||
            TrustedPanel("other"+package)||TrustedPanel(store+package+".exe"))return 5;
         if(!NeedsAccess(8192,12288) || NeedsAccess(12288,12288) || NeedsAccess(8192,8192) ||
               NeedsAccess(12288,8192) || !NeedsAccess(8192,-1) || !NeedsAccess(-1,12288))return 4;
         if(Fresh(-1)||!Fresh(0)||!Fresh(450)||Fresh(451)||CanStart(219)||!CanStart(220)||
            Merge(12,13)!=-1||Merge(13,12)!=-1||Merge(12,12)!=-1||Merge(5,5)!=-1||
            Merge(5,12)!=12||Merge(13,5)!=13||Merge(0,5)!=5||ActionFor(null)!=0||
            !Accept(false,650,true,true)||Accept(false,651,true,true)||Accept(false,-1,true,true)||
            ActionFor("Stop Skydive")!=0||ActionFor("Mute microphone now")!=0||ActionFor("Send message")!=0)return 3;
         if(ActionFor("Mute microphone (Ctrl+D)")!=12||ActionFor("Unmute microphone (Ctrl+D)")!=13||
            ActionFor("Mute microphone")!=12||ActionFor("Unmute microphone")!=13||
            ActionFor("Stop")!=0||ActionFor("Send")!=0||ActionFor("Speak to Skydive")!=5||
            SameSession(2,3)||SameSession(0,0)||!SameSession(3,3))return 2;
         if(RevealFor("Развернуть голосовой ввод")!=Expand || RevealFor("Управлять компьютером")!=Composer ||
            RevealFor("Try for free")!=0 || RevealFor("Управлять компьютером сейчас")!=0)return 6;
         if(!PanelTests()||!Accept(false,100,true,true)||Accept(true,100,true,true)||Accept(false,100,false,true)||
            Accept(false,100,true,false)||Accept(false,900,true,true)||!Speak("Speak to Skydive")||
            ActionFor("Speak to Skydive (Ctrl+D)")!=5 || ActionFor("Поговорить со Skydive (Ctrl+В)")!=5 ||
            ActionFor("Выключить микрофон")!=12 || ActionFor("Включить микрофон")!=13 || ActionFor("Отправить")!=0||Speak("Send")||Speak("Stop")||Speak(""))return 1;
         return 0;
        }
        static bool StillValid(VoiceKey key,IntPtr focus,IntPtr panel,uint pid,Stopwatch age,bool revealed=false){
            IntPtr now=GetForegroundWindow();
            return !VoiceHost.Stopped && key==VoiceHost.Current && FocusAllowed(now,focus,panel,revealed) &&
                Fresh(age.ElapsedMilliseconds,revealed) && SameSession(pid,CurrentOwner()) && Panel(pid)==panel &&
                VoiceKey.NothingDown(Down);
        }
        // Check only the integrity of the already validated panel owner. The
        // unprivileged handler stays connected while waiting for a user decision.
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p,uint access,out IntPtr token);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr t,int kind,IntPtr value,int size,out int len);
        [DllImport("advapi32.dll")] static extern bool IsValidSid(IntPtr sid);
        [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
        [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid,uint index);
        // TokenElevation can be zero even for a high-integrity Skydive panel.
        // Compare mandatory integrity labels instead of administrator membership.
        static int Integrity(uint id){
            var process=OpenProcess(0x1000,false,id);
            if(process==IntPtr.Zero)return -1;
            IntPtr token=IntPtr.Zero,buffer=IntPtr.Zero;
            try{
                int length;
                if(!OpenProcessToken(process,8,out token))return -1;
                buffer=Marshal.AllocHGlobal(256);
                if(!GetTokenInformation(token,25,buffer,256,out length) || length<IntPtr.Size)return -1;
                var sid=Marshal.ReadIntPtr(buffer);
                if(sid==IntPtr.Zero || !IsValidSid(sid))return -1;
                byte count=Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                return count==0?-1:Marshal.ReadInt32(GetSidSubAuthority(sid,(uint)count-1));
            }finally{
                if(buffer!=IntPtr.Zero)Marshal.FreeHGlobal(buffer);
                if(token!=IntPtr.Zero)CloseHandle(token);
                CloseHandle(process);
            }
        }
        static int ownLevel;
        static bool NeedsAccess(int local,int target){return local<0 || target<0 || target>local;}
        static bool Higher(uint owner){return NeedsAccess(ownLevel,Integrity(owner));}
        static volatile uint blockedOwner;
        internal static bool Probe(){
            Start();return HasVisiblePanel();
        }
        static bool HasVisiblePanel(){
            uint pid=CurrentOwner();
            return pid!=0 && Panel(pid)!=IntPtr.Zero;
        }
        internal static int ReadState(int last){
            try{
                uint pid=CurrentOwner();
                var panel=pid==0?IntPtr.Zero:Panel(pid);
                if(panel==IntPtr.Zero){
                    inspectedPanel=IntPtr.Zero;
                    // Opening Desk can hide the overlay. Keep the permission action
                    // available for that same running client until it exits.
                    uint previous=blockedOwner;
                    if(previous!=0 && IsSkydive(previous) && Higher(previous))return 8;
                    blockedOwner=0;return 3;
                }
                if(Higher(pid)){blockedOwner=pid;return 8;}
                blockedOwner=0;
                return ButtonStatus(pid,panel);
            }catch{return 3;}
        }
        internal static void Start(){
            using(var p=Process.GetCurrentProcess()){
                sessionId=p.SessionId;ownLevel=Integrity((uint)p.Id);
            }
        }
        internal static void SignalStop(){VoiceHost.Changed.Set();}
        internal static void Run(){
            var sw=Stopwatch.StartNew();
            long start=0,last=-1000;
            VoiceKey binding=null;
            bool held=false,blocked=true;
            IntPtr window=IntPtr.Zero,focus=IntPtr.Zero;
            uint pid=0;
            while(!VoiceHost.Stopped){
                VoiceHost.Changed.Reset();
                var key=VoiceHost.Current;
                if(key!=binding){
                    binding=key;blocked=true;held=binding!=null && Down(binding.key);
                    window=IntPtr.Zero;VoiceHost.Report(1);
                }
                if(binding==null){
                    if(!VoiceHost.Stopped)VoiceHost.Changed.WaitOne(500);
                    continue;
                }
                bool now=Down(binding.key);
                try{
                    if(now && !held){
                        start=sw.ElapsedMilliseconds;
                        focus=GetForegroundWindow();
                        uint fg;
                        GetWindowThreadProcessId(focus,out fg);
                        blocked=fg==0 || !binding.Matches(Down,false);
                        pid=blocked?0:CurrentOwner();
                        window=pid==0?IntPtr.Zero:Panel(pid);
                        if(!blocked && window==IntPtr.Zero)VoiceHost.Report(3);
                        else if(window!=IntPtr.Zero && Higher(pid)){blockedOwner=pid;blocked=true;VoiceHost.Report(8);}
                    }
                    if((now || held) && window!=IntPtr.Zero && !blocked)
                        blocked=GetForegroundWindow()!=focus || sw.ElapsedMilliseconds-start>650 || !binding.Matches(Down,true);
                    if(!now && held && window!=IntPtr.Zero &&
                        Accept(blocked,sw.ElapsedMilliseconds-start,GetForegroundWindow()==focus,Panel(pid)==window) &&
                        CanStart(sw.ElapsedMilliseconds-last)){
                        var age=Stopwatch.StartNew();
                        while(!VoiceKey.NothingDown(Down) && age.ElapsedMilliseconds<220 && VoiceHost.Current==binding){
                            if(Down(binding.key) || !binding.Matches(Down,true)){blocked=true;break;}
                            Thread.Sleep(10);
                        }
                        if(!blocked && StillValid(binding,focus,window,pid,age)){
                            int result=InvokeVoice(pid,window,focus,age,binding);
                            if(result==5 || result==10 || result==12 || result==13 || result==6){
                                last=sw.ElapsedMilliseconds;VoiceHost.Report(1);
                            }else if(result==4 || result==15 || result==9)VoiceHost.Report(4);
                            lock(probeLock){
                                Interlocked.Increment(ref probeEpoch);
                                Volatile.Write(ref observed,0);
                                Interlocked.Exchange(ref nextProbe,DateTime.UtcNow.AddMilliseconds(100).Ticks);
                            }
                        }
                    }
                }catch{blocked=true;VoiceHost.Report(7);}
                held=now;
                VoiceHost.Changed.WaitOne(10);
            }
        }
        internal static void Validate(){
            if(Tests()!=0)throw new Exception("Sky voice");
            foreach(int toggle in new[]{12,13}){
                int stage=0,invocations=0;
                foreach(int found in new[]{Expand,Expand,9,7,Composer,Composer,0,5,toggle}){
                    int action=NextAction(found,stage);
                    if(action==Expand || action==Composer){stage=action;invocations++;}
                    else if(action!=0 && action!=toggle)throw new Exception("Unexpected transition");
                }
                if(invocations!=2 || stage!=Composer || NextAction(toggle,stage)!=toggle)
                    throw new Exception("Repeated expansion");
            }
            if(Fresh(451) || !Fresh(451,true) || !Fresh(900,true) || Fresh(901,true))
                throw new Exception("Expansion timeout");
            for(int code=0;code<=18;code++){
                int toggle=code==12||code==13?code:0;
                if(NextAction(code,Composer)!=toggle || NextAction(code,Expand)!=(code==Composer?Composer:toggle))
                    throw new Exception("Toggle only");
            }
            var other=new IntPtr(3);var focus=new IntPtr(1);var panel=new IntPtr(2);
            if(FocusAllowed(other,focus,panel,false) || !FocusAllowed(other,focus,panel,true))
                throw new Exception("Focus after expansion");
            foreach(string label in new[]{"Expand voice input","Control computer"}){
                int reveal=RevealFor(label);
                if(reveal==0 || NextAction(reveal,0)!=reveal || NextAction(reveal,reveal)!=0 ||
                   NextAction(5,reveal)!=0 || NextAction(12,reveal)!=12 || NextAction(13,reveal)!=13)
                    throw new Exception("Collapsed voice toggle");
            }
            if(RevealFor("Stop Skydive")!=0 || RevealFor("Send")!=0 || RevealFor("Working")!=0 ||
               RevealFor("Control computer now")!=0 || NextAction(5,0)!=5)
                throw new Exception("Unexpected voice action");
            for(int ms=-1;ms<=751;ms++)for(int mask=0;mask<16;mask++){
                bool ok=Accept((mask&1)!=0,ms,(mask&2)==0,(mask&4)==0);
                if(ok!=((mask&7)==0 && ms>=0 && ms<=650))throw new Exception("Tap duration");
                if((mask&8)!=0 && Fresh(ms)!=(ms>=0 && ms<=450))throw new Exception("Too late");
            }
        }
    }
}
