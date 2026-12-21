using System;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace HarnessPanel {
    // Direct launches use random pipe names. The fixed task uses a user/session
    // endpoint with mutual process checks and a pinned Desk executable.
    internal sealed class VoiceLink:IDisposable {
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetNamedPipeClientProcessId(SafePipeHandle h,out uint pid);
        readonly NamedPipeServerStream pipe;
        readonly object service=new object();
        internal Action Ended;
        readonly string address;
        readonly bool fixture,managed;
        readonly int index;
        Process child;
        volatile bool closed;
        internal bool Active {get{return !closed && child!=null && pipe.IsConnected;}}
        internal int Id {get{return child==null?0:child.Id;}}
        internal VoiceLink(int i,bool test=false,bool useTask=false){
            if(useTask && (i!=1 || test))throw new InvalidOperationException();
            index=i;fixture=test;managed=useTask;
            address=managed?SkyAccess.Endpoint:Guid.NewGuid().ToString("N");
            SecurityIdentifier user;
            using(var identity=WindowsIdentity.GetCurrent())user=identity.User;
            var acl=new PipeSecurity();
            acl.SetAccessRuleProtection(true,false);
            acl.AddAccessRule(new PipeAccessRule(user,PipeAccessRights.FullControl,AccessControlType.Allow));
            pipe=new NamedPipeServerStream("CodexDesk.Voice."+address,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous,512,512,acl);
        }
        internal static string FileFor(int index){
            return Path.Combine(DeskPaths.AppRoot,"Modules",DeskSettings.Modules[index]+".Voice.exe");
        }
        internal static FileStream CheckedFile(int index){
            string file=FileFor(index);
            DeskPaths.RejectLinks(Path.GetDirectoryName(file));
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || File.Exists(file+".config"))throw new IOException();
            var handle=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            try{
                using(var hash=SHA256.Create()){
                    if(BitConverter.ToString(hash.ComputeHash(handle)).Replace("-","")!=VoiceHashes.Values[index])
                        throw new InvalidDataException();
                }
                return handle;
            }catch{handle.Dispose();throw;}
        }
        internal static bool Legacy(int i){
            string name=i==0?"Codex-Shift-Dictation":"SkyVoiceShift";
            using(var self=Process.GetCurrentProcess()){
                bool found=false;
                foreach(var p in Process.GetProcessesByName(name))using(p){
                    try{if(p.SessionId==self.SessionId)found=true;}catch{found=true;}
                }
                return found;
            }
        }
        internal bool Admin {get;private set;}
        internal static ProcessStartInfo LaunchInfo(int index,bool fixture,bool explicitConsent,string address,int pid){
            if(explicitConsent && (index!=1 || fixture))throw new InvalidOperationException();
            string file=FileFor(index);
            var start=new ProcessStartInfo(file,(fixture?"--fixture ":"--desk ")+pid+" "+address){
                WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=explicitConsent,
                CreateNoWindow=!explicitConsent,WindowStyle=ProcessWindowStyle.Hidden
            };
            if(explicitConsent)start.Verb="runas";
            return start;
        }
        // A retiring task can briefly outlive the previous Desk connection.
        // The scheduler ignores new instances until the old one has exited.
        internal static bool ReadyForLaunch(Func<int> state,Action<int> delay){
            const int queued=2,ready=3,running=4;
            for(int attempt=0;;attempt++){
                int value=state();
                if(value==ready)return true;
                if((value!=running && value!=queued) || attempt>=20)return false;
                delay(100);
            }
        }
        static void StartTask(){
            DeskPaths.RejectLinks(SkyAccess.Folder);
            if(!SkyAccess.Approved(typeof(VoiceLink).Assembly.Location) ||
                SkyAccess.Hash(SkyAccess.Helper)!=VoiceHashes.Values[1])throw new InvalidDataException();
            dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            scheduler.Connect();
            dynamic task=scheduler.GetFolder(@"\").GetTask(SkyAccess.TaskName);
            dynamic definition=task.Definition;
            dynamic actions=definition.Actions;
            if(actions.Count!=1 || actions[1].Type!=0 || !SkyAccess.Same(actions[1].Path,SkyAccess.Helper)
                || actions[1].Arguments!="--managed" || !SkyAccess.Same(actions[1].WorkingDirectory,SkyAccess.Folder)
                || definition.Triggers.Count!=0 || definition.Principal.LogonType!=3 || definition.Principal.RunLevel!=1)
                throw new InvalidDataException();
            if(!ReadyForLaunch(()=>(int)task.State,Thread.Sleep))throw new IOException();
            using(var self=Process.GetCurrentProcess())task.RunEx(null,4,self.SessionId,null);
        }
        internal static VoiceLink Connect(int i,VoiceKey binding,bool explicitConsent){
            if(i==1 && !explicitConsent && File.Exists(SkyAccess.Helper)){
                VoiceLink secured=null;
                try{
                    secured=new VoiceLink(i,false,true);
                    secured.Start(binding);
                    return secured;
                }catch{
                    // Missing, outdated or unavailable grant: keep the normal
                    // listener and the existing manual permission button.
                    if(secured!=null)secured.Dispose();
                }
            }
            var link=new VoiceLink(i);
            try{link.Start(binding,explicitConsent);return link;}
            catch{link.Dispose();throw;}
        }
        internal void Start(VoiceKey key,bool explicitConsent=false){
            if(!fixture && Legacy(index))throw new InvalidOperationException("external");
            int pid;using(var me=Process.GetCurrentProcess())pid=me.Id;
            Admin=explicitConsent || managed;
            using(CheckedFile(index)){
                if(closed)throw new ObjectDisposedException("link");
                var connection=pipe.BeginWaitForConnection(null,null);
                if(managed)StartTask();
                else{
                    child=Process.Start(LaunchInfo(index,fixture,explicitConsent,address,pid));
                    if(child==null)throw new IOException();
                }
                try{
                    int elapsed=0;
                    using(var wait=connection.AsyncWaitHandle){
                        while(!wait.WaitOne(100)){
                            if(closed || ++elapsed>=70)throw new TimeoutException();
                            try{if(child!=null && child.HasExited)throw new IOException();}catch(Win32Exception){}
                        }
                        pipe.EndWaitForConnection(connection);
                    }
                    uint client;
                    if(!GetNamedPipeClientProcessId(pipe.SafePipeHandle,out client))throw new IOException();
                    if(managed){
                        child=Process.GetProcessById((int)client);
                        if(!SkyAccess.Same(SkyAccess.Image(child),SkyAccess.Helper))throw new IOException();
                    }
                    if(client!=child.Id || Read(4000)!=1)throw new IOException();
                    if(!Set(key))throw new IOException();
                    try{
                        child.Exited+=(o,e)=>{var handler=Ended;if(!closed && handler!=null)handler();};
                        child.EnableRaisingEvents=true;
                    }catch(Win32Exception){}

                }catch{Dispose();throw;}
            }
        }
        int Read(int timeout){
            byte[] reply=new byte[1];
            var op=pipe.BeginRead(reply,0,1,null,null);
            using(var signal=op.AsyncWaitHandle){
                if(!signal.WaitOne(timeout))throw new TimeoutException();
                if(pipe.EndRead(op)!=1)throw new IOException();
            }
            return reply[0];
        }
        internal int Command(params byte[] command){
            lock(service){
                if(!Active)return 0;
                try{pipe.Write(command,0,command.Length);return Read(1200);}
                catch{Dispose();return 0;}
            }
        }
        internal bool Set(VoiceKey key){return Command(1,(byte)key.key,(byte)key.mods)==1;}
        internal bool Pause(){return Command(2)==1;}
        internal int Status(){return Command(3);}
        public void Dispose(){
            lock(service){
                if(closed)return;
                closed=true;
                try{if(pipe.IsConnected)pipe.WriteByte(0);}catch{}
                try{pipe.Dispose();}catch{}
                if(child!=null){
                    try{child.WaitForExit(2200);}catch{}
                    child.Dispose();
                }
            }
        }
        // Exercise loss of the parent without ever installing an input handler.
        internal bool DisconnectFixture(){
            if(!fixture)return false;
            pipe.Dispose();return child.WaitForExit(3500);
        }
    }

    internal sealed class VoiceManager:IDisposable {
        readonly VoiceLink[] links=new VoiceLink[2];
        readonly bool[] busy=new bool[2];
        readonly string[] labels={"Выключено","Выключено"};
        readonly DeskSettings settings;
        bool disposed;
        internal Action Update;
        internal bool Busy {get{return busy[0]||busy[1];}}
        internal bool Active(int i){return links[i]!=null && links[i].Active;}
        internal bool Working(int i){return busy[i];}
        internal string Status(int i){return labels[i];}
        internal VoiceManager(DeskSettings prefs){
            settings=prefs;
            for(int i=0;i<2;i++){
                if(VoiceLink.Legacy(i))labels[i]="Внешний модуль";
                else if(prefs.enabled[i])labels[i]="Запуск…";
            }
        }
        void Changed(){if(!disposed && Update!=null)Update();}
        internal bool NeedsPermission{get;private set;}
        internal static bool MayElevate(int i,bool on,bool active,bool needed,bool requested){
            return i==1 && on && active && needed && requested;
        }
        internal async Task<bool> SetEnabled(int i,bool on,bool requestAccess=false){
            if(disposed || busy[i])return false;
            bool elevated=MayElevate(i,on,Active(i),NeedsPermission,requestAccess);
            if(requestAccess && !elevated)return false;
            if(on && Active(i) && !elevated)return true;
            if(i==1)NeedsPermission=false;
            busy[i]=true;labels[i]=on?"Запуск…":"Отключение…";Changed();
            VoiceLink candidate=null;
            try{
                if(!on){
                    var old=links[i];links[i]=null;
                    if(old!=null)await Task.Run(()=>old.Dispose());
                    labels[i]=VoiceLink.Legacy(i)?"Внешний модуль":"Выключено";
                    return true;
                }
                if(VoiceLink.Legacy(i)){labels[i]="Внешний модуль";return false;}
                if(links[i]!=null){
                    var previous=links[i];links[i]=null;
                    await Task.Run(()=>previous.Dispose());
                    if(disposed)return false;
                }
                var binding=Shortcuts.Binding(settings.keys[i]);
                candidate=await Task.Run(()=>VoiceLink.Connect(i,binding,elevated));
                if(disposed)return false;
                links[i]=candidate;candidate=null;labels[i]="Работает";
                var live=links[i];
                var context=SynchronizationContext.Current;
                if(context!=null)live.Ended=()=>context.Post(o=>{
                    if(disposed || links[i]!=live)return;
                    links[i]=null;live.Dispose();if(i==1)NeedsPermission=false;
                    labels[i]="Процесс завершен";Changed();
                },null);
                return true;
            }catch(Win32Exception e){
                labels[i]=e.NativeErrorCode==1223?"Запуск отменен":"Запуск не удался";
            }catch(InvalidOperationException){labels[i]="Внешний модуль";}
             catch(InvalidDataException){labels[i]="Проверь сборку";}
             catch{labels[i]="Ошибка запуска";}
            finally{
                if(candidate!=null)candidate.Dispose();
                busy[i]=false;Changed();
            }
            // Declining UAC must not disable the regular, non-elevated listener.
            if(elevated && !disposed)return await SetEnabled(i,true);
            return false;
        }
        DateTime nextExternalCheck;
        internal async Task Refresh(){
            // Panel visibility needs prompt updates. External handlers rarely change.
            bool checkExternal=DateTime.UtcNow>=nextExternalCheck;
            if(checkExternal)nextExternalCheck=DateTime.UtcNow.AddSeconds(5);
            for(int i=0;i<2 && !disposed;i++){
                var link=links[i];
                if(busy[i])continue;
                if(link==null){
                    if(!checkExternal)continue;
                    string before=labels[i];
                    if(VoiceLink.Legacy(i))labels[i]="Внешний модуль";
                    else if(before=="Внешний модуль")labels[i]="Выключено";
                    if(before!=labels[i])Changed();
                    continue;
                }
                int status=await Task.Run(()=>link.Status());
                if(disposed || link!=links[i] || busy[i])continue;
                string label=status==0?"Процесс завершен":status==2?"Пауза":
                    status==4?"Нет кнопки голоса":status==7?"Проверь приложение":"Работает";
                if(status==0){links[i]=null;link.Dispose();}
                if(i==1 && status==3)label="Ждет панель";
                if(i==1){
                    NeedsPermission=status==8 && !link.Admin;
                    if(status==8)label=NeedsPermission?"Нужен доступ":"Нет доступа";
                    else if(status==11)label="Готов к запуску";
                    else if(status==12)label="Микрофон включен";
                    else if(status==13)label="Микрофон выключен";
                    else if(status==14)label="Ищу кнопку…";
                    else if(status==16)label="Панель свернута";
                }
                if(labels[i]!=label){labels[i]=label;Changed();}
            }
        }
        internal async Task<bool> Suspend(bool pause){
            if(disposed || Busy)return false;
            bool success=true;
            for(int i=0;i<2;i++){
                var link=links[i];if(link==null)continue;
                var binding=Shortcuts.Binding(settings.keys[i]);
                bool ok=await Task.Run(()=>pause?link.Pause():link.Set(binding));
                if(!ok){
                    labels[i]="Связь потеряна";success=false;
                    if(link==links[i]){links[i]=null;link.Dispose();}
                }
            }
            return success && !disposed;
        }
        public void Dispose(){
            disposed=true;
            foreach(var link in links)if(link!=null)link.Dispose();
        }
    }
}
