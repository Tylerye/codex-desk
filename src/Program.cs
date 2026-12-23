using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HarnessPanel {
static class Program {
    internal const string DesktopGate=@"Local\CodexDesk.Desktop.1";
    internal static Profiles ExampleProfiles(int count=10){
        var v=new Profiles{slots=new Slot[count],emptyStore=count==0};
        string[] names={"studio","nord","design","base","lab","work","test","orbit","nova","team"};
        for(int i=0;i<count;i++){
            int n=i%10;
            v.slots[i]=new Slot{id=i<9?Guid.Parse(new string((char)('1'+i),32)):new Guid(i+1,0,0,new byte[8]),
                active=i==0,email=names[n]+(i>=10?i.ToString():"")+"@example.com",
                age=(1+i%3)+" мин назад",subscription=DateTime.Now.AddDays(i+21).ToString("dd.MM.yy"),credits=i%3,
                five=new[]{72,98,45,0,63,84,69,31,76,99}[n],week=new[]{54,81,96,34,52,21,70,19,87,93}[n],
                measured=DateTime.UtcNow.AddMinutes(-1),fiveReset=DateTime.Now.AddHours(2+i*.5),weekReset=DateTime.Now.AddDays(1+i%5),
                plan=n==3?"Pro":n==5?"Free":"Plus"};
            if(n==3){v.slots[i].five=null;v.slots[i].fiveReset=null;}
            if(n==5){
                var free=v.slots[i];free.subscription=null;free.monthDays=30;
                free.month=free.week;free.monthReset=DateTime.Now.AddDays(18);free.ApplyPeriod();
            }
        }
        return v;
    }
    internal static Snapshot Sample(DateTime now,string scenario=""){
        var s=new Snapshot{status=null};
        string[] names={"Обновить дизайн панели","Проверить смену аккаунта","Собрать очередь треков","Добавить фильтр по датам"};
        int count=scenario=="wait" || scenario=="done" || scenario=="loose"?1:4;
        for(int i=0;i<count;i++){
            string project=scenario=="loose"?"Без проекта":new[]{"Студия Север","Студия Север","Плеер","Афиша"}[i];
            long? n=scenario=="wait"?(long?)null:new long[]{103800,46200,64600,168500}[i];
            s.Add(new Row{id="thread"+i,projectKey=scenario=="loose"?"":project,project=project,
                title=scenario=="loose"?"Выбрать название приложения":names[i],model=i==1?"GPT-6.2 Sol":"GPT-6.3 Astra",
                effort=new[]{"Medium","High","High","Low"}[i],time=now.AddSeconds(-8-i*6),input=n,window=i==1?380000:475000,
                taskTokens=n.HasValue?(long?)new long[]{1248390,82736,316585,625442}[i]:null,
                cache=n*new int[]{78,51,45,91}[i]/100,finished=scenario=="done"||scenario=="loose",five=72,week=54,
                fiveReset=now.AddMinutes(81),weekReset=now.AddDays(4)});
        }
        return s;
    }
    public static void Report(string format,params object[] values){
        try{Console.WriteLine(format,values);}catch(IOException){}catch(ObjectDisposedException){}
    }
    [STAThread] public static int Main(string[] args){
        try{return Run(args);}
        catch(Exception e){
            string kind=e.GetBaseException().GetType().Name;
            if(args.Length==0 || args[0]=="--demo")
                MessageBox.Show("Не удалось открыть панель\nКод ошибки "+kind,"Codex Desk",MessageBoxButton.OK,MessageBoxImage.Warning);
            else if(args[0]=="--test"||args[0]=="--ui-test"||args[0]=="--preview")Report("{0}",e);
            else Report("Failed: {0}",kind);
            return 1;
        }
    }
    static int Run(string[] args){
        string mode=args.Length>0?args[0]:"";
        if(mode==Startup.Watch || mode==Startup.Next){
            long original=0;
            if(mode==Startup.Next){
                if(args.Length==1)original=ClientWindow.RunningSince();
                else if(args.Length!=2 || !long.TryParse(args[1],out original) || original<0)return 2;
            }
            if(!Startup.WaitForClient(original))return 0;
            return OpenWindow(mode,args);
        }
        if(mode=="--export-icon"){
            var icon=TaskbarMark.Render(new Art(new Appearance{palette=6}),new Mark());
            using(var output=new FileStream("Desk.ico",FileMode.CreateNew))output.Write(icon,0,icon.Length);
            return 0;
        }
        if(mode=="--apply-patch")return UpdateProcess.Apply(args);
        if(mode=="--offline-patch-test")return Tests.OfflinePatch();
        if(mode=="--rehearse-patch" && args.Length==2)return Tests.Rehearse(args[1]);
        if(mode=="--verify-patch" && args.Length==2)return Patch.Verify(args[1]);
        if(mode=="--test")return Tests.Run();
        if(mode=="--home-check")return Profiles.CheckHome();
        if(mode=="--pipe-test"){
            int rc=Profiles.Request(new Guid("22222222-2222-2222-2222-222222222222"),new Guid("11111111-1111-1111-1111-111111111111"),"fake@example.com",true);
            Report("Fixture result={0}",rc);return rc;
        }
        if(mode=="--voice-test")return Tests.Voice();
        if(mode=="--voice-status")return VoiceDiagnostics.Check();
        if(mode=="--ui-test")return Tests.Confirmation();
        if(mode=="--preview")return Tests.Preview();
        if(mode=="--icon-check")return Tests.IconCheck();
        if(mode=="--screen-test")return Tests.Screens();
        if(mode=="--bench")return Tests.Benchmark();
        if(mode=="--profiles")return Profiles.Probe();
        if(mode=="--read-check"){
            var before=Profiles.Stamp();var profiles=Profiles.Get();var login=Profiles.Inspect();
            bool confirmed=login.Connected && profiles.slots.Any(x=>x.active && x.id==login.active);
            Report("Profiles={0} Confirmed={1} CheckCode={2}",profiles.slots.Length,confirmed,login.code);
            if(!confirmed)return 1;
            var r=new Source.Reader();
            var data=r.Get(profiles,DateTime.MinValue,null);
            int initialReads=r.FilesRead;
            var again=r.Get(profiles,DateTime.MinValue,null);
            Report("Rows={0} ProjectMatches={1} ModelLabels={2} Titles={3} InitialReads={4} AdditionalReads={5}",
                data.rows.Count,data.rows.Count(x=>!String.IsNullOrEmpty(x.projectKey)),
                data.rows.Count(x=>x.model!="Модель неизвестна"),data.rows.Count(x=>x.title!="Чат без названия"),initialReads,r.FilesRead-initialReads);
            Report("ActiveRows={0} CompletedRows={1} QuietRows={2}",data.rows.Count(x=>!x.finished&&!x.quiet),
                data.rows.Count(x=>x.finished),data.rows.Count(x=>x.quiet));
            return before!=null && before==Profiles.Stamp() && data.launch==again.launch?0:1;
        }
        if(mode=="--check"){
            var s=Source.Get();Report("Readable={0}, rows={1}",s.status!="Данные недоступны",s.rows.Count);
            foreach(var r in s.rows)Report("Input={0} Window={1} CachedPct={2} FiveLeft={3} WeekLeft={4}",r.input,r.window,r.Percent,r.five,r.week);
            return s.status=="Данные недоступны"?1:0;
        }
        return OpenWindow(mode,args);
    }
    // Do not initialize the WPF application while waiting for Codex.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int OpenWindow(string mode,string[] args){
        Guid finished=Guid.Empty;
        bool installed=mode=="--patch-done" || mode=="--patch-rolled-back";
        if(installed && (args.Length!=2 || !Guid.TryParseExact(args[1],"N",out finished)))return 2;
        bool watch=mode==Startup.Watch || mode==Startup.Next;
        if(!installed && !watch && mode!="" && mode!="--demo" && mode!="--smoke")return 2;
        bool demo=mode=="--demo" || mode=="--smoke";
        string suffix=mode=="--smoke"?".Smoke."+Guid.NewGuid().ToString("N"):demo?".Demo":"";
        // A test build must not activate a different copy's demo or the live Desk.
        if(mode=="--demo" && args.Length>1 && args[1]=="tour")
            suffix+="."+DeskSettings.Opaque(DeskPaths.AppRoot.ToUpperInvariant()).Substring(0,16);
        bool first;
        using(var gate=new Mutex(true,DesktopGate+suffix,out first))
        using(var activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexDesk.Activate.1"+suffix)){
            if(!first){if(mode=="" || mode=="--demo")activate.Set();return 3;}
            if(!demo){Startup.StopWaiting();ShellIdentity.Initialize();}
            var app=new Application();
            var win=new Pulse(demo,demo && args.Length>1?args[1]:"",mode=="--smoke",!demo,mode!="--smoke" && !(demo && args.Length>1 && args[1]=="tour"));
            if(mode=="--demo" && args.Length==3 && args[1]=="tour" && args[2]=="accounts")win.Navigate(true);
            win.startHidden=watch && !win.settings.showOnStartup;
            if(win.startHidden){win.ShowActivated=false;win.Opacity=0;}
            if(installed)win.Loaded+=(o,e)=>{
                bool ok=mode=="--patch-done";
                UpdateProcess.Finish(finished,ok);
                if(!ok)MessageBox.Show("Обновление отменено\nВосстановлена прежняя версия","Codex Desk");
            };
            var listen=ThreadPool.RegisterWaitForSingleObject(activate,(obj,timeout)=>{
                if(!win.Dispatcher.HasShutdownStarted)win.Dispatcher.BeginInvoke(new Action(()=>{
                    win.RestoreDesk();
                }));
            },null,Timeout.Infinite,false);
            if(mode=="--smoke"){
                var clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
                clock.Tick+=(o,e)=>{clock.Stop();win.Close();};clock.Start();
            }
            bool ending=false;
            app.SessionEnding+=(o,e)=>{ending=true;win.exitRequested=true;};
            try{
                int result=app.Run(win);
                if(!demo && !ending && result==0 && !win.installing)Startup.WaitAfterClose();
                return result;
            }finally{listen.Unregister(null);}
        }
    }
}
}
