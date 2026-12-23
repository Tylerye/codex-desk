using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace HarnessPanel {
partial class Pulse {
    internal bool CanPollTest {get{return CanSync(state.working!=Operation.None,reading,
        state.page==Screen.Confirm||state.page==Screen.Error,closed) && state.identity.Connected;}}
    internal bool HasText(string value){
        return HasText(this,value);
    }
    static bool HasText(DependencyObject root,string value){
        var label=root as System.Windows.Controls.TextBlock;
        if(label!=null && label.Text.Contains(value))return true;
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++)
            if(HasText(System.Windows.Media.VisualTreeHelper.GetChild(root,i),value))return true;
        return false;
    }
    internal void TestTray(bool ready){
        if(!snapshotMode || !demo)throw new InvalidOperationException();
        if(ready)tray=new Forms.NotifyIcon(); // No registration with Explorer.
        else DisposeTray();
    }
}
static partial class Tests {
    static void CheckAlerts(){
        var prefs=new DeskSettings();
        var a=Program.ExampleProfiles(2).slots;
        var s=a[0];
        foreach(var entry in a){
            entry.five=5;entry.week=6;entry.fiveReset=now.AddHours(1);entry.weekReset=now.AddDays(1);
            entry.measured=now;entry.plan=entry.active?"Team":"Business";
        }
        Check(!prefs.notifyTray && !prefs.notifyLimit && Pulse.LowLimit(s,s.id,prefs,now,now)==null,"alerts default off");
        Check(QuotaTotals.Compute(a,now).plans["Business"].profiles==2 && s.Badge==s.DisplayPlan,"business label");
        prefs.notifyLimit=true;
        Func<string> read=()=>Pulse.LowLimit(s,s.id,prefs,now,now);
        s.pollFailed=true;Check(read()==null,"no alert after failed poll");s.pollFailed=false;
        s.invalid=true;Check(read()==null,"no alert for invalid slot");s.invalid=false;
        s.measured=now.AddMinutes(-7);Check(read()==null,"no stale alert");s.measured=now;
        Check(Pulse.LowLimit(s,a[1].id,prefs,now,now)==null,"identity mismatch alert");
        var first=read();
        Check(first!=null && first.Contains("5%") && !first.Contains("@") && read()==null,"one alert at threshold");
        s.week=0;Check(read().Contains("0%") && read()==null,"separate weekly alert");
        s.fiveReset=now;Check(read()==null,"no expired alert");
        s.fiveReset=now.AddHours(2);Check(read()!=null && read()==null,"new window");
        a[1].active=true;s.active=false;
        Check(read()==null && Pulse.LowLimit(a[1],a[1].id,prefs,now,now)!=null,"separate profiles");
        s.active=true;a[1].active=false;Check(read()==null,"switch back without duplicate");
        Check(!Pulse.SkyHelp("Ждет панель").Contains("Space") && Pulse.SkyHelp("Ждет панель").Contains("Skydive") && Pulse.SkyHelp("Нужен доступ").Contains("доступ"),"voice guidance");
    }
    static void CheckTotals(){
        CheckAlerts();
        var slots=Program.ExampleProfiles(9).slots;
        foreach(var s in slots){
            s.five=80;s.week=30;s.fiveReset=now.AddHours(1);s.weekReset=now.AddDays(3);
            s.measured=now;
        }
        slots[0].fiveReset=now.AddMinutes(20);
        slots[2].measured=now.AddMinutes(-6);
        slots[3].five=null;slots[3].fiveReset=null;
        slots[4].weekReset=now;
        slots[5].plan=null;
        slots[6].measured=now.AddMinutes(1);
        slots[7].id=slots[8].id;
        var totals=QuotaTotals.Compute(slots,now);
        var plus=totals.plans["Plus"];var pro=totals.plans["Pro"];
        Check(totals.plans.Count==2 && totals.included==4 && totals.stale==2 && totals.missing==1 && totals.unknown==1,"skip missing, future, stale, ambiguous, untyped");
        Check(plus.five.sum==240 && plus.week.sum==60 && plus.five.count==3 && plus.week.count==2,"independent denominators");
        Check(plus.five.next==slots[0].fiveReset && pro.five.count==0 && pro.week.sum==30,"nearest reset and weekly only Pro");
        var chat=new Snapshot();
        chat.MergeQuota(new Row{time=now.AddSeconds(1),five=11,fiveReset=now.AddHours(2)});
        var merged=QuotaTotals.Compute(slots,now.AddSeconds(2),DateTime.MinValue,chat).plans["Plus"];
        Check(merged.five.sum==171 && merged.week.sum==60,"newer active window replaces cache once");
        Check(QuotaTotals.Compute(slots,now,now.AddSeconds(1)).included==0,"failed refresh excludes earlier cache");
        Check(QuotaTotals.Compute(slots,now.AddHours(3)).included==0,"nothing fresh");
        var clocks=Program.ExampleProfiles(2).slots;
        foreach(var slot in clocks)slot.measured=now;
        clocks[0].fiveReset=now.AddMinutes(45);clocks[1].fiveReset=now.AddMinutes(15).ToLocalTime();
        foreach(var order in new[]{clocks,clocks.Reverse().ToArray()}){
            var next=QuotaTotals.Compute(order,now).plans["Plus"].five.next;
            Check(next==now.AddMinutes(15) && next.Value.Kind==DateTimeKind.Utc,"nearest reset normalized");
        }
        Check(Profiles.ValidCount(101,101,101) && Profiles.ValidCount(99,101,101) &&
            !Profiles.ValidCount(102,101,101) && !Profiles.ValidCount(0,0,101),"legacy quota progress");
        var token=Guid.NewGuid();clocks[1].poll=token;
        foreach(var slot in clocks)Profiles.CheckPoll(slot,token);
        Check(QuotaTotals.Compute(clocks,now,DateTime.MinValue,chat).included==1 && clocks[0].pollFailed &&
            !clocks[1].pollFailed,"partial poll excludes same-second active cache");
        Profiles.CheckPoll(clocks[1],Guid.NewGuid());
        Check(QuotaTotals.Compute(clocks,now.AddSeconds(2),DateTime.MinValue,chat).included==0,"restored cache not fresh");
        Check(Pulse.ProfileCount(1)=="1 профиль" && Pulse.ProfileCount(2)=="2 профиля" &&
            Pulse.ProfileCount(11)=="11 профилей" && Pulse.ProfileCount(24)=="24 профиля" &&
            Pulse.ProfileCount(100)=="100 профилей","profile count forms");
        Check(Pulse.UpdatedAt(now.AddMinutes(-1),now)=="Обновлено 1 мин назад","profile age");
        Check(Pulse.ShouldHide(true,false,false,false) && !Pulse.ShouldHide(false,false,false,false) &&
            !Pulse.ShouldHide(true,true,false,false) && !Pulse.ShouldHide(true,false,true,false) &&
            !Pulse.ShouldHide(true,false,false,true),"tray fallback, explicit exit, patch and opt-out");
        string path=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_1","app");
        Check(ClientWindow.IsCodex(path+@"\ChatGPT.exe") && ClientWindow.IsCodex(path+@"\Codex.exe") &&
            !ClientWindow.IsCodex(path+@"\resources\codex.exe"),"distinguish desktop and CLI");
    }
    static async Task CheckTray(Pulse w){
        var s=w.state;
        w.Scenario("done");w.Draw();
        Check(w.TrayText(DateTime.UtcNow).Contains("72%") && !w.TrayText(DateTime.UtcNow).Contains("@") &&
            !w.TrayText(DateTime.UtcNow.AddMinutes(10)).Contains("%"),"tray quotas and freshness");
        var active=s.Current;
        active.measured=DateTime.UtcNow.AddSeconds(-2);active.week=47;
        Profiles.CheckPoll(active,Guid.NewGuid());
        w.Draw();w.UpdateLayout();
        Check(w.HasText("Сохраненные данные") && !w.TrayText(DateTime.UtcNow).Contains("%"),"cached values labelled, absent in tray");
        for(int cycle=0;cycle<2;cycle++){
            var next=new Snapshot();next.UseActiveQuota(s.profiles,DateTime.UtcNow);
            s.Apply(next,null);w.Draw();w.UpdateLayout();
            Check(w.HasText("Не удалось обновить лимиты") && !w.HasText("Сохраненные данные"),"empty poll cycle "+cycle);
        }
        w.Scenario("done");w.Draw();
        w.Click("limits:1");Check(w.allLimits && w.HasButton("refreshTotals"),"totals tab");
        w.Click("refreshTotals");await w.current;Check(!w.FooterVisible && s.notice==null,"no duplicate refresh status");Check(w.Control("refreshTotals").IsEnabled,"refresh completes");
        w.Click("limits:0");Check(!w.allLimits && !w.HasButton("refreshTotals"),"current tab");
        using(var menu=new Forms.ContextMenuStrip()){
            w.BuildTrayMenu(menu);w.BuildTrayMenu(menu);
            var sub=(Forms.ToolStripMenuItem)menu.Items[2];
            Check(!sub.DropDownItems[0].Enabled && sub.DropDownItems.Count==s.profiles.slots.Length,"tray current disabled");
            sub.DropDownItems[1].PerformClick();
            Check(s.page==Screen.Confirm && s.target==s.profiles.slots[1] && !s.target.active,"tray switch asks");
            w.Click("cancel");Check(s.page==Screen.Home,"tray cancel");
            w.BuildTrayMenu(menu);
            menu.Items[5].PerformClick();Check(w.settings.enabled[0],"tray voice on");
            w.BuildTrayMenu(menu);menu.Items[5].PerformClick();Check(!w.settings.enabled[0],"tray voice off");
            menu.Items[8].PerformClick();Check(s.page==Screen.Settings && w.HasButton("release"),"tray update shortcut");
            foreach(string key in new[]{"trayStart","trayClose","trayMin"})w.Click(key);
            Check(w.settings.minimizeToTaskbar && w.settings.exitOnClose && w.settings.showOnStartup,"tray opt outs");
            foreach(string key in new[]{"trayStart","trayClose","trayMin"})w.Click(key);
            w.Click("section:Startup");w.Click("back");
        }
        w.Scenario("advice");w.Draw();
        var candidate=QuotaAdvice.Find(s,w.settings,DateTime.UtcNow).profile;
        candidate.measured=DateTime.UtcNow.AddHours(-1);
        w.Click("advice");Check(s.page==Screen.Home && s.pending==Operation.None,"stale suggestion blocked");
        w.Scenario("advice");w.Draw();w.Click("advice");
        var target=s.target;w.Click("confirm");await w.current;
        Check(s.Current==target && s.page==Screen.Home && s.pending==Operation.None,"confirmed suggestion switches once");
        w.settings.suggestProfile=false;
        w.TestTray(true);
        try{
            w.Scenario("done");w.Draw();
            w.Scenario("tour");w.Draw();w.Click("advice");
            Check(s.page==Screen.Confirm && s.target.plan=="Business" && s.target.email==s.Current.email &&
                s.target.Label!=s.Current.Label,"distinct workspace on shared address");
            w.Click("min");Check(s.pending==Operation.None && s.page==Screen.Home,"tray cancels idle suggestion");
            w.RestoreDesk();w.Click("advice");
            s.target.measured=DateTime.UtcNow.AddMinutes(-8);
            w.Click("confirm");Check(s.Current.plan=="Plus" && s.page==Screen.Home,"revalidate before switch");
            foreach(bool fail in new[]{true,false}){
                w.Scenario("tour");w.Draw();w.Click("advice");
                var chosen=s.target;w.simulateFailure=fail;
                w.Click("confirm");w.Click("min");await w.current;
                Check(!w.IsVisible && w.CanPollTest && s.pending==Operation.None && (s.Current==chosen)!=fail,"hidden switch "+fail);
                using(var menu=new Forms.ContextMenuStrip()){
                    w.BuildTrayMenu(menu);
                    Check(menu.Items[3].Enabled && menu.Items[5].Enabled && menu.Items[6].Enabled,"tray recovers after switch");
                }
                w.RestoreDesk();
                if(fail)Check(!String.IsNullOrEmpty(s.notice),"hidden error retained");
            }
            w.Scenario("accounts");w.testTransport=true;w.Draw();
            w.Click("add");w.Click("copyLogin");await Task.Delay(60);w.Click("cancel");w.Click("min");await w.current;
            Check(!w.IsVisible && w.CanPollTest && s.pending==Operation.None && s.profiles.slots.Length==10,"hidden cancellation");
            w.testTransport=false;w.RestoreDesk();
            w.Scenario("accounts");s.profiles=Program.ExampleProfiles(101);w.Draw();
            Check(!w.Control("add").IsEnabled && w.Control("manage").IsEnabled,"capacity recovery");
            w.Scenario("done");w.settings.suggestProfile=false;w.Draw();
            w.settings.enabled[0]=true;
            w.Close();await Dispatcher.Yield(DispatcherPriority.Background);
            Check(!w.IsVisible && !w.exitRequested,"close hides");
            Check(w.settings.enabled[0],"hiding retains voice preference");
            w.settings.enabled[0]=false;
            w.RestoreDesk();Check(w.IsVisible && w.HasButton("settings"),"reopen after close");
            w.Click("min");await Dispatcher.Yield(DispatcherPriority.Background);
            Check(!w.IsVisible,"minimize hides");
            w.RestoreDesk();Check(w.IsVisible && w.WindowState==WindowState.Normal,"restore after minimize");
            w.WindowState=WindowState.Minimized;await Dispatcher.Yield(DispatcherPriority.Background);
            Check(!w.IsVisible,"system minimize hides");
            w.RestoreDesk();await Dispatcher.Yield(DispatcherPriority.Background);
            Check(w.IsVisible && w.WindowState==WindowState.Normal,"restore system minimize");
        }finally{w.TestTray(false);}
        var second=new Pulse(true,"done",true){startHidden=true};
        second.TestTray(true);
        second.Show();await Dispatcher.Yield(DispatcherPriority.Background);
        Check(!second.IsVisible,"autostart stays hidden");
        second.RestoreDesk();Check(second.IsVisible,"activate after start in tray");
        bool ended=false;second.Closed+=(o,e)=>ended=true;
        second.Scenario("tour");second.Draw();second.Click("advice");second.Click("confirm");second.Click("min");
        using(var menu=new Forms.ContextMenuStrip()){
            second.BuildTrayMenu(menu);menu.Items[menu.Items.Count-1].PerformClick();
            await Dispatcher.Yield(DispatcherPriority.Background);
        }
        await second.current;
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(ended && !second.IsVisible && second.state.working==Operation.None && !Startup.ShouldStart(123,123),"exit while switching, no reopen");
        var patch=new Pulse(true,"done",true);
        patch.TestTray(true);patch.Show();
        bool finished=false;patch.Closed+=(o,e)=>finished=true;
        patch.installing=true;patch.Close();
        Check(!finished && patch.IsVisible,"user close blocked during patch");
        patch.allowPatchExit=true;patch.Close();
        Check(finished,"patch exits instead of hiding");
    }
}
}
