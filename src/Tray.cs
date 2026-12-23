using System;
using System.Linq;
using System.Windows;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace HarnessPanel {
partial class Pulse {
    Forms.NotifyIcon tray;
    Forms.ContextMenuStrip trayMenu;
    Drawing.Icon trayImage;
    bool inTray;
    string trayError;
    internal bool exitRequested,startHidden;
    internal static bool ShouldHide(bool ready,bool exiting,bool patching,bool optOut){
        return ready && !exiting && !patching && !optOut;
    }
    void SetTrayImage(byte[] bytes){
        try{
            using(var stream=new System.IO.MemoryStream(bytes))
            using(var icon=new Drawing.Icon(stream,32,32)){
                var next=(Drawing.Icon)icon.Clone();
                if(tray!=null)tray.Icon=next;
                if(trayImage!=null)trayImage.Dispose();
                trayImage=next;
            }
        }catch(ArgumentException){}
    }
    void InitTray(){
        if(snapshotMode || tray!=null)return;
        try{
            trayMenu=new Forms.ContextMenuStrip();
            trayMenu.Opening+=(o,e)=>{BuildTrayMenu(trayMenu);e.Cancel=false;};
            tray=new Forms.NotifyIcon{Text="Codex Desk",Icon=trayImage??Drawing.SystemIcons.Application,ContextMenuStrip=trayMenu};
            tray.MouseClick+=(o,e)=>{
                if(e.Button!=Forms.MouseButtons.Left || closed)return;
                if(inTray || !IsVisible || WindowState==WindowState.Minimized)RestoreDesk();
                else HideDesk();
            };
            tray.BalloonTipClicked+=(o,e)=>RestoreDesk();
            tray.MouseMove+=(o,e)=>UpdateTray();
            UpdateTray();tray.Visible=true;
        }catch{
            DisposeTray();
            state.notice="Трей недоступен — окно останется на панели задач";
        }
    }
    void DisposeTray(){
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
        if(trayImage!=null){trayImage.Dispose();trayImage=null;}
    }
    internal string TrayText(DateTime now){
        var s=state.identity.Connected?state.Current:null;
        if(s==null || s.id!=state.identity.active)return "Codex Desk";
        string text=(demo?"Desk Демо  ":"Codex Desk  ")+(s.DisplayPlan??"Текущий");
        foreach(bool weekly in new[]{false,true}){
            DateTime? at,reset;
            var value=QuotaTotals.Reading(s,state.data,weekly,now,state.refreshFloor,out at,out reset);
            if(value.HasValue)
                text+=(weekly?(s.Monthly?"  Мес ":"  7 д "):"  5 ч ")+value.Value.ToString("0.#",Art.Ru)+"%";
        }
        return text.Length<=63?text:text.Substring(0,63);
    }
    void UpdateTray(){
        if(tray==null || closed)return;
        var text=TrayText(DateTime.UtcNow);
        if(tray.Text!=text)tray.Text=text;
    }
    static Forms.ToolStripMenuItem MenuAction(Forms.ToolStripItemCollection items,string label,Action action,bool enabled){
        var item=new Forms.ToolStripMenuItem(label.Replace("&","&&")){Enabled=enabled};
        if(action!=null)item.Click+=(o,e)=>action();
        items.Add(item);return item;
    }
    bool TrayNavigation {
        get{return !closed && !exitRequested && !changingKeys && !installing && !downloading &&
            !state.Locked && picker==null && (state.page==Screen.Home || state.page==Screen.Accounts ||
            state.page==Screen.Settings || state.page==Screen.Welcome);}
    }
    void TraySettings(bool update){
        if(!TrayNavigation)return;
        RestoreDesk();
        if(update)settings.Expanded|=SettingsSection.Startup;
        if(state.page!=Screen.Settings)OpenSettings();else Draw();
        if(update){
            controls["release"].BringIntoView();
            if(!checking)Click("release");
        }
    }
    internal void BuildTrayMenu(Forms.ContextMenuStrip menu){
        var items=menu.Items;
        while(items.Count>0)items[0].Dispose();
        bool nav=TrayNavigation,idle=nav && state.working==Operation.None && state.identity.Connected;
        MenuAction(items,TrayText(DateTime.UtcNow),null,false);
        MenuAction(items,demo?"Открыть демо":"Открыть Codex Desk",RestoreDesk,true);
        if(tour){
            var scenarios=MenuAction(items,"Сценарии демо",null,nav && !state.Locked);
            foreach(var example in new[]{new[]{"one","1 профиль"},new[]{"many","24 профиля"},new[]{"capacity","100 профилей"},
                new[]{"tour","Низкий лимит"},new[]{"loggedout","Выход из Codex"},
                new[]{"saved","Разные аккаунты"},new[]{"conflict","Разные версии входа"},new[]{"failed","Сбой обновления"},new[]{"first-failure","Сбой при запуске"}}){
                string mode=example[0];
                MenuAction(scenarios.DropDownItems,example[1],()=>{
                    if(!TrayNavigation || state.working!=Operation.None)return;
                    RestoreDesk();hiddenOwner=Guid.Empty;
                    bool advice=settings.suggestProfile;
                    Scenario(mode);settings.suggestProfile=advice;
                    Draw();UpdateTray();
                    if(mode=="tour")ShowLimitAlert();
                },true);
            }
        }
        var list=MenuAction(items,"Сменить аккаунт",null,idle && state.profiles.slots.Length>1);
        if(idle)foreach(var entry in state.profiles.slots){
            var slot=entry;
            MenuAction(list.DropDownItems,slot.Label,()=>{
                if(!TrayNavigation || state.working!=Operation.None || !state.identity.Connected)return;
                RestoreDesk();
                state.page=Screen.Home;
                var currentSlot=state.profiles.slots.FirstOrDefault(x=>x.id==slot.id && x.email==slot.email && x.workspace==slot.workspace);
                if(state.Choose(currentSlot,true))Draw("cancel");
                else{Navigate(false);Stage("Проверь текущий вход и адрес профиля");}
            },!slot.active && !slot.invalid && Profiles.DistinctWorkspace(state.profiles.slots,slot) && !String.IsNullOrWhiteSpace(slot.email)).Checked=slot.active;
        }
        MenuAction(items,"Обновить лимиты",()=>{if(TrayNavigation)Begin(Operation.Refresh);},idle);
        items.Add(new Forms.ToolStripSeparator());
        for(int n=0;n<2;n++){
            int i=n;
            bool active=demo?settings.enabled[i]:voiceManager.Active(i);
            bool canToggle=demo || (!voiceManager.Busy && voiceManager.Status(i)!="Внешний модуль");
            MenuAction(items,"Диктовка "+(i==0?"Codex":"Skydive"),()=>{
                if(!TrayNavigation)return;
                if(demo){settings.enabled[i]=!active;Draw();}
                else if(!voiceManager.Busy)VoiceChange(i,!active);
            },nav && canToggle).Checked=active;
        }
        items.Add(new Forms.ToolStripSeparator());
        MenuAction(items,available==null?"Проверить обновления":"Обновить до "+available.version,()=>TraySettings(true),nav && !checking);
        MenuAction(items,"Настройки",()=>TraySettings(false),nav);
        MenuAction(items,"Выйти",()=>{
            if(installing || closed)return;
            exitRequested=true;Dispatcher.BeginInvoke(new Action(Close));
        },!installing);
    }
    void Balloon(string title,string body){
        if(tray==null || snapshotMode || closed || exitRequested)return;
        try{tray.ShowBalloonTip(4500,(demo?"Демо — ":"")+title,body,Forms.ToolTipIcon.Info);}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    // Only an actual successful reading can trigger an alert. Never expose identity on the lock screen.
    internal static string LowLimit(Slot s,Guid active,DeskSettings prefs,DateTime now,DateTime floor){
        if(!prefs.notifyLimit || s==null || !s.active || s.id==Guid.Empty || s.id!=active ||
           s.invalid || s.pollFailed || s.stale || s.measured<floor || !QuotaAdvice.Fresh(s.measured,now))return null;
        var memory=prefs.For(active);
        var lines=new System.Collections.Generic.List<string>();
        if(!s.SingleWindow && s.five<=prefs.Warning && QuotaAdvice.Live(s.five,s.fiveReset,now)){
            long reset=s.fiveReset.Value.ToUniversalTime().Ticks;
            if(memory.fiveAlert!=reset){memory.fiveAlert=reset;lines.Add("На 5 часов осталось "+s.five+"%");}
        }
        if(s.LongValue<=prefs.Warning && QuotaAdvice.Live(s.LongValue,s.LongReset,now)){
            long reset=s.LongReset.Value.ToUniversalTime().Ticks;
            if(memory.weekAlert!=reset){memory.weekAlert=reset;lines.Add((s.Monthly?"На месяц осталось ":"На неделю осталось ")+s.LongValue+"%");}
        }
        return lines.Count==0?null:String.Join("\n",lines);
    }
    void ShowLimitAlert(Profiles readings=null){
        readings=readings??state.profiles;
        if(tray==null || snapshotMode || closed || closing || exitRequested || !state.identity.Connected ||
            (demo && !tour) || readings.slots.Count(x=>x.active)!=1)return;
        string message=LowLimit(readings.slots.First(x=>x.active),state.identity.active,settings,DateTime.UtcNow,state.refreshFloor);
        if(message==null)return;
        SaveSoon();
        Balloon("Лимит Codex на исходе",message);
    }
    void HideDesk(){
        if(closed || tray==null || inTray || installing || exitRequested)return;
        if(changingKeys)return;
        if(state.page==Screen.Shortcut)EndCapture(false);
        if(state.working==Operation.None && (state.page==Screen.Confirm || state.page==Screen.Error))History(false);
        inTray=true;
        DismissPicker(false);refresh.Stop();if(voiceTimer!=null)voiceTimer.Stop();StopMotion();
        UpdateTray();Hide();
        if(!startHidden && settings.notifyTray && (!demo || tour))
            Balloon("Codex Desk в трее","Клик по значку вернет окно\nПравый клик откроет меню");
    }
    internal void RestoreDesk(){
        if(closed || exitRequested)return;
        bool hidden=inTray;
        if(!IsVisible)Show();
        WindowState=WindowState.Normal;
        inTray=false;
        if(hidden){
            if(trayError!=null){state.notice=trayError;trayError=null;}
            RenewExamples();
            if(placement!=null)placement.Moved();
            if(startHidden){
                startHidden=false;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,new Action(ReadyTaskbar));
            }
            Draw();Schedule();Poll();
        }
        if(!snapshotMode)Activate();
    }
}
}
