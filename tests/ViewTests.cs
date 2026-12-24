using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace HarnessPanel {
partial class Pulse {
    internal RenderTargetBitmap Capture(double scale){
        var size=new Size(Width,Height);
        root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();AlignLens(false);
        var image=new RenderTargetBitmap((int)Math.Ceiling(Width*scale),(int)Math.Ceiling(Height*scale),
            96*scale,96*scale,PixelFormats.Pbgra32);
        image.Render(root);image.Freeze();return image;
    }
    internal Rect Bounds(string name){
        var b=Control(name);
        return new Rect(b.TranslatePoint(new Point(),root),b.RenderSize);
    }
    internal void RefreshStyle(){ApplyArt();}
    internal string PreviewColor(string hex,bool shine=false){
        if(!snapshotMode || colorInput==null)throw new InvalidOperationException();
        colorInput.Text=hex;
        return previewArt==null?null:shine?previewArt.shine:previewArt.main;
    }
    internal bool HasDraft { get {return previewArt!=null;} }
    internal bool FlatHeader(string id){return Control(id).Template==textAction && Control(id).ToolTip==null;}
    internal bool FooterVisible { get {return feedback.Visibility==Visibility.Visible;} }
    internal void TestKey(string key){PickKey(key);}
    internal void SimulateRelease(bool present){
        if(!demo)throw new InvalidOperationException();
        available=present?new Release{version=new Version(1,1,1),length=160000}:null;
        releaseStatus=present?"Доступна 1.1.1  157 КБ":null;
        UpdateStatus();
    }
    internal double ProjectOverflow {get{return projectScroll==null?0:projectScroll.ScrollableHeight;}}
    internal bool HasButton(string key){return controls.ContainsKey(key);}
    internal int VisibleChatCount {get{return rows.Count;}}
    internal double HiddenHeight { get {root.UpdateLayout();return viewport.ScrollableHeight;} }
    internal void CurrentSample(bool failed){
        if(!snapshotMode || !demo)throw new InvalidOperationException();
        var slot=state.Current;
        slot.pollFailed=failed;
        slot.pollCode=failed?"unknown":null;
        slot.five=slot.week=null;slot.measured=null;
        UpdateHome(new Snapshot{status="Начни задачу в Codex, чтобы увидеть расход токенов"});
    }
    internal void TotalsSample(bool split){
        state.profiles=Program.ExampleProfiles(4);
        var rows=state.profiles.slots;
        for(int i=0;i<4;i++){
            var slot=rows[i];
            slot.plan=split && i>=2?"Plus":"Team";
            slot.five=i==0?14:i==1?0:80;slot.week=i==0?70:85;
            slot.fiveReset=DateTime.UtcNow.AddHours(2);slot.measured=DateTime.UtcNow;
        }
        var snapshot=new Snapshot();
        snapshot.UseActiveQuota(state.profiles,DateTime.UtcNow);
        UpdateHome(snapshot);
    }
    internal bool TestPageScroll(){
        root.UpdateLayout();
        viewport.ScrollToBottom();root.UpdateLayout();
        bool reached=viewport.VerticalOffset>=viewport.ScrollableHeight-1;
        viewport.ScrollToTop();root.UpdateLayout();
        return reached && viewport.VerticalOffset<=1;
    }
    internal bool HeadingVisible {
        get{
            var title=((Grid)header.Child).Children.OfType<TextBlock>().Single();
            var width=title.ActualWidth;var copy=Txt(title.Text,title.FontSize,null,600);copy.FontFamily=art.font;
            copy.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            return width>=copy.DesiredSize.Width-1;
        }
    }
}
static partial class Tests {
    static void Image(Pulse w,string name,double scale=2){
        var image=w.Capture(scale);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
        using(var output=new FileStream("Codex-Desk-"+name+".png",FileMode.CreateNew))enc.Save(output);
        Program.Report("{0} {1} x {2}",name,image.PixelWidth,image.PixelHeight);
    }
    public static int Preview(){
        var a=new Application();var w=new Pulse(true,"",true);
        foreach(var item in new[]{"home","accounts","welcome","settings","icons","wait","done","error","missing"}){
            w.Scenario(item);w.Draw();Image(w,item);
        }
        w.Scenario("accounts");w.state.profiles=Program.ExampleProfiles(7);w.Draw();Image(w,"seven");
        w.Scenario("failed");w.Draw();Image(w,"poll-errors",1);
        w.Scenario("mismatch");w.Draw();Image(w,"mismatch");
        var previousTheme=w.settings.theme;
        w.settings.theme=new Appearance{palette=7,font=1};w.RefreshStyle();
        w.Scenario("loggedout");w.Draw();Image(w,"loggedout",1);
        w.previewWidth=320;w.Draw();Image(w,"loggedout-small",1);w.previewWidth=0;
        w.Scenario("saved");w.Draw();Image(w,"different",1);
        w.Scenario("conflict");w.Draw();Image(w,"conflict",1);
        w.previewWidth=320;w.Draw();Image(w,"conflict-small",1);w.previewWidth=0;
        w.Scenario("failed");w.Draw();Image(w,"failed",1);
        w.Scenario("first-failure");w.Draw();Image(w,"first-failure",1);
        w.settings.theme=previousTheme;w.RefreshStyle();
        w.Scenario("saved");w.Draw();Image(w,"saved");
        SharedSpace(w,true);Image(w,"recovery-spaces",1);
        SharedSpace(w,false);Image(w,"recovery-new",1);
        w.Scenario("accounts");w.state.profiles=Program.ExampleProfiles(1);
        w.state.Current.five=w.state.Current.week=w.state.Current.credits=null;
        w.state.Current.fiveReset=w.state.Current.weekReset=null;
        w.quotaProblem=Profiles.Result.Diagnosis("missing");w.state.notice="Лимиты не получены";w.Draw();Image(w,"quota-error");
        w.quotaProblem=null;w.Click("add");Image(w,"add-options");
        w.Scenario("one");w.Navigate(false);w.CurrentSample(false);w.CurrentSample(true);Image(w,"current-retry",1);
        w.Scenario("accounts");w.Draw();w.Click("slot:"+w.state.profiles.slots[1].id);
        w.state.page=Screen.Error;w.state.error=Profiles.Status(31,true)+"\n"+Profiles.Hint(31);w.Draw();Image(w,"switch-retry",1);
        w.Scenario("done");w.Draw();w.Click("limits:1");
        w.TotalsSample(false);w.TotalsSample(true);Image(w,"totals-refreshed",1);
        w.Scenario("done");w.Draw();w.Click("limits:1");Image(w,"totals");Image(w,"summary",1);
        w.settings.theme.light=true;w.RefreshStyle();w.Draw();Image(w,"totals-light",1);
        w.settings.theme.light=false;w.RefreshStyle();w.Draw();
        w.previewWidth=320;w.Draw();Image(w,"totals-small");w.previewWidth=0;
        w.settings.theme=new Appearance{font=1,palette=7};w.RefreshStyle();
        w.Scenario("tour");w.Draw();Image(w,"workspaces",1);
        w.Click("advice");Image(w,"business",1);w.Click("cancel");
        w.Click("accounts");Image(w,"spaces-list",1);
        w.Click("view:0");Image(w,"list",1);w.Click("sort");Image(w,"sorting",1);w.Click("pick:sort1");
        w.Click("plans");Image(w,"list-plans",1);
        w.Click("view:1");Image(w,"grid-plans",1);
        w.settings.theme.light=true;w.RefreshStyle();w.Draw();Image(w,"grid-light",1);
        w.previewWidth=571;w.Draw();Image(w,"grid-571",1);w.previewWidth=0;
        w.settings.theme.light=false;w.RefreshStyle();
        w.settings.accountGrid=null;w.settings.groupPlans=false;w.settings.accountOrder=0;w.Click("back");w.Click("limits:1");Image(w,"tour-totals",1);
        w.state.profiles.slots[3].measured=null;w.Draw();Image(w,"partial",1);
        w.previewWidth=320;w.Draw();Image(w,"north-small",1);w.previewWidth=0;
        w.Click("settings");Image(w,"north-settings",1);
        w.previewWidth=320;w.Draw();Image(w,"narrow-settings",1);w.previewWidth=0;w.Draw();
        w.Click("section:Appearance");w.Click("section:Voice");w.Click("section:Startup");w.Click("section:Suggestions");Image(w,"north-updates",1);
        w.Click("section:Startup");w.Click("notifyLimit");w.Click("notifyTray");Image(w,"notifications",1);
        w.Click("notifyLimit");w.Click("notifyTray");w.Click("section:Startup");
        w.Click("section:Startup");w.Click("section:Suggestions");w.Click("section:Appearance");
        w.Click("tone:4");w.Click("primary");w.PreviewColor("2575CD");Image(w,"preview",1);w.Click("pick:cancel");
        w.Click("tone:7");w.Click("section:Voice");w.Click("light");Image(w,"north-light",1);
        w.Click("tone:6");Image(w,"linear-light",1);
        w.settings.theme=new Appearance();w.RefreshStyle();
        w.Scenario("advice");w.Draw();Image(w,"advice");
        Image(w,"offer",1);w.Click("advice");Image(w,"switch-confirm",1);w.Click("back");
        w.Click("settings");w.Click("section:Appearance");w.Click("section:Voice");w.Click("section:Suggestions");Image(w,"personal");
        w.previewWidth=320;w.Click("order:1");Image(w,"personal-small");w.Click("order:0");
        w.Click("back");w.Draw();Image(w,"advice-small");
        w.previewWidth=0;w.settings.suggestProfile=false;w.settings.Expanded=SettingsSection.Appearance|SettingsSection.Voice;
        w.Scenario("six");w.Draw();w.Click("manage");Image(w,"deletion");
        w.Click("slot:"+w.state.profiles.slots[1].id);Image(w,"remove");
        w.Scenario("settings");w.Draw();w.Click("reset");Image(w,"reset");w.Click("pick:cancel");
        w.Click("section:Startup");w.Click("section:Appearance");w.Click("section:Voice");Image(w,"startup",1);
        w.Click("section:Appearance");w.Click("section:Voice");w.SimulateRelease(true);w.Click("release");Image(w,"update");w.Click("pick:cancel");w.SimulateRelease(false);w.Click("section:Startup");
        w.Click("font");Image(w,"fonts");
        w.Click("pick:0");w.Click("tone:4");Image(w,"gradient");
        w.Click("primary");Image(w,"color");w.Click("pick:cancel");w.Click("tone:0");
        w.Click("light");w.Click("font");Image(w,"fonts-light");w.Click("pick:0");w.Click("light");
        w.settings.marks[0].color="8726C3";w.settings.marks[0].own=true;
        w.settings.marks[1].color="FF0022";w.settings.marks[1].shape=0;
        w.Click("tone:1");w.settings.marks[0].own=true;w.Click("icons");Image(w,"sources");w.Click("back");
        w.Click("tone:6");w.settings.theme.font=1;w.settings.marks[0].shape=0;w.settings.marks[1].shape=1;
        w.RefreshStyle();w.Draw();Image(w,"linear");
        w.settings.theme.primary="20212A";w.settings.theme.shine="4C568A";
        w.settings.suggestProfile=true;w.settings.warningPercent=10;w.settings.enabled[0]=w.settings.enabled[1]=true;
        w.Click("tone:4");Image(w,"custom-default");
        w.Click("theme:0");w.Click("tone:7");w.Click("theme:1");w.Click("tone:4");Image(w,"saved-themes",1);
        w.Click("theme:0");Image(w,"choose-theme",1);w.Click("pick:use");
        w.Scenario("done");w.Draw();Image(w,"focus",1);
        w.Click("accounts");w.settings.accountGrid=true;w.settings.accountOrder=1;
        w.accountScroll=null;w.state.profiles=Program.ExampleProfiles(7);w.Draw();Image(w,"columns",1);
        w.settings.accountGrid=null;w.settings.accountOrder=0;w.Scenario("settings");w.Draw();
        w.Click("section:Appearance");w.Click("section:Voice");Image(w,"folded");
        w.Click("section:Suggestions");Image(w,"custom-suggestions");
        w.settings.Expanded=SettingsSection.Appearance|SettingsSection.Voice;
        w.settings.suggestProfile=false;w.settings.warningPercent=0;w.settings.enabled[0]=w.settings.enabled[1]=false;w.Draw();
        w.Click("tone:0");w.settings.theme.font=0;w.RefreshStyle();
        w.settings.marks=new[]{new Mark(),new Mark()};
        w.Scenario("done");w.Draw();w.Click("group:Студия Север");w.Click("group:Студия Север");Image(w,"expanded");
        w.Scenario("home");w.state.data.rows.Clear();w.state.data.status=Source.Waiting;w.Draw();Image(w,"idle");
        w.Scenario("accounts");w.Draw();w.Click("slot:"+w.state.profiles.slots[1].id);Image(w,"switch");
        w.previewWidth=320;w.Scenario("accounts");w.Draw();Image(w,"narrow");
        w.Scenario("settings");w.Draw();Image(w,"settings-small");w.Click("bind:0");Image(w,"keys");
        w.Scenario("home");w.Draw();Image(w,"compact");
        w.Click("settings");w.Click("light");w.Click("back");Image(w,"light");
        w.Click("settings");w.Click("light");w.Click("tone:5");w.Click("back");Image(w,"black");
        w.Close();a.Shutdown();return 0;
    }
    public static int Benchmark(){
        var a=new Application();var w=new Pulse(true,"",true);var sw=Stopwatch.StartNew();
        for(int i=0;i<100;i++){w.Click("chat:thread"+(i%4));w.UpdateLayout();}
        Program.Report("100 chat changes {0} ms",sw.ElapsedMilliseconds);
        w.Click("accounts");sw.Restart();
        for(int i=0;i<100;i++){w.Click("manage");w.UpdateLayout();}
        Program.Report("100 management toggles {0} ms",sw.ElapsedMilliseconds);
        w.Close();a.Shutdown();return 0;
    }
    static void Layouts(Pulse w){
        var screens=new[]{"totals","home","accounts","welcome","settings","icons","wait","done","error","missing","six","loose","mismatch","saved"};
        int count=0;
        foreach(double width in new[]{320d,358,359,395,396,410,414,570,571,704}){
            w.previewWidth=width;w.previewHeight=930;
            for(int j=0;j<4;j++){
                w.settings.theme=new Appearance{font=j,light=j%2==1,palette=j==2?5:j};
                w.RefreshStyle();
                foreach(string screen in screens){
                    w.Scenario(screen=="totals"?"done":screen);w.allLimits=screen=="totals";w.Draw();
                    string tag=screen+" width="+width+" font="+j;
                    Check(w.HiddenHeight<=1,"clipped page "+tag+" "+w.HiddenHeight+" window="+w.WindowState+" requested="+w.Height+" actual="+w.ActualHeight+" visible="+w.IsVisible);
                    Check(w.HeadingVisible,"clipped title "+tag);
                    Check(w.Width<=width && w.Height<=930 && w.Height>200,"window "+tag);
                    if(screen=="home"){
                        Check(w.Bounds("accounts").Bottom<=w.Height-10,"visible navigation "+tag);
                        Check(w.Bounds("settings").Left-w.Bounds("accounts").Right>=7,"settings gap "+tag);
                    }
                    if(screen=="settings"){
                        Check(w.Bounds("voice:0").Left-w.Bounds("bind:0").Right==8,"binding gap "+tag);
                        Check(w.Bounds("tone:4").Right<=width-12 && w.Bounds("tone:0").Left>78,"palette fits "+tag);
                        Check(w.Bounds("settingsContact").Bottom<=w.Height,"settings contact fits "+tag);
                    }
                    count++;
                }
            }
        }
        Program.Report("Checked {0} layouts",count);
        int north=0;
        foreach(double width in new[]{320d,376,414}){
            w.previewWidth=width;
            for(int j=0;j<4;j++)foreach(bool light in new[]{false,true}){
                w.settings.theme=new Appearance{font=j,light=light,palette=7};
                w.RefreshStyle();
                foreach(string screen in screens){
                    w.Scenario(screen=="totals"?"done":screen);w.allLimits=screen=="totals";w.Draw();
                    Check(w.HeadingVisible && w.Width<=width && w.Height<=930 && w.HiddenHeight<=2.1,
                        "north "+screen+" "+width+" "+j+" "+light+" "+w.HiddenHeight);
                    north++;
                }
            }
        }
        w.previewWidth=320;w.previewHeight=600;w.Scenario("done");w.allLimits=true;w.Draw();
        Check(w.HiddenHeight>0 && w.TestPageScroll(),"small totals scroll down and back");
        w.previewHeight=930;
        Program.Report("Checked {0} North combinations and small-screen scroll",north);
        w.settings.theme=new Appearance();w.RefreshStyle();
        w.previewWidth=414;w.Scenario("home");w.Draw();
        foreach(double scale in new[]{1,1.25,1.5,2}){
            var bitmap=w.Capture(scale);
            int stride=4*bitmap.PixelWidth;
            var data=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(data,stride,0);
            Check(data[3]==0 && data[stride-1]==0 && data[data.Length-1]==0 && data[data.Length-stride+3]==0,"transparent corners "+scale);
            int gap=0;
            for(int y=0;y<bitmap.PixelHeight-1;y+=3)
                for(int x=0;x<bitmap.PixelWidth-1;x+=3)
                    if((x>32*scale && x<bitmap.PixelWidth-32*scale || y>32*scale && y<bitmap.PixelHeight-32*scale) &&
                        data[y*stride+4*x+3]<253)gap++;
            Check(gap==0,"opaque body "+scale+" "+gap);
            Check(bitmap.PixelWidth==(int)Math.Ceiling(w.Width*scale),"dpi "+scale);
        }
        double h=w.Height;
        w.Click("settings");w.Click("light");w.Click("back");
        Check(w.Height==h && w.HiddenHeight<1,"same layout after theme switch");
        w.previewHeight=420;w.Scenario("home");w.Draw();
        Check(w.Bounds("accounts").Bottom<420,"short screen nav");
        w.Scenario("accounts");w.Draw();
        Check(w.Bounds("sync").Bottom<420,"short screen action");
        w.state.profiles.slots[1].email=new string('a',64)+"@example.com";
        w.Click("slot:"+w.state.profiles.slots[1].id);
        Check(w.Bounds("confirm").Bottom<=420 && w.HiddenHeight<1,"long email confirmation");
        w.settings.theme=new Appearance();w.RefreshStyle();
    }
    static void TestTaskbar(){
        var mark=new Mark();var art=new Art(new Appearance());
        var bytes=TaskbarMark.Render(art,mark);
        using(var ms=new MemoryStream(bytes)){
            var decoder=new IconBitmapDecoder(ms,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            Check(decoder.Frames.Count==10 && decoder.Frames[0].PixelWidth==16 && decoder.Frames.Last().PixelWidth==256,"ICO directories");
        }
        mark.shape=2;Check(!bytes.SequenceEqual(TaskbarMark.Render(art,mark)),"ChatGPT differs from terminal");
        var tmp=Path.Combine(Path.GetTempPath(),"Desk-Taskbar-"+Guid.NewGuid().ToString("N"));
        string lnk=Path.Combine(tmp,"Codex Desk.lnk");
        Directory.CreateDirectory(tmp);
        object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try{
            Func<object> load=()=>shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{lnk});
            string exe=Path.Combine(DeskPaths.AppRoot,"CodexDesk.exe");
            object obj=load();
            obj.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,obj,new object[]{exe});
            obj.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,obj,null);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(obj);
            string startup=Path.Combine(tmp,"test-start.lnk");
            Check(!TaskbarMark.StartupLink(startup,exe,null) && !File.Exists(startup),"opt in only");
            Check(TaskbarMark.StartupLink(startup,exe,true) && TaskbarMark.StartupLink(startup,exe,null),"enable test shortcut");
            bool refused=false;
            try{TaskbarMark.StartupLink(startup,exe+"other",false);}catch(IOException){refused=true;}
            Check(refused && File.Exists(startup),"leave other launcher intact");
            Check(!TaskbarMark.StartupLink(startup,exe,false) && !File.Exists(startup),"remove own launcher");
            var missing=Path.Combine(tmp,"old","CodexDesk.exe");
            Check(TaskbarMark.StartupLink(startup,missing,true) && TaskbarMark.CanRepair(startup,exe),"recognize moved Desk");
            var oldBytes=File.ReadAllBytes(startup);
            TaskbarMark.Repair(startup,exe,tmp);
            var backup=Directory.GetFiles(tmp,"*.bak").Single();
            Check(File.ReadAllBytes(backup).SequenceEqual(oldBytes) && TaskbarMark.StartupLink(startup,exe,null),"repair and keep old link");
            File.Delete(backup);
            refused=false;
            try{TaskbarMark.Repair(startup,missing,tmp);}catch(IOException){refused=true;}
            Check(refused && TaskbarMark.StartupLink(startup,exe,null),"leave another existing install intact");
            var unchanged=File.ReadAllBytes(startup);
            try{TaskbarMark.StartupLink(startup,missing,true);Check(false,"must refuse old launcher");}
            catch(OtherLauncher){Check(unchanged.SequenceEqual(File.ReadAllBytes(startup)),"specific existing copy warning");}
            TaskbarMark.StartupLink(startup,exe,false);
            Check(Startup.ShouldStart(0,12) && !Startup.ShouldStart(0,0) && !Startup.ShouldStart(13,13) &&
                Startup.ShouldStart(13,21) && !Startup.ShouldStart(13,0),"startup only on new instance");
            Check(!TaskbarMark.UpdateLink(lnk,exe+"other",tmp,TaskbarMark.Render(art,mark)),"never touch another pin");
            Check(!TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark),true) &&
                Directory.GetFiles(tmp,"*.ico").Length==0,"diagnostic never writes");
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)),"bind test shortcut");
            int notifications=0;
            Action notify=()=>notifications++;
            byte[] pinnedBytes=TaskbarMark.Render(art,mark);
            string stamp=TaskbarMark.ImageKey(pinnedBytes);
            Check(TaskbarMark.NotifyPin(null,pinnedBytes,()=>TaskbarMark.UpdateLink(lnk,exe,tmp,pinnedBytes,true),notify)
                && notifications==1,"migrate existing pinned icon once");
            Check(!TaskbarMark.NotifyPin(stamp,pinnedBytes,()=>true,notify) && notifications==1,"no refresh on identical startup");
            Check(!TaskbarMark.NotifyPin(null,pinnedBytes,()=>false,notify) && notifications==1,"no refresh for absent or foreign pin");
            Check(TaskbarMark.NotifyPin(stamp,TaskbarMark.Render(new Art(new Appearance{palette=6}),mark),()=>true,notify)
                && notifications==2,"refresh Windows after palette changes");
            string launch=Path.Combine(tmp,"Local.lnk");
            Check(TaskbarMark.EnsureLauncher(launch,exe,tmp,TaskbarMark.Render(art,mark)) &&
                TaskbarMark.UpdateLink(launch,exe,tmp,TaskbarMark.Render(art,mark),true),"launcher created without existing pin");
            Check(!TaskbarMark.EnsureLauncher(launch,exe+"other",tmp,TaskbarMark.Render(art,mark)),"no changes to other targets");
            string first=Directory.GetFiles(tmp,"Desk-*.ico").Single();
            Check(File.ReadAllBytes(first).SequenceEqual(TaskbarMark.Render(art,mark)),"rendered shape");
            Check(ShellMatches(lnk,art,mark),"initial pin in Windows");
            string last=first;
            foreach(int shape in new[]{1,0,2,0}){
                mark.shape=shape;
                Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)),"switch icon");
                string current=Directory.GetFiles(tmp,"Desk-*.ico").Single();
                Check(!DeskPaths.Same(current,last) && File.ReadAllBytes(current).SequenceEqual(TaskbarMark.Render(art,mark)),
                    "unique file for each icon");
                obj=load();
                string icon=(string)obj.GetType().InvokeMember("IconLocation",System.Reflection.BindingFlags.GetProperty,null,obj,null);
                string target=(string)obj.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,obj,null);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(obj);
                Check(DeskPaths.Same(target,exe) && icon.Contains(Path.GetFileName(current)),"same target with correct pin");
                Check(ShellMatches(lnk,art,mark),"updated pin in Windows");
                Check(TaskbarMark.EnsureLauncher(launch,exe,tmp,TaskbarMark.Render(art,mark)) &&
                    ShellMatches(launch,art,mark),"launcher follows the new mark");
                last=current;
            }
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)) && File.Exists(last),"repeat icon");
            File.Delete(last);
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)) && File.Exists(last),"repair missing cache");
            mark.own=true;mark.color="9425AB";
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)) && ShellMatches(lnk,art,mark),"pin changes color");
            mark.fill=false;
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,TaskbarMark.Render(art,mark)) && ShellMatches(lnk,art,mark),"pin without fill");
            var currentIcon=Directory.GetFiles(tmp,"Desk-*.ico").Single();
            var original=File.ReadAllBytes(currentIcon);
            File.WriteAllBytes(currentIcon,new byte[]{1,2,3});
            Check(!TaskbarMark.UpdateLink(lnk,exe,tmp,original) && new FileInfo(currentIcon).Length==3,"leave modified file alone");
            File.Delete(currentIcon);
            Action<string,string> setLink=(file,args)=>{
                var pin=load();
                try{
                    var flags=System.Reflection.BindingFlags.SetProperty;
                    pin.GetType().InvokeMember("IconLocation",flags,null,pin,new object[]{file+",0"});
                    pin.GetType().InvokeMember("Arguments",flags,null,pin,new object[]{args});
                    pin.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,pin,null);
                }finally{System.Runtime.InteropServices.Marshal.FinalReleaseComObject(pin);}
            };
            string legacy=Path.Combine(tmp,"Desk-B.ico");
            File.WriteAllBytes(legacy,bytes);setLink(legacy,"--demo");
            Check(!TaskbarMark.UpdateLink(lnk,exe,tmp,original),"leave shortcut with arguments alone");
            setLink(Path.Combine(tmp,"Other.ico"),"");
            Check(!TaskbarMark.UpdateLink(lnk,exe,tmp,original),"leave third party icon alone");
            setLink(legacy,"");
            Check(TaskbarMark.UpdateLink(lnk,exe,tmp,original) && File.ReadAllBytes(legacy).SequenceEqual(bytes) &&
                TaskbarMark.UpdateLink(lnk,exe,tmp,original,true) && ShellMatches(lnk,art,mark),"upgrade 1.0.1 pin without overwriting old files");
        }finally{
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            File.Delete(Path.Combine(tmp,"test-start.lnk"));
            foreach(string path in Directory.GetFiles(tmp,"*.bak"))File.Delete(path);
            File.Delete(lnk);File.Delete(Path.Combine(tmp,"Local.lnk"));
            foreach(string path in Directory.GetFiles(tmp,"Desk-*.ico"))File.Delete(path);
            Directory.Delete(tmp,false);
        }
    }
    static void SharedSpace(Pulse w,bool known){
        w.Scenario(known?"saved":"mismatch");
        var current=w.state.Current;var other=w.state.profiles.slots[1];
        other.email=w.state.identity.label=current.email;
        current.conflict=other.conflict=known;
        current.workspace=DeskSettings.Opaque("personal");other.workspace=DeskSettings.Opaque("business");
        current.plan="Plus";other.plan="Business";
        w.Draw();w.UpdateLayout();
    }
    static void TestSavedThemes(){
        var dir=Path.Combine(Path.GetTempPath(),"Desk-Themes-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"desk-v2.json"),file=Path.Combine(dir,"themes-v1.json");
        try{
            var prefs=new DeskSettings();prefs.keys[0]="Ctrl+F9";
            var library=ThemeLibrary.Load(path);
            for(int i=0;i<5;i++){
                prefs.theme.palette=i;prefs.theme.font=i%4;prefs.marks[1].shape=i%3;
                Check(library.Store(i,prefs),"persist theme "+i);
            }
            Check(!library.Store(5,prefs) && !File.ReadAllText(file).Contains("Ctrl+F9"),"theme cap and isolation");
            var restored=ThemeLibrary.Load(path);
            restored.slots[2].Apply(prefs);
            Check(prefs.theme.palette==2 && prefs.theme.font==2 && prefs.marks[1].shape==2 && prefs.keys[0]=="Ctrl+F9","restore appearance only");
            prefs.theme.palette=7;
            Check(restored.slots[2].appearance.palette==2 && restored.Store(2,prefs) && !library.Store(3,prefs),"stale writer refused");
            File.WriteAllText(file,"{}");
            Check(!ThemeLibrary.Load(path).Store(0,prefs) && File.ReadAllText(file)=="{}","keep unreadable themes");
        }finally{
            File.Delete(file);File.Delete(file+".bak");Directory.Delete(dir);
        }
    }
    static async Task Flow(Pulse w){
        TestSavedThemes();
        TestTaskbar();
        await CheckTray(w);
        foreach(int width in new[]{320,414}){
            w.previewWidth=width;w.previewHeight=900;
            w.Scenario("one");w.Navigate(false);w.CurrentSample(false);
            double plain=w.Height;
            w.CurrentSample(true);
            Check(w.HiddenHeight<2 && w.Height>plain+20 && w.HasText("Не удалось обновить лимиты"),"current warning fits "+width);
            w.CurrentSample(false);
            Check(Math.Abs(w.Height-plain)<2 && !w.HasText("Не удалось обновить лимиты"),"current warning clears "+width);
        }
        w.previewWidth=414;w.previewHeight=930;
        w.Scenario("done");w.Draw();w.Click("limits:1");
        w.TotalsSample(false);
        double singleHeight=w.Height;
        for(int cycle=0;cycle<2;cycle++){
            w.TotalsSample(true);
            double expandedHeight=w.Height;
            Check(w.HasText("Процент — средний остаток по тарифу\nПод шкалой — время до ближайшего сброса") &&
                w.HasText("0,14 из 2 (7%)"),"plain totals text without periods or dot separators");
            Check(expandedHeight>singleHeight+80 && w.HiddenHeight<2,"second plan fits after in-place update");
            w.Draw();
            Check(Math.Abs(w.Height-expandedHeight)<2,"live totals match a fresh draw");
            w.TotalsSample(false);
            Check(Math.Abs(w.Height-singleHeight)<2 && w.HiddenHeight<2,"totals shrink after update");
        }
        w.previewHeight=400;w.Draw();w.TotalsSample(true);
        Check(w.Height<=400 && w.HiddenHeight>0 && w.TestPageScroll(),"short screen keeps totals reachable after update");
        w.previewWidth=w.previewHeight=0;
        var s=w.state;
        w.Scenario("settings");w.Draw();
        int oldColor=w.settings.theme.palette;
        w.Click("theme:0");w.Click("tone:2");w.Click("theme:0");w.Click("pick:replace");w.Click("pick:no");
        w.Click("theme:0");w.Click("pick:use");
        Check(w.settings.theme.palette==oldColor,"load theme after cancel replacement");
        Check(w.HasButton("font") && w.HasButton("voice:1") && !w.HasButton("startup") && !w.HasButton("adviceOn"),"default sections");
        Check(w.FlatHeader("section:Appearance") && w.FlatHeader("reset") && w.FlatHeader("icons"),"plain section and reset actions");
        Check(w.HasButton("settingsContact") && !w.HasButton("voiceSupport") && !w.HasButton("support"),"one settings contact");
        double settingsHeight=w.Height;
        w.Click("section:Appearance");w.Click("section:Voice");
        Check(!w.HasButton("reset") && !w.HasButton("bind:1") && w.Height<settingsHeight-250,"collapse all sections");
        w.Click("back");w.Click("settings");Check(w.settings.Expanded==0 && !w.HasButton("light"),"retain folded view");
        w.settings.enabled[0]=w.settings.enabled[1]=w.settings.checkUpdates=w.settings.suggestProfile=true;
        w.settings.theme.palette=4;
        foreach(int width in new[]{320,414}){
            w.previewWidth=width;w.previewHeight=620;
            for(int i=0;i<16;i++){
                w.settings.Expanded=(SettingsSection)i;w.Draw();
                Check(w.HasButton("light")==((i&1)!=0) && w.HasButton("bind:0")==((i&2)!=0) &&
                    w.HasButton("release")==((i&4)!=0) && w.HasButton("order:1")==((i&8)!=0),"independent sections "+i);
                Check(w.Height<=620 && w.Bounds("section:Suggestions").Right<=width,"section bounds");
            }
            w.Click("section:Suggestions");w.Click("section:Suggestions");
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(w.Bounds("order:1").Bottom<=w.Height,"revealed choices in viewport");
        }
        Check(w.settings.enabled.All(v=>v) && w.settings.checkUpdates && w.settings.suggestProfile,"folding preserves preferences");
        w.settings.enabled[0]=w.settings.enabled[1]=w.settings.checkUpdates=w.settings.suggestProfile=false;
        w.previewWidth=w.previewHeight=0;w.settings.theme.palette=0;
        w.settings.Expanded=SettingsSection.Appearance|SettingsSection.Voice;
        w.Scenario("advice");w.Draw();
        Check(w.HasButton("advice"),"low quota card");
        w.Click("hideAdvice");w.Draw();Check(!w.HasButton("advice"),"dismissal persists across draws");
        w.Click("settings");w.Click("section:Suggestions");w.Click("limit:1");w.Click("order:1");
        Check(w.settings.Warning==10 && w.settings.preferSmaller,"quota preferences");
        w.Click("back");
        var expected=QuotaAdvice.Find(s,w.settings,DateTime.UtcNow).profile;
        w.Click("advice");Check(s.target==expected && s.page==Screen.Confirm && s.pending==Operation.Switch && !s.manage && !expected.active,"direct switch needs confirmation");
        w.Click("cancel");Check(s.page==Screen.Home && s.target==null && !expected.active,"cancel returns home");w.Click("settings");w.Click("limit:0");w.Click("order:0");w.Click("adviceOn");w.Click("section:Suggestions");
        w.Click("section:Suggestions");w.Click("notifyLimit");w.Click("notifyTray");
        Check(w.settings.notifyTray && w.settings.notifyLimit && w.HasButton("limit:0") && !w.HasButton("order:0"),"alerts without advice");
        w.Click("notifyLimit");w.Click("notifyTray");w.Click("section:Suggestions");
        w.Click("back");Check(!w.HasButton("advice"),"disabled suggestions");
        foreach(var example in new[]{"loggedout","saved","failed","error"}){
            foreach(var width in new[]{320,414,714}){
                w.previewWidth=width;w.Scenario(example);w.Draw();w.UpdateLayout();
                var support=w.Control("support");
                var label=System.Windows.Automation.AutomationProperties.GetName(support);
                var lead=example=="loggedout"?"Не получается войти":example=="failed"?"Снова ошибка":"Нужна помощь";
                Check(w.FlatHeader("support") && label==lead+" — напиши мне в Telegram","plain help "+example);
                Check(support.IsVisible && support.ActualWidth<=w.Width-30 && w.Bounds("support").Bottom<=w.Height,
                    "visible help "+example+" "+width);
            }
        }
        w.previewWidth=0;
        w.Scenario("first-failure");w.Draw();w.UpdateLayout();
        Check(w.HasText(Profiles.Status(10,false)) && !w.HasButton("limits:1"),"first failure without history");
        w.pollFailure=null;w.Draw();w.UpdateLayout();
        Check(!w.HasText(Profiles.Status(10,false)),"poll warning cleared");
        w.Scenario("done");w.quotaProblem="Other slot failed";w.Draw();w.UpdateLayout();
        Check(!w.HasText("Other slot failed"),"sibling warning excluded");
        w.Scenario("loggedout");w.Draw();w.UpdateLayout();
        Check(w.HasText("Войди в Codex") && w.HasText("Сохраненные профили"),"return from sign-out");
        w.Scenario("failed");w.Draw();w.UpdateLayout();
        Check(w.HasText("Нет ответа") && w.HasText("Войди заново") && w.HasText("Причины указаны"),"distinct poll failures");
        w.Scenario("done");w.Draw();
        for(int fold=0;fold<4;fold++){
            w.Click("group:Студия Север");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(w.HiddenHeight<=1,"no scrolling after fold "+fold+" "+w.HiddenHeight);
            if(fold%2==1)Check(w.Height>430 && w.ProjectOverflow<=1,"one chat stays visible "+w.Height+" "+w.ProjectOverflow);
        }
        w.Scenario("done");
        for(int i=1;i<6;i++){
            var extra=w.state.data.rows[0].Copy();extra.id="extra"+i;extra.finished=false;
            w.state.data.rows.Add(extra);
        }
        w.Draw();Check(w.VisibleChatCount==3,"long project condensed");
        w.Click("moreChats:Студия Север");Check(w.VisibleChatCount==6,"expand long project");
        foreach(int cap in new[]{500,930}){
            w.previewHeight=cap;w.Draw();double openHeight=w.Height;
            for(int k=0;k<3;k++){
                w.Click("group:Студия Север");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(w.Height<=cap && (w.HiddenHeight<2 || w.TestPageScroll()),"folded project fits");
                w.Click("group:Студия Север");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(Math.Abs(w.Height-openHeight)<2 && (w.HiddenHeight<2 || w.TestPageScroll()),"restored long project height");
            }
        }
        w.previewHeight=0;w.Draw();
        w.Click("chat:extra5");w.Click("moreChats:Студия Север");
        Check(w.VisibleChatCount==3 && w.Bounds("chat:extra5").Height>0,"selected remains visible");
        Layouts(w);
        await AccountScreens(w);
        w.previewWidth=0;w.previewHeight=0;w.Scenario("home");w.Draw();
        Check(w.AllowsTransparency,"transparent corners");
        for(int click=1;click<=40;click++){
            w.Click("pin");Check(w.Topmost==(click%2==1) && w.settings.pin==w.Topmost,"pin "+click);
        }
        string first=s.chosen;
        w.Click("chat:thread1");Check(s.chosen=="thread1" && s.Selected.input==46200,"select by id");
        w.Click("group:Студия Север");Check(s.chosen=="thread1","keep selection folded");
        w.Click("group:Студия Север");w.Click("chat:"+first);
        w.Click("settings");
        for(int i=1;i<=4;i++){
            double h=w.Height;
            w.Click("font");
            Check(w.Bounds("pick:0").Top>0 && w.Bounds("pick:3").Bottom<w.Height,"font menu in window");
            Check(Math.Abs(w.Height-h)<1 && w.Control("font").ContextMenu==null,"no menu resize or native gutter");
            w.Click("pick:"+(i%4));Check(w.settings.theme.font==i%4,"font change");
        }
        w.SimulateRelease(true);w.Click("section:Startup");w.Click("release");Check(w.HasButton("pick:update"),"confirmation before patch");
        w.Click("pick:cancel");Check(!w.HasButton("pick:update") && !w.installing,"cancel patch without action");
        w.Click("release");w.Click("pick:update");Check(!w.installing,"demo cannot patch");
        w.SimulateRelease(false);
        w.Click("startup");w.Click("updates");Check(w.settings.checkUpdates,"demo preferences");
        w.Click("startup");w.Click("updates");w.Click("release");Check(!w.settings.checkUpdates,"demo network off");
        w.Click("section:Startup");
        w.Click("voice:0");w.Click("voice:1");Check(w.settings.enabled.All(v=>v),"both modules enabled in demo");
        w.Click("voice:0");Check(!w.settings.enabled[0] && w.settings.enabled[1],"independent toggle");
        w.Click("voice:1");Check(w.settings.enabled.All(v=>!v),"demo modules disabled");
        Check(!w.HasButton("primary") && !w.HasButton("shine"),"no custom options in ruby");
        w.Click("tone:4");Check(w.HasButton("primary") && w.HasButton("shine"),"custom option selected");
        w.settings.theme.primary="8241CC";w.settings.theme.shine="FE7AC3";
        w.Click("tone:3");Check(!w.HasButton("primary") && !w.HasButton("shine"),"no custom options in graphite");
        w.Click("tone:4");Check(w.settings.theme.primary=="8241CC" && w.settings.theme.shine=="FE7AC3","custom pair retained");
        w.Click("primary");
        Check(w.PreviewColor("5AAADD")=="5AAADD" && w.settings.theme.primary=="8241CC","live color is temporary");
        Check(w.PreviewColor("xyz")=="5AAADD" && !w.Control("pick:apply").IsEnabled,"invalid input retains last draft");
        w.Click("pick:cancel");Check(!w.HasDraft && w.settings.theme.primary=="8241CC","cancel color");
        w.Click("shine");Check(w.PreviewColor("#FF8800",true)=="FF8800","preview highlight");
        w.Click("pick:apply");Check(!w.HasDraft && w.settings.theme.shine=="FF8800","commit highlight");
        w.Click("primary");w.PreviewColor("AABBCC");w.Draw();
        Check(!w.HasDraft && w.settings.theme.primary=="8241CC","redraw cancels draft");
        w.Click("shine");w.Click("pick:apply");Check(w.settings.theme.palette==4,"commit color");
        Check(Pulse.Hsv(0,1,1)=="FF0000" && Pulse.Hsv(120,1,1)=="00FF00" && Pulse.Hsv(240,1,1)=="0000FF","color conversion");
        w.Click("icons");w.Click("mark:0:fill");Check(!w.settings.marks[0].fill && w.settings.marks[1].fill,"independent marks");
        Check(!w.HasButton("mark:0:color") && !w.HasButton("mark:0:theme") && w.HasButton("mark:1:theme"),"hide irrelevant fill colors");
        w.Click("reset");Check(!w.settings.marks[0].fill,"mark reset needs confirmation");
        w.Click("pick:cancel");Check(!w.settings.marks[0].fill,"cancel mark reset");
        w.Click("reset");w.Click("pick:reset");Check(w.settings.marks[0].fill,"reset marks");
        var one=w.settings.marks[0];one.own=true;one.color="8726C3";w.Draw();
        var purple=TaskbarMark.Render(new Art(w.settings.theme),one);
        var automatic=TaskbarMark.Render(new Art(w.settings.theme),w.settings.marks[1]);
        w.Click("back");w.Click("tone:1");w.Click("icons");
        Check(!one.own && one.color=="8726C3" && !purple.SequenceEqual(TaskbarMark.Render(new Art(w.settings.theme),one)),"palette restores theme but remembers swatch");
        Check(!automatic.SequenceEqual(TaskbarMark.Render(new Art(w.settings.theme),w.settings.marks[1])),"following theme really changes");
        w.Click("mark:0:color");w.Click("pick:apply");Check(one.own,"custom can be explicitly reapplied");
        w.Click("mark:0:theme");Check(!one.own && one.color=="8726C3","own ink retained, not displayed");
        w.Click("back");Check(s.page==Screen.Settings,"back to settings");
        for(int i=0;i<DeskSettings.Names.Length;i++){
            foreach(var m in w.settings.marks)m.own=true;
            w.Click("tone:"+i);
            Check(w.settings.theme.palette==i && w.settings.marks.All(m=>!m.own),"all icons follow palette "+i);
            var normal=TaskbarMark.Render(new Art(w.settings.theme),w.settings.marks[1]);
            w.Click("light");
            Check(!normal.SequenceEqual(TaskbarMark.Render(new Art(w.settings.theme),w.settings.marks[1])),"light mode affects system mark "+i);
            w.Click("light");
        }
        w.Click("bind:0");w.TestKey("RightShift");Check(!w.Control("saveKey").IsEnabled,"conflict");
        w.TestKey("Ctrl+F9");w.Click("saveKey");Check(w.settings.keys[0]=="Ctrl+F9","binding");
        w.Click("tone:2");w.Click("reset");Check(w.settings.theme.palette==2,"theme reset needs confirmation");
        w.Click("pick:cancel");Check(w.settings.theme.palette==2,"cancel theme reset");
        w.Click("reset");w.Click("pick:reset");Check(w.settings.theme.palette==0 && w.settings.keys[0]=="Ctrl+F9","reset theme");
        w.Click("back");Check(s.page==Screen.Home,"settings back");
        w.previewWidth=714;w.previewHeight=600;
        w.Scenario("accounts");w.state.profiles=Program.ExampleProfiles(7);w.Draw();
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(System.Windows.Automation.AutomationProperties.GetName(w.Control("more"))=="Еще 1 ↓","one account below");
        w.Click("more");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(System.Windows.Automation.AutomationProperties.GetName(w.Control("more"))=="В начало ↑","return to first accounts");
        w.Click("more");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.accountScroll.VerticalOffset==0,"back at first account");
        foreach(double width in new[]{320.0,410,570,571,704}){
            w.previewWidth=width;w.previewHeight=540;
            w.Scenario("accounts");w.Draw();
            Check(w.columnCount==(width<=570?1:2),"columns");
            Check(w.Height<=540 && w.Bounds("sync").Bottom<=w.Height,"footer visible");
            var tenth=s.profiles.slots[9];string target="slot:"+tenth.id;
            w.accountScroll.ScrollToEnd();w.UpdateLayout();await Dispatcher.Yield(DispatcherPriority.Background);
            var before=w.Bounds(target);
            Check(before.Top>0 && before.Bottom<=w.Height,"tenth visible "+width);
            var button=w.Control(target);
            for(int j=0;j<24;j++){w.Click("manage");Check(s.manage==(j%2==0),"toggle "+j);}
            Check(w.Control(target)==button,"no recreated list");
            w.Click(target);Check(s.page==Screen.Confirm && s.pending==Operation.Switch,"confirm");
            w.Click("cancel");await Dispatcher.Yield(DispatcherPriority.Background);
            Check(Math.Abs(w.Bounds(target).Top-before.Top)<2,"cancel scroll "+width+" "+w.Bounds(target).Top+" "+before.Top);
            w.simulateFailure=true;w.Click(target);w.Click("confirm");await w.current;
            Check(s.page==Screen.Error && s.Current.id!=tenth.id,"failed change");
            s.error=Profiles.Status(31,true)+"\n"+Profiles.Hint(31);w.Draw();
            Check(w.HasText("Ctrl+Q") && w.Control("retry").IsEnabled && w.HiddenHeight<2,"manual close then retry");
            w.simulateFailure=false;w.Click("retry");Check(s.page==Screen.Confirm && s.target.id==tenth.id,"confirm same target on retry");
            w.Click("confirm");await w.current;
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(s.page==Screen.Home && s.Current.id==tenth.id,"switch goes home");
            Check(!s.data.rows.Any() && s.data.quota.five==99,"new profile only");
            w.Click("accounts");await Dispatcher.Yield(DispatcherPriority.Background);
            Check(Math.Abs(w.Bounds(target).Top-before.Top)<2,"hold anchor "+width+" "+w.Bounds(target).Top+" "+before.Top);
            w.Click("back");
        }
        foreach(bool known in new[]{true,false}){
            SharedSpace(w,known);
            Check(w.HasText(s.Current.Label) && w.HasText(known?s.profiles.slots[1].Badge:"Новое пространство"),"workspace labels "+known);
        }
        w.Scenario("saved");s.identity.existing=s.Current.id;s.identity.label=s.Current.email;w.Draw();w.UpdateLayout();
        Check(w.HasText("Восстановить копию"),"explicit active copy recovery");
        w.Scenario("conflict");w.Draw();w.UpdateLayout();
        Check(s.identity.Recoverable && w.HasText("Сохранить вход из Codex") && w.HasButton("recheck"),"choose login explicitly");
        w.Click("connect");await w.current;
        Check(s.page==Screen.Home && s.profiles.slots.Length==10 && s.Current.id==s.identity.active,"conflict resolution keeps list");
        w.Scenario("accounts");
        var damaged=s.profiles.slots[1];
        damaged.pollFailed=true;damaged.pollCode="reauth";w.Draw();
        Check(!w.Control("slot:"+damaged.id).IsEnabled && !s.Choose(damaged),"revoked login cannot replace active login");
        damaged.pollCode="network";w.Draw();
        Check(w.Control("slot:"+damaged.id).IsEnabled,"connectivity failure does not revoke login");
        damaged.pollFailed=false;damaged.pollCode=null;damaged.invalid=true;w.Draw();
        Check(!s.Choose(damaged),"invalid cannot switch");
        w.Click("manage");Check(!s.Choose(damaged),"foreign identity stays protected");
        damaged.removable=true;w.Draw();w.Click("slot:"+damaged.id);
        Check(s.pending==Operation.Remove && s.page==Screen.Confirm,"damaged needs confirmation");
        w.Click("cancel");
        foreach(string scenario in new[]{"mismatch","saved"}){
            w.Scenario(scenario);w.Draw();
            var previous=s.profiles.slots.Select(x=>x.id).ToArray();
            var email=s.identity.label;
            Check(!Pulse.DragSurface(w.Control("connect")) && Pulse.DragSurface(new System.Windows.Controls.Grid()),"drag only on background");
            w.Click("connect");await w.current;
            Check(s.page==Screen.Home && s.Current.email==email && previous.All(id=>s.profiles.slots.Any(x=>x.id==id)) &&
                s.profiles.slots.Length==previous.Length+(scenario=="saved"?0:1),"recover "+scenario);
        }
        w.Scenario("missing");w.Draw();w.Click("connect");Check(s.identity.New && s.page==Screen.Welcome,"found account");
        bool initial=w.settings.enabled[1];
        w.Click("voice:1");Check(w.settings.enabled[1]!=initial,"welcome voice opt-in");
        w.Click("voice:1");Check(w.settings.enabled[1]==initial,"welcome voice opt-out");
        w.Click("logo");w.Click("back");Check(s.page==Screen.Welcome,"logo back to welcome");
        w.Click("connect");await w.current;Check(s.page==Screen.Home && s.Current!=null,"first connection");
        w.Scenario("home");w.Draw();w.testTransport=true;
        w.Click("accounts");w.History(false);w.History(true);Check(s.page==Screen.Accounts,"history");
        w.Click("manage");Check(!w.Control("slot:"+s.Current.id).IsEnabled,"active protected");
        Check(!w.Control("add").IsEnabled && !w.Control("sync").IsEnabled,"deletion isolation");
        w.Click("slot:"+s.profiles.slots[1].id);Check(s.pending==Operation.Remove,"confirm deletion");
        w.History(false);w.History(true);Check(s.page==Screen.Accounts && s.pending==Operation.None,"no replay");
        w.History(false);w.History(true);Check(s.manage,"forward management");w.Click("manage");
        w.Click("add");w.Click("confirm");w.Click("cancel");await w.current;
        Check(s.page==Screen.Accounts && s.profiles.slots.Length==10 && s.notice=="Добавление отменено","cancel before dispatch");
        w.Click("add");w.Click("confirm");await w.current;
        Check(s.profiles.slots.Length==11 && s.profiles.slots[0].active && w.Control("back").IsEnabled,"add and back available");
        w.Click("add");w.Click("copyLogin");
        var loginWait=Stopwatch.StartNew();
        while(!w.current.IsCompleted && loginWait.ElapsedMilliseconds<5000 && !(s.notice??"").Contains("Ссылка скопирована"))await Task.Delay(10);
        Check((s.notice??"").Contains("Ссылка скопирована"),"waiting for browser before cancel");
        var cancelling=Stopwatch.StartNew();
        w.Click("back");Check(s.page==Screen.Accounts && !w.HasButton("cancel") && !w.Control("add").IsEnabled,"back cancels on first click");
        w.Click("back");Check(s.page==Screen.Home,"back during cleanup");
        await w.current;
        Program.Report("Cancel from window through fixture bridge {0} ms",cancelling.ElapsedMilliseconds);
        Check(cancelling.ElapsedMilliseconds<5000 && s.profiles.slots.Length==11 && s.pending==Operation.None &&
            s.page==Screen.Home && s.notice=="Добавление отменено","abort add");
        w.Click("accounts");
        var second=s.profiles.slots[1];w.Click("slot:"+second.id);w.Click("confirm");await w.current;
        Check(s.Current.id==second.id && s.page==Screen.Home,"real bridge fixture switch");
        Check(w.lastSummary=="Лимиты обновлены  2 из 2","late quotas");
        w.Scenario("accounts");w.Draw();w.Click("add");w.Click("copyLogin");await w.current;
        Check(s.profiles.slots.Length==11 && s.profiles.slots[0].active && s.notice=="Профиль сохранен\nВход не изменился","copy link add via bridge");
        w.Scenario("accounts");w.Draw();w.Click("manage");w.Click("slot:"+second.id);w.Click("confirm");await w.current;
        Check(s.profiles.slots.Length==9 && !s.profiles.slots.Any(x=>x.id==second.id),"remove only selected");
        Check(w.Control("back").IsEnabled,"back enabled immediately after bridge removal");
        w.Click("back");Check(s.page==Screen.Home,"back after bridge removal");
    }
    public static int Confirmation(){
        var app=new Application();
        var w=new Pulse(true,"",true);
        var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(45)};
        timeout.Tick+=(o,e)=>app.Shutdown(2);
        w.Loaded+=async(o,e)=>{
            try{
                await Dispatcher.Yield(DispatcherPriority.Background);await Flow(w);
                Program.Report("UI fixture OK {0}",checks);app.Shutdown(0);
            }catch(Exception e1){Program.Report("UI fixture failed {0}",e1);app.Shutdown(1);}
        };
        timeout.Start();return app.Run(w);
    }
}
}
