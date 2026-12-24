using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HarnessPanel {
partial class Pulse:Window {
    internal readonly DeskState state=new DeskState();
    internal readonly DeskSettings settings;
    internal readonly bool demo,snapshotMode;
    readonly string settingsPath;
    readonly DispatcherTimer refresh=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
    static readonly int[] Intervals={1,2,3,5};
    readonly DispatcherTimer sync=new DispatcherTimer();
    void ApplyInterval(){
        bool running=sync.IsEnabled;
        sync.Stop();sync.Interval=TimeSpan.FromMinutes(settings.Minutes);
        if(running)sync.Start();
    }
    readonly DispatcherTimer save=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)};
    WindowPlacement placement;
    bool closed,reading,automatic,movePending,dragging,again,closing;
    internal bool testTransport,simulateFailure,installing;
    internal Task current=Task.FromResult(0);
    CancellationTokenSource cancelLogin;
    Source.Reader reader=new Source.Reader();
    internal string lastSummary;
    internal string quotaProblem,pollFailure;
    bool copyLogin;
    bool tour;
    void RenewExamples(){
        if(!tour || !demo)return;
        var now=DateTime.UtcNow;
        foreach(var slot in state.profiles.slots){
            slot.measured=now;slot.age="только что";
            if(slot.fiveReset<=now)slot.fiveReset=now.AddHours(3);
            if(slot.weekReset<=now)slot.weekReset=now.AddDays(3);
            if(slot.monthReset<=now)slot.monthReset=now.AddDays(slot.monthDays);
        }
        state.data.UseActiveQuota(state.profiles,now);
    }
    internal Pulse(bool simulation,string scenario="",bool capture=false,bool auto=true,bool persist=false){
        demo=simulation;snapshotMode=capture;automatic=auto&&!simulation;
        settingsPath=persist?DeskSettings.FileName(demo):null;
        settings=DeskSettings.ReadSettings(settingsPath,true);
        if(demo && scenario=="tour")settings.theme=new Appearance{palette=7,font=1};
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;
        Title=demo?"Codex Desk "+Release.Current+" (демо)":"Codex Desk";ShowInTaskbar=true;Width=414;Height=420;Topmost=!capture && settings.pin;
        if(capture){ShowActivated=false;ShowInTaskbar=false;Opacity=0;}
        pinDelay.Tick+=(o,e)=>FlushPin();
        InitLayout();
        tour=demo && !snapshotMode && scenario=="tour";
        if(demo)Scenario(scenario);
        else InitVoice();
        SourceInitialized+=(o,e)=>{
            if(snapshotMode)return;
            UpdateTaskbar();
            placement=new WindowPlacement(this,settings);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowMessage);
            Draw();
        };
        bool initialized=false;
        Loaded+=(o,e)=>{
            if(initialized)return;
            initialized=true;
            InitTray();
            if(startHidden){
                HideDesk();
                if(!snapshotMode){Opacity=1;ShowActivated=true;}
            }
            if(!snapshotMode && demo)Draw();
            if(!demo){CheckLogin();StartVoice();ConfigureUpdates();Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(ReadyTaskbar));}
        };
        refresh.Tick+=(o,e)=>{
            if(!tour){Poll();return;}
            if(inTray || picker!=null || state.working!=Operation.None)return;
            if(state.page==Screen.Accounts && accountScroll!=null)RefreshCards(state.profiles);
            if(state.page==Screen.Home){Quotas();ResizePanel();}
        };
        ApplyInterval();
        if(tour){sync.Start();Schedule();}
        sync.Tick+=(o,e)=>{
            if(tour && state.page!=Screen.Confirm){
                RenewExamples();
                if(!inTray && state.page==Screen.Accounts && accountScroll!=null && picker==null)RefreshCards(state.profiles,true);
                if(!inTray && state.page==Screen.Home){Quotas();ResizePanel();}
            }
            UpdateTray();if(automatic && CanSync(state.working!=Operation.None,reading,
            state.page==Screen.Confirm||state.page==Screen.Error,closed) && state.identity.Connected)Begin(Operation.Refresh,true);};
        save.Tick+=(o,e)=>SaveNow();
        StateChanged+=(o,e)=>{
            if(WindowState==WindowState.Minimized){refresh.Stop();if(voiceTimer!=null)voiceTimer.Stop();StopMotion();
                if(ShouldHide(tray!=null,exitRequested,installing,settings.minimizeToTaskbar))
                    Dispatcher.BeginInvoke(new Action(()=>{if(WindowState==WindowState.Minimized)HideDesk();}));
            }
            else if(!inTray && WindowState==WindowState.Normal && IsLoaded){
                QueuePlacement(false);
                if(tour)Schedule();
                if(!demo){Schedule();Poll();ResumeVoiceStatus();}
            }
        };
        Closing+=(o,e)=>{
            if(ShouldHide(tray!=null,exitRequested,installing,settings.exitOnClose)){
                e.Cancel=true;Dispatcher.BeginInvoke(new Action(HideDesk));return;
            }
            if(installing && !allowPatchExit){e.Cancel=true;return;}
            if(state.working!=Operation.None){
                exitRequested=true;closing=true;e.Cancel=true;
                if(cancelLogin!=null)cancelLogin.Cancel();
                Stage("Завершаю операцию");return;
            }
            releaseTimer.Stop();
            if(updateRequest!=null)updateRequest.Cancel();
            if(pinDelay.IsEnabled)FlushPin();
            if(save.IsEnabled)SaveNow();
            if(!demo && !snapshotMode)ShellIdentity.Clear(new WindowInteropHelper(this).Handle);
            EndVoice();
        };
        Closed+=(o,e)=>{closed=true;DisposeTray();refresh.Stop();sync.Stop();save.Stop();StopMotion();};
        Deactivated+=(o,e)=>DismissPicker(false);
        PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Tab || e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down)InputMode(true);};
        PreviewKeyDown+=KeyPressed;
        PreviewMouseDown+=(o,e)=>{
            InputMode(false);
            if(installing || state.page==Screen.Shortcut || picker!=null)return;
            if(e.ChangedButton==MouseButton.XButton1 || e.ChangedButton==MouseButton.XButton2){
                e.Handled=true;History(e.ChangedButton==MouseButton.XButton2);
            }
        };
        Draw();
    }
    IntPtr WindowMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x0231)dragging=true;
        if(msg==0x0232){dragging=false;QueuePlacement(true);}
        if(msg==0x02E0 || msg==0x007E || msg==0x001A)QueuePlacement(false);
        return IntPtr.Zero;
    }
    void QueuePlacement(bool remember){
        if(movePending || dragging || closed || placement==null)return;
        movePending=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            movePending=false;
            if(closed || inTray || dragging || WindowState!=WindowState.Normal)return;
            placement.Moved();if(remember)SaveSoon();Draw();
        }));
    }
    void SaveSoon(){if(settingsPath!=null){save.Stop();save.Start();}}
    void SaveNow(){
        save.Stop();
        if(!settings.Save(settingsPath)){
            state.notice="Настройки действуют до выхода\nПроверь доступ к папке Desk";
            ShowNotice();UpdateRange();ResizePanel();
        }
    }
    void KeyPressed(object sender,KeyEventArgs e){
        if(installing || changingKeys){e.Handled=true;return;}
        if(picker!=null){
            if(e.Key==Key.Escape){e.Handled=true;DismissPicker(true);}
            return;
        }
        if(e.Key==Key.Escape){
            e.Handled=true;
            if(e.IsRepeat)return;
            if(state.page==Screen.Home || state.page==Screen.Welcome)Close();else History(false);
            return;
        }
        if(state.page==Screen.Shortcut)return;
        if(e.Key==Key.BrowserBack || e.Key==Key.BrowserForward || e.Key==Key.System &&
           (e.SystemKey==Key.Left || e.SystemKey==Key.Right)){
            History(e.Key==Key.BrowserForward || e.SystemKey==Key.Right);e.Handled=true;
        }
        if(e.Key==Key.Home){
            if(accountScroll!=null)accountScroll.ScrollToHome();
            else if(projectScroll!=null)projectScroll.ScrollToHome();else viewport.ScrollToHome();
        }
        if(e.Key==Key.A && Keyboard.Modifiers==ModifierKeys.Control &&
            (state.page==Screen.Home || state.page==Screen.Accounts)){Navigate(state.page==Screen.Home);e.Handled=true;}
    }
    internal void Navigate(bool show){
        if(state.Locked || !state.identity.Connected)return;
        state.page=show?Screen.Accounts:Screen.Home;state.manage=false;state.notice=null;state.pending=Operation.None;
        state.forwardManage=false;state.forwardList=false;
        Draw();Schedule();if(!demo)Poll();
    }
    internal void History(bool forward){
        if(changingKeys)return;
        if(state.Locked){
            if(cancelLogin!=null && !forward){
                if(!cancelLogin.IsCancellationRequested){
                    cancelLogin.Cancel();
                    state.page=Screen.Accounts;state.notice="Отменяю вход";
                    Draw();
                }else if(state.page==Screen.Accounts){
                    state.page=Screen.Home;Draw();
                }
            }
            return;
        }
        if(forward){
            if(state.page==Screen.Home && state.forwardList){bool manage=state.forwardManage;Navigate(true);state.forwardManage=manage;}
            else if(state.page==Screen.Accounts && state.forwardManage){state.manage=true;state.forwardManage=false;UpdateActions();}
            return;
        }
        state.notice=null;
        switch(state.page){
            case Screen.Shortcut:EndCapture(false);return;
            case Screen.Icons:state.page=state.iconFrom;break;
            case Screen.Settings:state.page=state.settingsFrom;break;
            case Screen.Error:case Screen.Confirm:
                if(!state.identity.Connected){state.page=Screen.Welcome;state.pending=Operation.None;CheckLogin();return;}
                state.pending=Operation.None;state.error=null;state.target=null;
                if(state.fromHome){state.fromHome=false;Navigate(false);return;}
                state.page=Screen.Accounts;
                Draw();Schedule();return;
            case Screen.Accounts:
                if(state.manage){state.manage=false;state.forwardManage=true;UpdateActions();return;}
                bool remember=state.forwardManage;Navigate(false);state.forwardList=true;state.forwardManage=remember;return;
            default:return;
        }
        Draw();Schedule();if(!demo && state.page==Screen.Home)Poll();
    }
    void Schedule(){
        refresh.Stop();
        if((!demo || tour) && !closed && !inTray && WindowState==WindowState.Normal && state.identity.Connected){
            refresh.Interval=TimeSpan.FromSeconds(tour?15:state.page==Screen.Accounts?10:5);
            refresh.Start();
        }
    }
    internal static bool CanSync(bool busy,bool choosing,bool dialog,bool closed){
        return !(busy||choosing||dialog||closed);
    }
    internal void Scenario(string name){
        if(!demo)throw new InvalidOperationException();
        accountScroll=null;
        pollFailure=quotaProblem=null;state.Clear(DateTime.MinValue);state.notice=state.error=null;state.pending=Operation.None;
        allLimits=false;state.fromHome=false;state.manage=false;state.page=Screen.Home;anchor=focusedSlot=Guid.Empty;rowOffset=homeOffset=0;
        bool welcome=name=="welcome"||name=="missing";
        state.profiles=Program.ExampleProfiles(welcome?0:name=="six"?6:10);
        state.identity=new Identity{label="studio@example.com",active=welcome?Guid.Empty:state.Current.id,code=name=="missing"?28:0};
        state.profiles.emptyStore=welcome;
        if(name=="conflict"){
            state.identity=new Identity{conflict=true,code=47,expected=state.Current.id,existing=state.Current.id,
                key=new string('A',64),label=state.Current.email};
            state.page=Screen.Welcome;return;
        }
        if(name=="first-failure"){
            state.profiles=Program.ExampleProfiles(1);
            state.Current.measured=state.Current.fiveReset=state.Current.weekReset=null;
            state.Current.five=state.Current.week=null;
            pollFailure=quotaProblem=Profiles.Status(10,false);return;
        }
        if(name=="loggedout"){
            state.identity=new Identity{code=28};state.page=Screen.Welcome;return;
        }
        if(name=="failed"){
            var missed=state.profiles.slots[1];
            missed.pollFailed=missed.stale=true;missed.pollCode="timeout";
            var expired=state.profiles.slots[0];
            expired.pollFailed=expired.stale=true;expired.pollCode="reauth";
            quotaProblem=Profiles.Result.Diagnosis("mixed");state.page=Screen.Accounts;return;
        }
        if(name=="mismatch" || name=="saved"){
            bool saved=name=="saved";
            state.identity=new Identity{code=47,expected=state.Current.id,key=new string('A',64),
                existing=saved?state.profiles.slots[1].id:Guid.Empty,label=saved?state.profiles.slots[1].email:"work@example.com"};
            state.page=Screen.Welcome;return;
        }
        if(name=="one" || name=="many" || name=="capacity"){
            state.profiles=Program.ExampleProfiles(name=="one"?1:name=="many"?24:100);
            name="accounts";
        }
        if(name=="tour"){
            state.profiles=Program.ExampleProfiles(7);
            var personal=state.profiles.slots[0];
            var business=state.profiles.slots[1];
            business.email=personal.email;
            business.plan="Business";
            business.five=95;business.week=98;
            personal.conflict=business.conflict=true;
            personal.workspace=DeskSettings.Opaque("demo-personal");
            business.workspace=DeskSettings.Opaque("demo-business");
            name="advice";
        }
        if(welcome)state.page=Screen.Welcome;
        else{
            state.Apply(Program.Sample(DateTime.UtcNow,name=="advice"?"done":name),settings.For(state.identity.active));
            state.Current.fiveReset=state.data.quota.fiveReset;
            state.Current.weekReset=state.data.quota.weekReset;
            if(name=="advice"){
                settings.suggestProfile=true;
                state.data.quota.five=state.Current.five=4;
                state.data.quota.week=state.Current.week=85;
            }
            if(name=="accounts" || name=="six")state.page=Screen.Accounts;
            if(name=="settings")state.page=Screen.Settings;
            if(name=="icons")state.page=Screen.Icons;
            if(name=="error"){
                state.page=Screen.Accounts;
                state.Choose(state.profiles.slots.Last());state.page=Screen.Error;state.error="Не удалось подтвердить новый вход";
            }
        }
    }
    void InvalidateSession(DateTime since){
        pollFailure=quotaProblem=null;
        state.Clear(since);reader=new Source.Reader();homeOffset=0;projectScroll=null;
    }
    sealed class Session {
        internal Identity login;
        internal Profiles profiles;
        internal string stamp;
        public static Session Read(Profiles stable=null){
            string before=Profiles.Stamp();
            var profiles=Profiles.Get(true,stable);
            Identity login=profiles.message!=null && !profiles.emptyStore?new Identity{code=20}:Profiles.Inspect();
            var after=Profiles.Stamp();
            if(before==null || before!=after || login.New && !profiles.emptyStore ||
                login.Mismatch && !profiles.slots.Any(x=>x.active && x.id==login.expected) ||
                login.Connected && !profiles.slots.Any(x=>x.id==login.active && x.active))
                login=new Identity{code=28};
            return new Session{login=login,profiles=profiles,stamp=after};
        }
    }
    string lastStamp;
    bool ApplySession(Session actual){
        state.profiles=actual.profiles;state.identity=actual.login;lastStamp=actual.stamp;
        if(!state.identity.Connected){
            sync.Stop();refresh.Stop();InvalidateSession(DateTime.UtcNow);
            if(!state.identity.New && !state.identity.Mismatch)state.error=actual.profiles.emptyStore?Profiles.Status(actual.login.code,false):
                actual.profiles.message??(actual.login.code==28?"Проверь вход в Codex Desktop":Profiles.Status(actual.login.code,false));
            state.page=Screen.Welcome;state.pending=Operation.None;state.target=null;
            return false;
        }
        return true;
    }
    async void CheckLogin(){
        if(reading || closed || state.working!=Operation.None)return;
        if(demo){
            if(tour && state.identity.conflict)Scenario("conflict");
            else if(tour && state.identity.code==28)Scenario("saved");
            else{state.identity.code=0;state.page=Screen.Welcome;}
            Draw();return;
        }
        reading=true;
        var former=state.identity;
        state.identity=new Identity{code=-1};state.notice=null;state.error=null;state.page=Screen.Welcome;Draw();
        try{
            var actual=await Task.Run(()=>Session.Read());
            if(closed)return;
            if(!ApplySession(actual)){Draw();return;}
            if(former.active!=Guid.Empty && former.active!=actual.login.active)InvalidateSession(DateTime.UtcNow);
            state.page=Screen.Home;state.data.status="Проверяю показатели";
            state.data.UseActiveQuota(state.profiles,DateTime.UtcNow);Draw();Schedule();
        }catch{if(!closed){state.identity=new Identity{code=20};state.error="Не удалось проверить вход";Draw();}}
        finally{reading=false;}
        if(!closed && state.identity.Connected){
            Poll();
            if(automatic)Begin(Operation.Refresh,true);
        }
    }
    void UpdateHome(Snapshot snapshot){
        string previous=Signature(state.data);
        state.Apply(snapshot,settings.For(state.identity.active));UpdateTray();
        if(controls.ContainsKey("limits:0")!=(state.profiles.slots.Length>1) || !allLimits && (previous!=Signature(snapshot) || readout==null && snapshot.rows.Count!=0)){Draw();return;}
        // A failed or recovered quota read changes the current card height even
        // when the list of chats and the suggested account have not changed.
        Readout();Quotas();ResizePanel();
    }
    static string Signature(Snapshot data){
        return String.Join("\n",data.rows.Select(x=>x.id+"|"+x.title+"|"+x.projectKey+"|"+x.project+"|"+x.finished+"|"+x.quiet+"|"+x.aborted+"|"+x.input.HasValue+"|"+x.taskTokens.HasValue))+"#"+data.status;
    }
    async void Poll(){
        if(demo || closed || inTray || !state.identity.Connected || state.Locked || WindowState!=WindowState.Normal ||
            (state.page!=Screen.Home && state.page!=Screen.Accounts))return;
        if(reading){again=true;return;}
        reading=true;
        var epoch=state.epoch;var screen=state.page;var source=reader;
        var stable=state.QuotasPending?state.profiles:null;
        var selected=state.chosen;var boundary=state.boundary;var owner=state.identity.active;
        bool recheck=false;
        try{
            string stamp=lastStamp;
            var identityKey=state.identity.key;
            var result=await Task.Run(()=>{
                string before=Profiles.Stamp();
                var list=Profiles.Get(true,stable);
                bool mismatch=before==null || !list.slots.Any(x=>x.active && x.id==owner);
                if(!mismatch && before!=stamp){
                    // A credential renewal can touch the files without changing the account.
                    // Only preserve measurements after confirming the very same local identity.
                    var verified=Profiles.Inspect();
                    mismatch=!verified.Connected || verified.active!=owner || verified.key!=identityKey;
                }
                var data=!mismatch && screen==Screen.Home?source.Get(list,boundary,selected):null;
                return new {list,data,stamp=before,mismatch=mismatch||Profiles.Stamp()!=before};
            });
            if(closed || inTray || epoch!=state.epoch || state.Locked || screen!=state.page || WindowState==WindowState.Minimized)return;
            if(result.mismatch){
                if(state.working!=Operation.None)return;
                InvalidateSession(DateTime.UtcNow);recheck=true;return;
            }
            lastStamp=result.stamp;
            if(state.notice=="Данные временно недоступны"){state.notice=null;ShowNotice();ResizePanel();}
            if(screen==Screen.Accounts)RefreshCards(result.list);
            else{state.profiles=result.list;UpdateHome(result.data);}
        }catch{
            if(!closed && epoch==state.epoch && screen==state.page){
                state.notice="Данные временно недоступны";ShowNotice();UpdateRange();ResizePanel();
            }
        }finally{
            reading=false;
            if(recheck)CheckLogin();
            else if(again){again=false;Poll();}
        }
    }
    void Stage(string message){
        state.notice=message;ShowNotice();UpdateRange();ResizePanel();
    }
    void Begin(Operation op,bool background=false){
        if(closed || installing || state.working!=Operation.None || op==Operation.None)return;
        if(op==Operation.Add && state.profiles.slots.Length>=Profiles.Capacity){Stage(Profiles.Status(50,false));return;}
        if(op==Operation.Connect && ((!state.identity.New && !state.identity.Recoverable) || state.page!=Screen.Welcome))return;
        if(op!=Operation.Refresh && op!=Operation.Connect && (state.pending!=op || state.page!=Screen.Confirm))return;
        if(op!=Operation.Connect && (!state.identity.Connected || state.Current==null || state.Current.id!=state.identity.active))return;
        if(op==Operation.Switch && state.target!=null && state.profiles.slots.Any(s=>s.id==state.target.id && s.NeedsLogin)){
            state.pending=Operation.None;state.page=Screen.Accounts;state.notice=Profiles.Result.Diagnosis("reauth");Draw();return;
        }
        current=Operate(op,background);
    }
    void CommitSelection(Guid id,Profiles profiles,Identity identity,DateTime since){
        if(id==Guid.Empty || identity.active!=id || !profiles.slots.Any(x=>x.active && x.id==id))
            throw new InvalidOperationException("Unconfirmed profile");
        InvalidateSession(since);
        state.profiles=profiles;state.identity=identity;
        state.data.status=Source.Waiting;
        state.data.UseActiveQuota(profiles,DateTime.UtcNow);
        allLimits=false;state.page=Screen.Home;state.forwardList=true;state.forwardManage=false;
        state.pending=Operation.None;state.manage=false;state.target=null;
        state.verified=true;state.notice=null;
    }
    async Task Operate(Operation op,bool background){
        var operationResult=new Profiles.Result();
        var from=state.identity;
        var target=state.target;
        bool add=op==Operation.Add,remove=op==Operation.Remove,change=op==Operation.Switch,connect=op==Operation.Connect;
        bool mutation=op!=Operation.Refresh;
        bool recover=connect && from.Recoverable;
        if((change||remove||add) && state.source!=from.active)return;
        var id=target==null?Guid.Empty:target.id;
        var start=DateTime.UtcNow;
        // Confirmation can arrive while the host is already replacing cache entries.
        // Retain the last complete per-profile readings, never the active chat snapshot.
        var baseline=state.profiles;
        var generation=++state.epoch;
        state.verified=false;state.working=op;sync.Stop();
        if(add)cancelLogin=new CancellationTokenSource();
        var token=add?cancelLogin.Token:CancellationToken.None;
        bool drawOnFinish=false;
        if(mutation){
            refresh.Stop();state.notice="Проверяю профиль";
            // A simulated removal has no I/O. Keep the confirmation at its current
            // size for this dispatcher turn instead of flashing a progress page.
            if(demo && !testTransport && remove){
                controls["confirm"].IsEnabled=controls["cancel"].IsEnabled=controls["back"].IsEnabled=false;
            }else Draw();
        }
        else if(allLimits && !inTray && state.page==Screen.Home){if(!background){state.notice=null;ShowNotice();}Quotas();ResizePanel();}
        else if(accountScroll!=null){state.notice="Обновляю лимиты";UpdateActions();}
        try{
            await Dispatcher.Yield(DispatcherPriority.Background);
            if(add && token.IsCancellationRequested){
                state.pending=Operation.None;state.notice="Добавление отменено";
                if(state.page!=Screen.Home)state.page=Screen.Accounts;
                drawOnFinish=true;
                return;
            }
            int code=0;
            Session after;
            if(demo && !testTransport){
                if(op==Operation.Refresh){
                    foreach(var slot in state.profiles.slots){
                        slot.measured=DateTime.UtcNow;
                        if(tour){slot.pollFailed=slot.stale=false;slot.pollCode=null;}
                    }
                    if(tour)pollFailure=quotaProblem=null;
                    RenewExamples();
                }
                if(tour && add){
                    Stage("Демо — жду вход в браузере");
                    try{await Task.Delay(2500,token);}catch(OperationCanceledException){}
                }
                if(add && token.IsCancellationRequested)code=40;
                else if(simulateFailure)code=14;
                else if(add){
                    var n=state.profiles.slots.Length+1;
                    var extra=new Slot{id=Guid.NewGuid(),email="demo"+n+"@example.com",plan="Plus",five=100,week=100,
                        fiveReset=start.AddHours(5),weekReset=start.AddDays(7),measured=start,age="<1 мин"};
                    state.profiles.slots=state.profiles.slots.Concat(new[]{extra}).ToArray();
                }else if(remove)state.profiles.slots=state.profiles.slots.Where(x=>x.id!=id).ToArray();
                else if(change){foreach(var slot in state.profiles.slots)slot.active=slot.id==id;}
                else if(recover){
                    foreach(var slot in state.profiles.slots)slot.active=slot.id==from.existing;
                    if(from.existing==Guid.Empty)state.profiles.slots=state.profiles.slots.Concat(new[]{
                        new Slot{id=Guid.NewGuid(),email=from.label,active=true}}).ToArray();
                }else if(connect)state.profiles=Program.ExampleProfiles(1);
                after=new Session{profiles=state.profiles,login=new Identity{active=state.Current.id,label=state.Current.email}};
            }else{
                Action<string> stage=message=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(!token.IsCancellationRequested && !closed && state.working==op && generation==state.epoch && !background && !closing &&
                       !(op==Operation.Refresh && allLimits && state.page==Screen.Home))Stage(message);
                }));
                Action<Guid> verified=active=>{
                    if(!connect && !change)return;
                    var live=Session.Read(baseline);
                    if(live.login.active!=active || !live.login.Connected)return;
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(closed || state.working!=op || state.epoch!=generation || closing)return;
                        lastStamp=live.stamp;CommitSelection(active,live.profiles,live.login,start);
                        Draw();Schedule();
                    }));
                };
                code=await Task.Run(()=>Profiles.Request(connect?Guid.Empty:id,recover?from.expected:from.active,
                    target==null?null:target.email,testTransport,stage,add,remove,token,connect&&!recover,
                    from.key,verified,operationResult,recover,add && copyLogin,target==null?null:target.workspace,remove && target!=null && target.invalid,target==null?null:target.ticket));
                lastSummary=operationResult.Summary;
                if(closed)return;
                if(testTransport){
                    if(code==0 && change)foreach(var slot in state.profiles.slots)slot.active=slot.id==id;
                    if(code==0 && add)state.profiles.slots=state.profiles.slots.Concat(new[]{new Slot{id=Guid.NewGuid(),email="added@example.com"}}).ToArray();
                    if(code==0 && remove)state.profiles.slots=state.profiles.slots.Where(x=>x.id!=id).ToArray();
                    after=new Session{profiles=state.profiles,login=new Identity{active=state.Current.id,label=state.Current.email}};
                }else after=await Task.Run(()=>Session.Read());
            }
            if(closed)return;
            bool early=state.verified;
            var expected=change?id:from.active;
            if(!after.login.Connected || (!connect && !change && after.login.active!=expected) ||
                (change && after.login.active!=id && after.login.active!=from.active) || early && after.login.active!=state.identity.active){
                if(after.login.Connected)after.login=new Identity{code=28};
                ApplySession(after);state.error=after.login.conflict?null:Profiles.Status(code==0?28:code,mutation);
                state.notice=null;Draw();return;
            }
            lastStamp=after.stamp;state.identity=after.login;
            if(op==Operation.Refresh){
                pollFailure=code==0?null:Profiles.Status(code,false);
                quotaProblem=pollFailure??operationResult.Problem;
            }
            if(change){
                var result=DeskState.SwitchResult(code,from.active,id,after.login.active);
                if(result==Outcome.Unchanged){
                    state.profiles=after.profiles;state.page=Screen.Error;
                    state.error=Profiles.Status(code==0?14:code,true)+"\n"+Profiles.Hint(code);
                    state.notice=null;Draw("cancel");return;
                }
                if(!early)CommitSelection(id,after.profiles,after.login,start);
                state.notice=result==Outcome.LaunchFailed?"Аккаунт сменен\nОткрой Codex вручную":
                    result==Outcome.Unknown?"Вход изменился\nПроверь запуск Codex":null;
            }else if(connect){
                if(!early)CommitSelection(after.login.active,after.profiles,after.login,start);
                state.notice=code==0?null:"Вход сохранен\nПроверь лимиты";
            }else if(add || remove){
                var previous=state.profiles.slots;
                state.profiles=after.profiles;state.notice=null;
                if(code!=0 && code!=40){
                    state.error=Profiles.Status(code,true);state.page=Screen.Error;Draw("cancel");return;
                }
                if(remove && id!=Guid.Empty){
                    settings.selections.RemoveAll(s=>s.owner==DeskSettings.Opaque(id.ToString("N")));SaveSoon();
                }
                if(add && code==0){
                    var added=after.profiles.slots.FirstOrDefault(s=>!previous.Any(x=>x.id==s.id))??after.profiles.slots.Last();
                    anchor=focusedSlot=added.id;rowOffset=0;
                }
                if(remove && !state.profiles.slots.Any(x=>x.id==anchor)){
                    int oldIndex=Array.FindIndex(previous,x=>x.id==anchor);
                    anchor=state.profiles.slots[Math.Max(0,Math.Min(oldIndex,state.profiles.slots.Length-1))].id;
                }
                state.notice=code==40?"Добавление отменено":add?"Профиль сохранен\nВход не изменился":"Профиль удален";
                if(!add || !token.IsCancellationRequested || state.page!=Screen.Home)state.page=Screen.Accounts;
                state.manage=false;state.pending=Operation.None;state.target=null;
            }else if(allLimits && state.page==Screen.Home){
                if(!background)state.notice=null;
            }else if(!background || state.page==Screen.Accounts){
                state.notice=code!=0?Profiles.Status(code,false):demo?"Лимиты обновлены":operationResult.Summary??"Лимиты обновлены";
            }
            if(mutation && code==0){quotaProblem=operationResult.Problem;if(operationResult.Summary!=null)pollFailure=null;}
            if(!demo && (op==Operation.Refresh || operationResult.Summary!=null))
                state.refreshFloor=code==0?DateTime.MinValue:start;
            if(code==0 && (op==Operation.Refresh || change || connect || add))ShowLimitAlert(after.profiles);
            if(inTray){
                state.profiles=after.profiles;
                state.data.UseActiveQuota(after.profiles,DateTime.UtcNow);
                return;
            }
            // The header, toolbar and cards must all see the completed operation.
            if(!early && mutation)drawOnFinish=true;
            else if(state.page==Screen.Accounts)RefreshCards(after.profiles,demo);
            else{
                state.profiles=after.profiles;
                if(state.page==Screen.Home){state.data.UseActiveQuota(after.profiles,DateTime.UtcNow);Quotas();ShowNotice();ResizePanel();}
            }
        }catch{
            InvalidateSession(DateTime.UtcNow);
            state.identity=new Identity{code=23};state.page=Screen.Welcome;state.error="Не удалось подтвердить вход\nПопробуй еще раз";
            state.notice=null;Draw();
        }finally{
            if(cancelLogin!=null){cancelLogin.Dispose();cancelLogin=null;}
            if(inTray && state.identity.Connected && (state.page==Screen.Error || state.page==Screen.Confirm)){
                trayError=state.error;
                state.page=state.fromHome?Screen.Home:Screen.Accounts;
                state.pending=Operation.None;state.target=null;state.manage=false;state.fromHome=false;
            }
            state.FinishOperation();UpdateTray();
            if(!closed){
                if(closing)Close();
                else{
                    if((tour || automatic) && state.identity.Connected)sync.Start();
                    if(!inTray && (drawOnFinish || state.page==Screen.Welcome || state.page==Screen.Error))Draw();
                    if(!drawOnFinish && !inTray && accountScroll!=null){UpdateActions();ResizePanel();}
                    if(!drawOnFinish && !inTray && state.page==Screen.Home && quotaHost!=null){
                        if(allLimits)Quotas();else RefreshAdvice();
                        ResizePanel();
                    }
                    Schedule();
                    if(!demo && state.page==Screen.Home)Poll();
                }
            }
        }
    }
}
}
