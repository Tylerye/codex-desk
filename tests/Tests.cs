using System;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Threading.Tasks;
namespace HarnessPanel {
static partial class Tests {
    static int checks;
    static void Check(bool ok,string label){
        if(!ok)throw new Exception(label);
        checks++;
    }
    static DateTime now=new DateTime(2026,12,19,19,0,0,DateTimeKind.Utc);
    static void CheckAdvice(){
        var prefs=new DeskSettings();
        var s=new DeskState{profiles=Program.ExampleProfiles(5)};
        var a=s.profiles.slots;
        foreach(var item in a){
            item.plan="Plus";item.five=0;item.week=85;item.measured=now;item.fiveReset=now.AddHours(1);item.weekReset=now.AddDays(2);
        }
        a[4].five=20;a[4].week=97;
        s.page=Screen.Home;s.identity=new Identity{active=a[0].id};
        s.data.MergeQuota(new Row{time=now,five=5,week=85,fiveReset=now.AddHours(1),weekReset=now.AddDays(2)});
        Func<QuotaAdvice> find=()=>QuotaAdvice.Find(s,prefs,now);
        Check(Profiles.StageBudget("stage init",true)==45000 && Profiles.StageBudget("stage copied",false)==0 &&
            Profiles.StageBudget("stage copied",true)>600000 && Profiles.StageBudget("quotas 1 2",true)==0,"bounded protocol stages");
        Check(find()==null,"off by default");
        prefs.suggestProfile=true;
        var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"Desk-Prefs-"+Guid.NewGuid().ToString("N")+".json");
        try{
            Check(prefs.Save(path) && DeskSettings.Load(path).Expanded==(SettingsSection.Appearance|SettingsSection.Voice),"legacy section defaults");
            var older=DeskSettings.Load(path);
            Check(!older.minimizeToTaskbar && !older.exitOnClose && !older.showOnStartup,"old settings default to tray");
            prefs.minimizeToTaskbar=prefs.exitOnClose=prefs.showOnStartup=true;
            prefs.Expanded=0;
            Check(prefs.Save(path) && DeskSettings.Load(path).Expanded==0,"remember all collapsed");
            prefs.Expanded=SettingsSection.Voice|SettingsSection.Suggestions;
            prefs.preferSmaller=true;prefs.warningPercent=20;
            Check(prefs.Save(path),"save suggestion settings");
            var selection=prefs.For(Guid.NewGuid());
            for(int i=0;i<129;i++)selection.Remember(DeskSettings.Opaque(i.ToString()));
            prefs.enabled[1]=false;
            Check(prefs.Save(path) && DeskSettings.Load(path).selections.Single().folded.Count==128 &&
                !selection.folded.Contains(DeskSettings.Opaque("0")) && !DeskSettings.Load(path).enabled[1],"129 folds preserve voice preferences");
            var copy=DeskSettings.Load(path);
            Check(copy.minimizeToTaskbar && copy.exitOnClose && copy.showOnStartup,"persist tray opt-outs");
            Check(copy.Expanded==prefs.Expanded,"persist open sections");
            Check(copy.suggestProfile && copy.preferSmaller && copy.Warning==20,"reload suggestion settings");
        }finally{System.IO.File.Delete(path);System.IO.File.Delete(path+".bak");}
        prefs.preferSmaller=false;prefs.warningPercent=0;
        Check(find().profile==a[4],"four exhausted accounts");
        a[3].plan="Pro";Check(find().profile==a[3],"Pro ranked by week");a[3].plan="Plus";
        var activeSample=a[0].measured;
        a[0].measured=now;
        Profiles.CheckPoll(a[0],Guid.NewGuid());
        Check(find()==null,"same second failed active poll blocks advice");
        a[0].measured=activeSample;a[0].pollFailed=a[0].stale=false;
        s.refreshFloor=now.AddSeconds(1);a[4].measured=now.AddSeconds(1);
        Check(QuotaAdvice.Find(s,prefs,now.AddSeconds(1))==null,"failed active refresh blocks suggestion");
        s.refreshFloor=DateTime.MinValue;a[4].measured=now;
        a[1].five=100;a[1].week=0;Check(find().profile==a[4],"zero week excludes full short window");
        a[1].week=45;Check(find().profile==a[1],"largest minimum");
        prefs.preferSmaller=true;Check(find().profile==a[4],"use smaller viable reserve");
        a[4].week=5;Check(find().profile==a[1],"skip another low profile");
        a[1].measured=now.AddMinutes(-6);Check(find()==null,"old candidate");
        a[1].measured=now.AddSeconds(1);Check(find()==null,"future clock");
        a[1].measured=now;a[1].fiveReset=now;Check(find()==null,"already reset");
        a[1].five=null;a[1].fiveReset=null;Check(find()==null,"unknown window on Plus");
        a[1].plan="Pro";Check(find().profile==a[1],"weekly only Pro");
        a[1].stale=true;Check(find()==null,"stale flag");a[1].stale=false;
        s.working=Operation.Switch;Check(find()==null,"never suggest during switch");s.working=Operation.None;
        a[1].email=a[0].email;Check(find()==null,"duplicate email");
        a[1].email="demo@example.com";s.data.quota.five=6;Check(find()==null,"threshold");
        s.data.quota.week=0;Check(find().weekly,"weekly trigger");
        s.data.quota.month=40;Check(find()==null,"no cross-period guess");
        s.data.quota.month=null;s.data.quota.weekReset=now;Check(find()==null,"reset trigger");
        s.data=new Snapshot();
        s.data.MergeQuota(new Row{time=now.AddMinutes(-7),week=0,weekReset=now.AddDays(1)});
        s.data.MergeQuota(new Row{time=now,five=90,fiveReset=now.AddHours(1)});
        Check(find()==null,"fresh short window does not revive stale weekly reading");
        s.data.MergeQuota(new Row{time=now,week=5,weekReset=now.AddDays(1)});
        Check(find()!=null,"new weekly reading");
        s.identity.active=Guid.Empty;Check(find()==null,"identity mismatch");
    }
    static void CheckAccounts(){
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var reg=new RegistryView{activeAccountID=a,accounts=new[]{new ProfileKey{id=a},new ProfileKey{id=b}}};
        var usage=new LocalUsage{remainingPercent=32,fiveHourRemainingPercent=0,resetCreditsRemaining=0,
            resetsAt=now.AddDays(1).ToString("o"),fiveHourResetsAt=now.AddHours(1).ToString("o")};
        var item=new Entry{profileID=b,fetchedAt=now.ToString("o"),usage=usage};
        var cache=new UsageView{entries=new[]{item}};
        var view=Profiles.Map(reg,cache,now);
        Check(view.slots[0].active && !view.slots[0].week.HasValue,"current quota unknown");
        Check(view.slots[1].week==32 && view.slots[1].five==0 && view.slots[1].credits==0,"zero and quotas");
        Check(Profiles.Valid(view.slots,b,a),"target valid");
        Check(!Profiles.Valid(view.slots,a,a) && !Profiles.Valid(view.slots,a,b),"wrong source");
        Check(!Profiles.Valid(view.slots,Guid.NewGuid(),a),"target missing");
        var aged=Profiles.Map(reg,cache,now.AddMinutes(21));
        Check(aged.slots[1].stale && aged.slots[1].week==32 && !aged.slots[1].credits.HasValue,"marked old quotas");
        Check(Profiles.Map(reg,cache,now.AddHours(2)).slots[1].five==null,"old expired bucket not shown");
        Check(Profiles.Map(reg,cache,now.AddDays(1)).slots[1].week==null,"old day hidden");
        var idle=new Snapshot();
        idle.UseActiveQuota(view,now);
        Check(idle.quota==null,"no other account fallback");
        reg.activeAccountID=b;
        var current=Profiles.Map(reg,cache,now);
        idle.UseActiveQuota(current,now);
        Check(idle.quota!=null && idle.quota.five==0 && idle.quota.week==32,"current fallback on idle screen");
        var noData=new Snapshot();
        noData.UseActiveQuota(current,now.AddMinutes(22));
        Check(noData.quota==null,"expired snapshot not promoted");
        var recent=new Snapshot{quota=new Row{time=now.AddSeconds(5),week=15}};
        recent.UseActiveQuota(current,now.AddSeconds(10));
        Check(recent.quota.week==15,"newer profile data wins");
        reg.activeAccountID=a;
        Check(Profiles.Map(reg,null,now).slots.Length==2,"no usage cache");
        view.slots[1].subscription="03.04.27";
        var fresh=Profiles.Map(reg,cache,now);
        fresh.KeepVisibleDates(view);
        Check(fresh.slots[1].subscription=="03.04.27" && fresh.slots[0].subscription==null,"dates by profile");
        usage.fiveHourResetsAt=now.AddSeconds(-1).ToString("o");
        Check(!Profiles.Map(reg,cache,now).slots[1].five.HasValue,"past reset");
        cache.entries=new[]{item,item};
        Check(!Profiles.Map(reg,cache,now).slots[1].week.HasValue,"duplicate usage");
        reg.activeAccountID=Guid.NewGuid();
        Check(Profiles.Map(reg,cache,now).slots.Length==0,"unconfirmed");
        reg.activeAccountID=a;reg.accounts[1].id=a;
        Check(Profiles.Map(reg,cache,now).slots.Length==0,"duplicate registration");
        reg.accounts=Enumerable.Range(0,101).Select(i=>new ProfileKey{id=Guid.NewGuid(),email=i+"@example.com"}).ToArray();
        reg.activeAccountID=reg.accounts[0].id;
        Check(Profiles.Map(reg,null,now).slots.Length==101,"existing overflow remains readable");
    }
    static string Event(string type,int sec){
        return "{\"timestamp\":\""+now.AddSeconds(sec).ToString("o")+"\",\"ordinal\":3,\"type\":\"event_msg\",\"payload\":{\"type\":\""+type+"\"}}\n";
    }
    static Row Read(string msg,out bool done){
        byte[] b=Encoding.UTF8.GetBytes(msg);
        return Counters.Parse(b,b.Length,false,now.AddSeconds(-120),now,out done);
    }
    static int WhitePixels(System.Windows.Media.Imaging.BitmapSource image,Rect area,int scale){
        var r=new Int32Rect((int)area.X*scale,(int)area.Y*scale,(int)area.Width*scale,(int)area.Height*scale);
        byte[] b=new byte[r.Width*r.Height*4];
        image.CopyPixels(r,b,r.Width*4,0);
        int n=0;
        for(int i=0;i<b.Length;i+=4)if(b[i]>185 && b[i+1]>185 && b[i+2]>185)n++;
        return n;
    }
    public static int Run(){
        try{
            CheckAccounts();AccountProjection();CheckAdvice();CheckTotals();CheckTaskTokens();
            Check(DeskPaths.StoreFor(@"C:\Dummy",false)==@"C:\Dummy\CodexDesk\Profiles","isolated store");
            Check(DeskPaths.StoreFor(@"C:\Dummy",true)==@"C:\Dummy\Codex Account Switcher","shared store");
            Check(!DeskPaths.Local(@"\\host\path") && !DeskPaths.Local(@"C:\Profiles\..\Other"),"refuse unsafe root");
            Check(DeskPaths.Local(@"E:\Каталог с пробелами\Desk"),"non-system drive");
            Check(DeskPaths.Same(@"C:\Profiles\A\",@"c:\profiles\a"),"case and trailing separator");
            bool d;
            string msg=Event("token_count",-5).Replace("\"token_count\"","\"token_count\",\"info\":{\"model_context_window\":475000,\"last_token_usage\":{\"input_tokens\":100,\"cached_input_tokens\":97}},\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":23,\"window_minutes\":300,\"resets_at\":1797800000},\"secondary\":{\"used_percent\":47,\"window_minutes\":10080,\"resets_at\":1798000000}}");
            LocalFixtures(msg);
            Row r=Read(Event("task_started",-15)+msg,out d);
            Check(r!=null && r.started && !d,"started");
            Check(r.Percent==97 && r.input==100 && r.window==475000,"metrics");
            Check(r.five==77 && r.week==53,"limits");
            var monthly=Read(msg.Replace(":10080",":43200"),out d);
            Check(monthly.monthDays==30 && monthly.month==53 && monthly.week==null,"explicit monthly duration");
            Check(Read(msg.Replace(":10080",":43201"),out d).month==null,"never guess the window");
            Check(Read(msg+Event("task_complete",0),out d).finished && d,"finished");
            Check(Read(msg+Event("task_started",-2)+Event("task_complete",0),out d)==null,"no carry-over");
            Check(Read(msg+Event("turn_aborted",0),out d)==null && d,"aborted");
            Check(Read(msg+Event("task_started",0),out d).input==null,"new turn");
            Check(Read(Event("token_count",-125),out d)==null,"before restart");
            Check(Read(msg.Replace("1797800000","1780000000"),out d).five==null,"expired");
            Check(Read(msg.Replace("codex","other"),out d).week==null,"other limit");
            Check(Read(msg.Replace(":97",":117"),out d).Percent==null,"invalid cached");
            Check(Read(msg.Replace(":23,",":100,"),out d).five==0,"zero");
            Check(Read(msg.Replace(":23,",":101,"),out d).five==null,"out of range");
            Check(Read(msg.Substring(0,msg.Length-12),out d)==null,"partial event");
            Check(Read(msg.Replace("event_msg","response_item"),out d)==null,"not metadata");
            Check(Read(Event("token_count",20),out d)==null,"future");
            Check(Read(Event("token_count",-1),out d).Percent==null,"missing");
            Check(Pulse.CanSync(false,false,false,false),"refresh ready");
            Check(!Pulse.CanSync(true,false,false,false) && !Pulse.CanSync(false,true,false,false)
                && !Pulse.CanSync(false,false,true,false) && !Pulse.CanSync(false,false,false,true),"no concurrent refresh");
            foreach(var scale in new[]{1,2,3}){
                var area=new Rect(-1800,-1000,1800,990);
                var fit=WindowPlacement.Fit(area,new Rect(-150,-20,714*scale,510*scale));
                Check(area.Contains(fit),"fits screen to the left and above");
            }
            Check(Source.Model("gpt-6.3-astra")=="GPT-6.3 Astra","preserve full model");
            Check(Shortcuts.Problem("RightShift","RightShift")!=null,"same key");
            Check(Shortcuts.Problem("Ctrl+Shift+D","RightShift")!=null,"Codex reserved");
            Check(Shortcuts.Problem("Ctrl+Space","LeftShift")!=null,"Skydive reserved");
            Check(Shortcuts.Problem("RightShift","LeftShift")==null,"separate shift");
            Check(DeskState.SwitchResult(15,aId,bId,bId)==Outcome.LaunchFailed,"committed not started");
            Check(DeskState.SwitchResult(14,aId,bId,Guid.Empty)==Outcome.Unknown,"unknown state");
            Check(DeskState.SwitchResult(14,aId,bId,aId)==Outcome.Unchanged,"old account verified");
            Check(DeskState.SwitchResult(0,aId,bId,bId)==Outcome.Success,"new account verified");
            CheckPatches();
            Program.Report("OK "+checks);return 0;
        }catch(Exception ex){Program.Report("Unit test failed {0}",ex);return 1;}
    }
    static readonly Guid aId=Guid.NewGuid(),bId=Guid.NewGuid();
}
}
