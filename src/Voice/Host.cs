using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HarnessPanel {
    internal static class VoiceHost {
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle,out uint pid);
        static volatile VoiceKey binding;
        static volatile bool closing;
        internal static int DeskPid;
        internal static bool Privileged;
        internal static VoiceKey Current {get{return binding;}}
        internal static bool Stopped {get{return closing;}}
        internal static readonly ManualResetEvent Changed=new ManualResetEvent(false);
        static readonly AutoResetEvent ready=new AutoResetEvent(false);
        static int state;
        internal static void Report(int code){Interlocked.Exchange(ref state,code);}
        internal static bool External(string name){
            using(var me=Process.GetCurrentProcess()){
                bool found=false;
                foreach(Process p in Process.GetProcessesByName(name))using(p){
                    try{if(p.SessionId==me.SessionId)found=true;}catch{found=true;}
                }
                return found;
            }
        }
        static int Serve(Stream pipe,bool fixture){
            var worker=new Thread(()=>{
                try{if(!fixture)VoiceAction.Start();ready.Set();
                    if(fixture){while(!Stopped){Changed.WaitOne();Changed.Reset();}}
                    else VoiceAction.Run();
                }catch{Report(7);}
                finally{closing=true;ready.Set();try{pipe.Dispose();}catch{}}
            }){IsBackground=true};
            worker.Start();
            try{
                if(!ready.WaitOne(3000) || closing)return 9;
                pipe.WriteByte(1);
                while(!closing){
                    int command=pipe.ReadByte();
                    if(command<0 || command==0)break;
                    if(command==1){
                        int vk=pipe.ReadByte(),mods=pipe.ReadByte();
                        if(!VoiceKey.Allowed(vk,mods)){pipe.WriteByte(0);continue;}
                        binding=new VoiceKey(vk,mods);Changed.Set();pipe.WriteByte(1);
                    }else if(command==2){
                        binding=null;Changed.Set();pipe.WriteByte(1);
                    }else if(command==3){
                        int last=Volatile.Read(ref state);
                        int status=binding==null?2:fixture?last:VoiceAction.ReadState(last);
                        pipe.WriteByte((byte)status);
                    }else return 2;
                }
            }finally{
                binding=null;closing=true;Changed.Set();
                if(!fixture)VoiceAction.SignalStop();
                worker.Join(1600);
            }
            return 0;
        }
        [MTAThread] static int Main(string[] args){
            try{
#if SKY_RENEW
                if(args.Length>0 && args[0]=="--renew-access")return GrantRenewal.Run(args);
#endif
                if(args.Length==1 && args[0]=="--layout-test"){
                    VoiceKey.Validate();VoiceAction.Validate();
                    var layouts=VoiceKey.VerifyLayouts();
                    Console.WriteLine("Shift L/R mappings: RU={0} EN={1}",(layouts&1)!=0,(layouts&2)!=0);
                    return layouts==8?8:0;
                }
                if(args.Length==1 && args[0]=="--probe")return VoiceAction.Probe()?0:1;
                if(args.Length==1 && args[0]=="--self-test"){
                    VoiceKey.Validate();VoiceAction.Validate();return 0;
                }
                bool managed=args.Length==1 && args[0]=="--managed";
                Guid id=Guid.Empty;int pid=0;
                if(!managed && (args.Length!=3 || (args[0]!="--desk" && args[0]!="--fixture")
                    || !int.TryParse(args[1],out pid) || pid<=0 || !Guid.TryParseExact(args[2],"N",out id)))return 2;
                bool fixture=args[0]=="--fixture";
                if(!fixture){
                    using(var identity=WindowsIdentity.GetCurrent())
                        Privileged=new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                    if(Privileged && !VoiceAction.CanElevate)return 15;
                }
                if(managed && (!Privileged || !SkyAccess.Same(typeof(VoiceHost).Assembly.Location,SkyAccess.Helper)))return 15;
                string address=managed?SkyAccess.Endpoint:id.ToString("N");
                using(var pipe=new NamedPipeClientStream(".","CodexDesk.Voice."+address,PipeDirection.InOut,
                    PipeOptions.None,TokenImpersonationLevel.Identification)){
                    pipe.Connect(5000);
                    uint server;
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out server) || (!managed && server!=(uint)pid))return 4;
                    DeskPid=(int)server;
                    using(var panel=Process.GetProcessById(DeskPid)){
                        var image=SkyAccess.Image(panel);
                        var expected=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\CodexDesk.exe"));
                        if(panel.HasExited || !(managed?SkyAccess.Approved(image):SkyAccess.Same(image,expected)))return 3;
                        bool first;
                        string name=fixture?@"Local\CodexDesk.Voice.Fixture."+id.ToString("N"):VoiceAction.Gate;
                        using(var guard=new Mutex(true,name,out first)){
                            if(!first || !fixture && External(VoiceAction.OldProcess))return 16;
                            try{Report(1);return Serve(pipe,fixture);}
                            finally{guard.ReleaseMutex();}
                        }
                    }
                }
            }catch(UnauthorizedAccessException){return 16;}
             catch(IOException){return 0;}
             catch{return 9;}
        }
    }
}
