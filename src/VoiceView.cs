using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HarnessPanel {
    // Read-only health markers contain no identity, input or microphone state.
    internal sealed class VoiceDiagnostics:IDisposable {
        readonly EventWaitHandle[] events=new EventWaitHandle[2];
        static string Name(int i){return @"Local\CodexDesk.Voice.Ready.1."+i;}
        public VoiceDiagnostics(){
            for(int i=0;i<2;i++)events[i]=new EventWaitHandle(false,EventResetMode.ManualReset,Name(i));
        }
        public void Set(int i,bool value){
            if(value)events[i].Set();else events[i].Reset();
        }
        public void Dispose(){foreach(var e in events){e.Reset();e.Dispose();}}
        public static int Check(){
            int count=0;
            for(int i=0;i<2;i++){
                bool active=false;
                EventWaitHandle e;
                if(EventWaitHandle.TryOpenExisting(Name(i),out e))using(e)active=e.WaitOne(0);
                bool external=VoiceLink.Legacy(i);
                if(active && !external)count++;
                Program.Report("{0} Connected={1} External={2}",DeskSettings.Modules[i],active,external);
            }
            return count==2?0:1;
        }
    }
    partial class Pulse {
        VoiceManager voiceManager;
        VoiceDiagnostics voiceHealth;
        DispatcherTimer voiceTimer;
        readonly TextBlock[] voiceLabels=new TextBlock[2];
        readonly Action<bool>[] setSwitch=new Action<bool>[2];
        bool changingKeys,pollingVoice;
        void InitVoice(){
            voiceManager=new VoiceManager(settings);
            voiceHealth=new VoiceDiagnostics();
            voiceManager.Update=RefreshVoiceView;
            voiceTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(750)};
            voiceTimer.Tick+=(o,e)=>CheckVoiceStatus();
        }
        bool VoiceVisible(){return state.page==Screen.Welcome && state.identity.New ||
            state.page==Screen.Settings && settings.IsOpen(SettingsSection.Voice);}
        void ResumeVoiceStatus(){
            if(!inTray && voiceTimer!=null && VoiceVisible() &&
                WindowState==WindowState.Normal){voiceTimer.Start();CheckVoiceStatus();}
        }
        async void CheckVoiceStatus(){
            if(pollingVoice || changingKeys || closed || !VoiceVisible() || WindowState!=WindowState.Normal)return;
            pollingVoice=true;
            try{await voiceManager.Refresh();}catch{}finally{pollingVoice=false;}
        }
        TextBlock skyHint;
        internal static string SkyHelp(string status){
            switch(status){
                case "Ждет панель":return "Открой Skydive и один раз коротко нажми назначенную клавишу";
                case "Нет кнопки голоса":return "Открой Skydive и заверши знакомство с приложением, если оно еще на экране";
                case "Нужен доступ":return "Разреши доступ к Skydive кнопкой выше и снова открой панель";
                case "Нет доступа":return "Проверь доступ к панели Skydive и перезапусти модуль";
                case "Панель свернута":return "Коротко нажми клавишу, чтобы раскрыть панель и переключить микрофон";
                case "Процесс завершен":return "Выключи и снова включи диктовку Skydive";
                default:return "Коротко нажми клавишу в чате Codex или в открытой панели Skydive";
            }
        }
        void SetSkyHint(string status){
            if(skyHint==null)return;
            var message=SkyHelp(status);
            if(skyHint.Text!=message)skyHint.Text=message;
        }
        void RefreshVoiceView(){
            if(demo || closed || voiceManager==null)return;
            for(int i=0;i<2;i++){
                bool active=voiceManager.Active(i);
                bool needsAccess=i==1 && voiceManager.NeedsPermission;
                if(voiceHealth!=null)voiceHealth.Set(i,active);
                if(!VoiceVisible() || !controls.ContainsKey("voice:"+i))continue;
                string label=voiceManager.Status(i);
                voiceLabels[i].Text=label;Hint(voiceLabels[i],label);
                var toggle=controls["voice:"+i];
                if(setSwitch[i]!=null && !voiceManager.Working(i))setSwitch[i](active);
                bool available=label!="Внешний модуль" && !voiceManager.Working(i) && !changingKeys;
                toggle.IsEnabled=available;
                toggle.Opacity=available?1:.63;
                if(controls.ContainsKey("bind:"+i))controls["bind:"+i].IsEnabled=available && !voiceManager.Busy;
                if(i==1 && controls.ContainsKey("skyAllow")){
                    var grant=controls["skyAllow"];
                    var before=grant.Visibility;
                    var previous=skyHint==null?null:skyHint.Text;SetSkyHint(label);
                    grant.Visibility=needsAccess?Visibility.Visible:Visibility.Collapsed;
                    grant.IsEnabled=available && !voiceManager.Busy;
                    if((before!=grant.Visibility || skyHint!=null && previous!=skyHint.Text) && middle.Children.Count>0 && IsLoaded)ResizePanel();
                }
                Hint(toggle,label=="Внешний модуль"?"Сначала закрой прежний обработчик":active?"Выключить диктовку":
                    i==1?"Включить диктовку Skydive":"Включить диктовку в Codex");
            }
        }
        async void StartVoice(){
            if(settings.enabled[0])await SetVoice(0,true);
            // Resume can reuse a configured task. Only the settings control can show UAC.
            if(!closed && settings.enabled[1])await SetVoice(1,true);
        }
        async void VoiceChange(int i,bool value){
            if(demo){
                settings.enabled[i]=value;voiceLabels[i].Text=value?"Включено":"Выключено";
                if(i==1){SetSkyHint(value?"Ждет панель":"Выключено");ResizePanel();}
                SaveSoon();return;
            }
            await SetVoice(i,value);
        }
        async void GrantSkyAccess(){
            if(demo || closed || !VoiceVisible() || !voiceManager.NeedsPermission ||
                changingKeys || installing || voiceManager.Busy)return;
            await SetVoice(1,true,true);
        }
        async Task SetVoice(int i,bool value,bool requestAccess=false){
            try{
                bool ok=await voiceManager.SetEnabled(i,value,requestAccess);
                if(closed)return;
                if(ok){
                    settings.enabled[i]=value;
                    SaveNow();
                }
                await voiceManager.Refresh();
            }catch{
                if(!closed && state.page==Screen.Settings)Stage("Не удалось изменить состояние модуля");
            }finally{if(!closed)RefreshVoiceView();}
        }
        void EndVoice(){
            if(voiceManager==null)return;
            voiceTimer.Stop();
            voiceManager.Update=null;
            voiceManager.Dispose();
            voiceHealth.Dispose();voiceHealth=null;
        }
    }
}
