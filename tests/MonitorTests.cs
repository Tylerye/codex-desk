using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace HarnessPanel {
partial class Pulse {
    internal bool SurfaceReady {get{return root.Clip!=null && root.Clip.Bounds==new Rect(root.RenderSize);}}
    internal void ExercisePlacement(){
        placement=new WindowPlacement(this,new DeskSettings());
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowMessage);
    }
    internal void CheckPlacement(){
        placement.Moved();previewWidth=placement.AvailableWidth;previewHeight=placement.AvailableHeight;
        Draw();
    }
}
static partial class Tests {
    [StructLayout(LayoutKind.Sequential)] struct WindowBox {public int left,top,right,bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out WindowBox box);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    sealed class TransitionTrace {
        internal Pulse panel;
        internal bool staleClip;
        internal double openingOffset;
        internal int moves;
        internal int sizes;
        internal int changes;
        internal string trace="";
        WindowBox previous;
        internal void Begin(IntPtr hwnd){
            moves=sizes=changes=0;trace="";GetWindowRect(hwnd,out previous);
        }
        internal IntPtr Observe(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
            if(msg==0x0046 && panel!=null){
                if(!panel.SurfaceReady)staleClip=true;
                if(panel.accountScroll!=null)openingOffset=panel.accountScroll.VerticalOffset;
            }
            if(msg==0x0047){
                WindowBox next;
                if(GetWindowRect(hwnd,out next)){
                    int wd=next.right-next.left,ht=next.bottom-next.top;
                    bool moved=next.left!=previous.left || next.top!=previous.top;
                    bool sized=wd!=previous.right-previous.left || ht!=previous.bottom-previous.top;
                    if(moved)moves++;
                    if(sized)sizes++;
                    if(moved || sized){changes++;trace+=" "+wd+"x"+ht+(moved?"*":"");}
                    previous=next;
                }
            }
            return IntPtr.Zero;
        }
    }
    static async Task CheckMonitors(Pulse w){
        w.ExercisePlacement();
        IntPtr hwnd=new WindowInteropHelper(w).Handle;
        var mark=w.settings.marks[1];
        foreach(int shape in new[]{2,0,1}){
            mark.shape=shape;w.RefreshStyle();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(WindowMatches(hwnd,new Art(w.settings.theme),mark),"Windows receives the selected shape");
        }
        // Detached window, no real pin: a future pin already has its display name,
        // launch target and selected ICO before Explorer creates a shortcut.
        var folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"DeskShell-"+Guid.NewGuid().ToString("N"));
        try{
            foreach(int shape in new[]{0,2,1}){
                var icon=mark.Copy();icon.shape=shape;
                var bytes=TaskbarMark.Render(new Art(w.settings.theme),icon);
                string path=TaskbarMark.Prepare(folder,bytes);
                ShellIdentity.Set(hwnd,TaskbarMark.Executable,path);
                Check(ShellIdentity.Matches(hwnd,TaskbarMark.Executable,path),"new pin relaunch identity");
            }
            ShellIdentity.Clear(hwnd);
            Check(!ShellIdentity.Matches(hwnd,TaskbarMark.Executable,""),"release window identity");
        }finally{
            foreach(var entry in System.IO.Directory.GetFiles(folder,"Desk-*.ico"))System.IO.File.Delete(entry);
            System.IO.Directory.Delete(folder,false);
        }
        var probe=new TransitionTrace();
        HwndSource.FromHwnd(hwnd).AddHook(probe.Observe);
        var screens=System.Windows.Forms.Screen.AllScreens;
        int index=0;
        foreach(var screen in screens){
            index++;
            var area=screen.WorkingArea;
            Check(SetWindowPos(hwnd,IntPtr.Zero,area.Left+10,area.Top+10,300,300,0x14),"move test window");
            await Task.Delay(90);
            foreach(string scenario in new[]{"home","accounts","six","settings","welcome"}){
                w.Scenario(scenario);w.CheckPlacement();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                WindowBox bounds;
                Check(GetWindowRect(hwnd,out bounds),"query window");
                Check(bounds.left>=area.Left && bounds.right<=area.Right && bounds.top>=area.Top && bounds.bottom<=area.Bottom,
                    "outside screen "+index+" "+scenario);
                Check(w.HiddenHeight<2 || area.Height<710,"hidden content "+scenario);
            }
            w.Scenario("done");w.CheckPlacement();
            Check(SetWindowPos(hwnd,IntPtr.Zero,area.Right-445,area.Top+15,414,455,0x14),"anchor at right");
            w.CheckPlacement();await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            probe.panel=w;probe.staleClip=false;
            probe.Begin(hwnd);w.Click("accounts");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!probe.staleClip,"new surface ready before opening accounts");
            Program.Report("Open accounts = {0}, resizes={1}, moves={2}, steps={3}",probe.changes,probe.sizes,probe.moves,probe.trace);
            Check(probe.changes==1 && probe.sizes==1,"one window change when opening list");
            w.Click("back");w.Click("limits:1");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            probe.Begin(hwnd);w.Click("accounts");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(probe.changes==1 && probe.sizes==1,"single resize from totals to accounts");
            Check(!probe.staleClip,"no stale clip on return or totals transition");
            probe.panel=null;
            Program.Report("Totals to accounts: {0} window change(s), {1}",probe.changes,probe.trace);
            probe.Begin(hwnd);w.Click("manage");w.Click("manage");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(probe.changes==0,"stay fixed in management");
            w.Scenario("accounts");w.CheckPlacement();w.accountScroll.ScrollToEnd();w.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var last="slot:"+w.state.profiles.slots[9].id;
            double before=w.Bounds(last).Top;
            WindowBox list,dialog;
            GetWindowRect(hwnd,out list);
            probe.Begin(hwnd);w.Click(last);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GetWindowRect(hwnd,out dialog);
            Program.Report("Confirm = {0}, steps={1}",probe.changes,probe.trace);
            Check(probe.changes==1 && probe.sizes==1,"one window change when confirm");
            Check(Math.Abs((list.left+list.right)-(dialog.left+dialog.right))<=2 && Math.Abs((list.top+list.bottom)-(dialog.top+dialog.bottom))<=2,"dialog centered");
            probe.panel=w;probe.openingOffset=-1;
            probe.Begin(hwnd);w.Click("cancel");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(probe.openingOffset>0 && Math.Abs(probe.openingOffset-w.accountScroll.VerticalOffset)<1,"list position ready on first resize");
            probe.panel=null;
            Program.Report("Cancel = {0}, steps={1}",probe.changes,probe.trace);
            Check(probe.changes==1 && probe.sizes==1,"one window change when cancel");
            Check(Math.Abs(w.Bounds(last).Top-before)<2,"monitor cancel position");
            w.Click("manage");probe.Begin(hwnd);w.Click(last);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);GetWindowRect(hwnd,out dialog);
            Check(probe.changes==1 && probe.sizes==1,"one change for removal dialog");
            Check(Math.Abs((list.left+list.right)-(dialog.left+dialog.right))<=2 && Math.Abs((list.top+list.bottom)-(dialog.top+dialog.bottom))<=2,"remove centered");
            probe.Begin(hwnd);w.Click("cancel");await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(probe.changes==1 && probe.sizes==1,"cancel removal without jumps");
            w.Click("manage");w.Click(last);w.Click("confirm");await w.current;
            Check(w.state.page==Screen.Home,"monitor switch home");w.Click("accounts");
            Check(Math.Abs(w.Bounds(last).Top-before)<2,"monitor selection position");
            w.WindowState=WindowState.Minimized;await Task.Delay(80);
            w.WindowState=WindowState.Normal;await Task.Delay(120);
            w.CheckPlacement();Check(Math.Abs(w.Bounds(last).Top-before)<2,"monitor restore position");
            for(int i=0;i<3;i++){
                w.Click("manage");
                var slots=w.state.profiles.slots;
                var target=slots[1];
                w.Click("slot:"+target.id);probe.Begin(hwnd);w.Click("confirm");await w.current;
                Check(probe.changes==1,"demo removal goes straight to list");
                Check(w.state.profiles.slots.Length==slots.Length-1 && w.Control("back").IsEnabled,"immediate back after delete");
                w.Click("back");Check(w.state.page==Screen.Home,"first back click works");
                w.Click("accounts");
            }
            Program.Report("Screen {0}, DPI {1}, five pages, switch and restore OK",index,GetDpiForWindow(hwnd));
        }
        Check(index>0,"display available");
    }
    public static int Screens(){
        var app=new Application();
        var w=new Pulse(true,"",true);
        w.Loaded+=async(o,e)=>{
            try{await Dispatcher.Yield(DispatcherPriority.Background);await CheckMonitors(w);app.Shutdown(0);}
            catch(Exception ex){Program.Report("Monitor test failed {0}",ex);app.Shutdown(1);}
        };
        return app.Run(w);
    }
}
}
