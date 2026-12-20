using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace HarnessPanel {
    internal sealed class TapGate {
        internal bool Held {get;private set;}
        bool eligible;
        IntPtr owner;
        internal void Down(IntPtr window,bool matches){
            if(Held)return;
            Held=true;eligible=matches && window!=IntPtr.Zero;owner=window;
        }
        internal void Cancel(){eligible=false;}
        internal void Reset(){Held=eligible=false;owner=IntPtr.Zero;}
        internal bool Up(IntPtr window,bool allowed){
            bool ok=Held && eligible && allowed && window==owner;
            Reset();return ok;
        }
    }
    internal static class VoiceAction {
        public const string OldProcess="Codex-Shift-Dictation";
        public const bool CanElevate=false;
        public static string Gate {get{return @"Local\CodexLeftShiftDictation."+Environment.UserName;}}
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id,Hook callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [StructLayout(LayoutKind.Sequential)] struct Keyboard {public uint vk,scan,flags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Sequential)] struct KeyInput {public ushort vk,scan;public uint flags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Sequential)] struct MouseInput {public int x,y;public uint data,flags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Explicit)] struct Union {[FieldOffset(0)]public KeyInput key;[FieldOffset(0)]public MouseInput mouse;}
        [StructLayout(LayoutKind.Sequential)] struct Input {public uint type;public Union data;}
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        [StructLayout(LayoutKind.Sequential)] struct Message{public IntPtr window;public uint id;public UIntPtr wParam;public IntPtr lParam;public uint time;public int x,y;public uint reserved;}
        [DllImport("user32.dll",SetLastError=true)]static extern UIntPtr SetTimer(IntPtr window,UIntPtr id,uint interval,IntPtr callback);
        [DllImport("user32.dll")]static extern bool KillTimer(IntPtr window,UIntPtr id);
        [DllImport("user32.dll",SetLastError=true)]static extern int GetMessage(out Message message,IntPtr window,uint min,uint max);
        [DllImport("user32.dll")]static extern bool TranslateMessage(ref Message message);
        [DllImport("user32.dll")]static extern IntPtr DispatchMessage(ref Message message);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint id,uint message,UIntPtr w,IntPtr l);
        static readonly Hook keys=KeyboardEvent,mouse=MouseEvent;
        static readonly TapGate tap=new TapGate();
        static readonly Stopwatch clock=Stopwatch.StartNew();
        static IntPtr keyboardHook,mouseHook,pending;
        static VoiceKey binding;
        static long released,pressed;
        static int generation,busy;
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        static IntPtr pressedIn;
        static UIntPtr timer;
        static uint threadId;

        static bool CodexWindow(IntPtr window){
            try{
                uint pid;GetWindowThreadProcessId(window,out pid);
                if(pid==0 || pid==VoiceHost.DeskPid)return false;
                using(var p=Process.GetProcessById((int)pid))return ClientWindow.IsCodex(p.MainModule.FileName);
            }catch{return false;}
        }
        static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
        static void Timer(uint interval){
            if(timer!=UIntPtr.Zero)KillTimer(IntPtr.Zero,timer);
            timer=interval==0?UIntPtr.Zero:SetTimer(IntPtr.Zero,UIntPtr.Zero,interval,IntPtr.Zero);
        }
        static void Reset(){
            pending=pressedIn=IntPtr.Zero;tap.Reset();Timer(0);
        }
        static bool Fresh(long age){return age>=0 && age<=300;}
        static IntPtr KeyboardEvent(int code,IntPtr message,IntPtr data){
            try{
                var current=VoiceHost.Current;
                if(current!=binding){Reset();binding=current;}
                if(code>=0 && current!=null && !VoiceHost.Stopped){
                    var e=Marshal.PtrToStructure<Keyboard>(data);
                    if((e.flags&16)==0){
                        int k=VoiceKey.Normalize((int)e.vk,(int)e.scan,(e.flags&1)!=0);
                        bool down=message.ToInt32()==256 || message.ToInt32()==260;
                        if(down)Interlocked.Increment(ref generation);
                        if(down && pending!=IntPtr.Zero)Reset();
                        if(k==current.key){
                            var window=GetForegroundWindow();
                            if(down && !tap.Held){
                                pressed=clock.ElapsedMilliseconds;pressedIn=window;
                                bool valid=CodexWindow(window) && current.Matches(Down,false);
                                tap.Down(window,valid);Timer(50);
                            }else if(!down){
                                bool ok=tap.Up(window,clock.ElapsedMilliseconds-pressed<=650 && current.Matches(Down,true));
                                Timer(0);
                                if(ok){
                                    pending=window;released=clock.ElapsedMilliseconds;Timer(25);
                                }
                            }
                        }else if(down)tap.Cancel();
                    }
                }
            }catch{Reset();}
            return CallNextHookEx(keyboardHook,code,message,data);
        }
        static IntPtr MouseEvent(int code,IntPtr message,IntPtr data){
            if(code>=0){
                int m=message.ToInt32();
                if(m==513 || m==516 || m==519 || m==522 || m==523 || m==526 || m==525){
                    Interlocked.Increment(ref generation);
                    if(tap.Held || pending!=IntPtr.Zero){tap.Cancel();pending=IntPtr.Zero;}
                }
            }
            return CallNextHookEx(mouseHook,code,message,data);
        }
        static Input Key(ushort key,bool up){
            // Physical left Ctrl, left Shift and KeyD. No text, IME or layout changes.
            ushort scan=(ushort)(key==17?0x1d:key==16?0x2a:0x20);
            return new Input{type=1,data=new Union{key=new KeyInput{scan=scan,flags=8u|(up?2u:0u)}}};
        }
        static readonly string[] Buttons={"Dictate","Stop dictation","Диктовать","Остановить диктовку"};
        static readonly string[] Hints={""," (Ctrl+Shift+D)"," (Ctrl+Shift+В)"};
        static bool TargetButton(string name){
            foreach(var text in Buttons)foreach(var hint in Hints)
                if(name==text+hint)return true;
            return false;
        }
        static bool Current(IntPtr window,VoiceKey key,int ticket,long at){
            return ticket==Volatile.Read(ref generation) && !VoiceHost.Stopped && key!=null && key==VoiceHost.Current &&
                clock.ElapsedMilliseconds-at<=850 && window==GetForegroundWindow() &&
                VoiceKey.NothingDown(Down) && CodexWindow(window) && window==GetForegroundWindow() &&
                ticket==Volatile.Read(ref generation);
        }
        // Run UIA off the input thread. Never inspect the editor or invoke a send,
        // cancel, retry, or voice-chat action. A stale gesture is discarded.
        static void InvokeForLayout(IntPtr window,VoiceKey key,int ticket,long at){
            if(Interlocked.CompareExchange(ref busy,1,0)!=0)return;
            ThreadPool.QueueUserWorkItem(_=>{
                try{
                    if(!Current(window,key,ticket,at))return;
                    uint owner;GetWindowThreadProcessId(window,out owner);
                    var root=AutomationElement.FromHandle(window);
                    var names=new List<Condition>();
                    foreach(var name in Buttons)foreach(var hint in Hints)
                        names.Add(new PropertyCondition(AutomationElement.NameProperty,name+hint));
                    var test=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                        new OrCondition(names.ToArray()));
                    var candidates=root.FindAll(TreeScope.Descendants,test);
                    AutomationElement choice=null;
                    foreach(AutomationElement item in candidates){
                        if(item.Current.IsOffscreen || item.Current.ProcessId!=(int)owner)continue;
                        if(choice!=null){VoiceHost.Report(7);return;}
                        choice=item;
                    }
                    if(choice==null){
                        // Some builds do not export accessibility labels. Only fall back
                        // before any invoke, and while the original tap is still fresh.
                        if(Fresh(clock.ElapsedMilliseconds-at) && Current(window,key,ticket,at))Shortcut();
                        else VoiceHost.Report(4);
                        return;
                    }
                    object pattern;
                    if(!choice.TryGetCurrentPattern(InvokePattern.Pattern,out pattern) || !choice.Current.IsEnabled ||
                       choice.Current.IsOffscreen || choice.Current.ProcessId!=(int)owner || !TargetButton(choice.Current.Name)){
                        VoiceHost.Report(4);return;
                    }
                    if(!Current(window,key,ticket,at))return;
                    ((InvokePattern)pattern).Invoke();
                    VoiceHost.Report(1);
                }catch{VoiceHost.Report(7);}
                finally{Interlocked.Exchange(ref busy,0);}
            });
        }
        static void Dispatch(){
            var window=pending;
            if(binding==null || binding!=VoiceHost.Current || VoiceHost.Stopped ||
                !Fresh(clock.ElapsedMilliseconds-released)){Reset();return;}
            if(!VoiceKey.NothingDown(Down))return;
            Reset();
            int ticket=Volatile.Read(ref generation);
            if(window==IntPtr.Zero || !Current(window,binding,ticket,released))return;
            uint owner;
            var layout=GetKeyboardLayout(GetWindowThreadProcessId(window,out owner));
            if(VoiceKey.UseButton(layout))InvokeForLayout(window,binding,ticket,released);
            else if(Volatile.Read(ref busy)==0 && Current(window,binding,ticket,released))Shortcut();
        }
        static void Shortcut(){
            var keys=new[]{Key(17,false),Key(16,false),Key(68,false),Key(68,true),Key(16,true),Key(17,true)};
            uint sent=SendInput(6,keys,Marshal.SizeOf(typeof(Input)));
            if(sent!=6){
                // Only release keys still down from a partially delivered shortcut.
                var cleanup=new List<Input>();
                if(sent==3)cleanup.Add(Key(68,true));
                if(sent>=2&&sent<5)cleanup.Add(Key(16,true));
                if(sent>0)cleanup.Add(Key(17,true));
                if(cleanup.Count>0)SendInput((uint)cleanup.Count,cleanup.ToArray(),Marshal.SizeOf(typeof(Input)));
                VoiceHost.Report(7);return;
            }
            VoiceHost.Report(1);
        }
        internal static int ReadState(int last){return last;}
        internal static bool Probe(){
            bool found=false;
            using(var self=Process.GetCurrentProcess())
            foreach(var name in new[]{"ChatGPT","Codex"})
                foreach(var p in Process.GetProcessesByName(name))using(p){
                    try{if(p.SessionId==self.SessionId && ClientWindow.IsCodex(p.MainModule.FileName))found=true;}catch{}
                }
            return found;
        }
        internal static void Start(){
            threadId=GetCurrentThreadId();
            keyboardHook=SetWindowsHookEx(13,keys,GetModuleHandle(null),0);
            if(keyboardHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            mouseHook=SetWindowsHookEx(14,mouse,GetModuleHandle(null),0);
            if(mouseHook==IntPtr.Zero){UnhookWindowsHookEx(keyboardHook);throw new System.ComponentModel.Win32Exception();}
        }
        internal static void SignalStop(){if(threadId!=0)PostThreadMessage(threadId,0x0012,UIntPtr.Zero,IntPtr.Zero);}
        internal static void Run(){
            try{
                Message msg;
                while(!VoiceHost.Stopped && GetMessage(out msg,IntPtr.Zero,0,0)>0){
                    if(msg.id==0x0113 && timer!=UIntPtr.Zero && msg.wParam==timer){
                        if(binding==null || binding!=VoiceHost.Current)Reset();
                        else if(pending!=IntPtr.Zero)Dispatch();
                        else if(!tap.Held || !Down(binding.key))Reset();
                        else if(GetForegroundWindow()!=pressedIn)tap.Cancel();
                    }
                    TranslateMessage(ref msg);DispatchMessage(ref msg);
                }
            }finally{Reset();UnhookWindowsHookEx(mouseHook);UnhookWindowsHookEx(keyboardHook);}
        }
        internal static void Validate(){
            if(!TargetButton("Диктовать (Ctrl+Shift+В)") ||
               Key(68,true).data.key.scan!=0x20 || Key(68,true).data.key.flags!=10 ||
               Key(17,false).data.key.scan!=0x1d || Key(16,false).data.key.scan!=0x2a ||
               !TargetButton("Диктовать") || !TargetButton("Stop dictation (Ctrl+Shift+D)") ||
               !TargetButton("Остановить диктовку") || TargetButton("Завершить диктовку и отправить") ||
               TargetButton("Finish dictation and send") || TargetButton("Cancel dictation") ||
               TargetButton("Отменить диктовку") || TargetButton("Send"))throw new Exception("layout");
            if(Fresh(-1)||!Fresh(0)||!Fresh(300)||Fresh(301))throw new Exception("expired");
            if(ClientWindow.IsCodex(@"C:\Temp\ChatGPT.exe") || ClientWindow.IsCodex(@"C:\Temp\Codex.exe"))throw new Exception("target");
            var w=new IntPtr(1);var other=new IntPtr(2);
            for(int mask=0;mask<256;mask++){
                var gate=new TapGate();
                gate.Down(w,(mask&3)==0);
                if((mask&4)!=0)gate.Cancel();
                if((mask&8)!=0)gate.Cancel();
                if((mask&16)!=0)gate.Down(w,true);
                if((mask&32)!=0)gate.Reset();
                bool result=gate.Up((mask&64)==0?w:other,(mask&128)==0);
                if(result!=(mask==0 || mask==16) || gate.Held)throw new Exception("tap");
                gate.Down(w,true);
                if(!gate.Up(w,true)||gate.Up(w,true))throw new Exception("repeat");
            }
        }
    }
}
