using System;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace HarnessPanel {
internal sealed class WindowPlacement {
    [StructLayout(LayoutKind.Sequential)] struct Box {public int left,top,right,bottom;}
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {public int size;public Box screen,work;public uint flags;}
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref Box r,uint flag);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr wnd,uint flag);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon,ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box box);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);

    readonly IntPtr hwnd;
    readonly DeskSettings settings;
    Rect area;
    double scale=1;
    double top,edge;
    bool right;
    Rect? listBounds;
    bool inDialog;
    internal double AvailableWidth {get{return Math.Max(1,Math.Floor(area.Width/scale)-8);}}
    internal double AvailableHeight {get{return Math.Max(1,Math.Floor(area.Height/scale)-8);}}
    static Rect RectOf(Box b){return new Rect(b.left,b.top,b.right-b.left,b.bottom-b.top);}
    static Rect Work(IntPtr mon){
        var info=new MonitorInfo{size=Marshal.SizeOf(typeof(MonitorInfo))};
        if(!GetMonitorInfo(mon,ref info))throw new InvalidOperationException("Monitor");
        return RectOf(info.work);
    }
    void ReadMonitor(IntPtr mon){
        area=Work(mon);
        uint dx,dy;
        try{scale=GetDpiForMonitor(mon,0,out dx,out dy)==0?dx/96.0:GetDpiForWindow(hwnd)/96.0;}
        catch(EntryPointNotFoundException){scale=1;}
        if(scale<=0)scale=1;
    }
    public WindowPlacement(Window window,DeskSettings preferences){
        hwnd=new WindowInteropHelper(window).Handle;
        settings=preferences;
        if(settings.placed){
            var saved=new Box{left=(int)settings.left,top=(int)settings.top,right=(int)settings.left+2,bottom=(int)settings.top+2};
            ReadMonitor(MonitorFromRect(ref saved,2));
            Anchor(Fit(area,new Rect(settings.left,settings.top,414*scale,100*scale)));
        }else{
            ReadMonitor(MonitorFromWindow(hwnd,1));right=true;edge=area.Right-22*scale;top=area.Top+30*scale;
        }
    }
    internal static Rect Fit(Rect area,Rect requested){
        double w=Math.Min(area.Width,requested.Width),h=Math.Min(area.Height,requested.Height);
        double x=Math.Max(area.Left,Math.Min(requested.X,area.Right-w));
        double y=Math.Max(area.Top,Math.Min(requested.Y,area.Bottom-h));
        return new Rect(x,y,w,h);
    }
    void Anchor(Rect window){
        right=area.Right-window.Right < window.Left-area.Left;
        edge=right?window.Right:window.Left;top=window.Top;
    }
    public void Moved(){
        Box actual;
        if(!GetWindowRect(hwnd,out actual))return;
        ReadMonitor(MonitorFromWindow(hwnd,2));
        if(inDialog)listBounds=RectOf(actual);
        Anchor(RectOf(actual));
        var compact=Bounds(Math.Min(414,AvailableWidth),Math.Min(100,AvailableHeight));
        settings.left=compact.Left;settings.top=compact.Top;settings.placed=true;
    }
    Rect Bounds(double width,double height){
        double w=Math.Ceiling(width*scale),h=Math.Ceiling(height*scale);
        return Fit(area,new Rect(Math.Round(right?edge-w:edge),Math.Round(top),w,h));
    }
    internal static Rect CenterIn(Rect area,Rect parent,double width,double height){
        return Fit(area,new Rect(Math.Round(parent.Left+(parent.Width-width)/2),
                                 Math.Round(parent.Top+(parent.Height-height)/2),width,height));
    }
    internal void Place(double width,double height,Screen screen=Screen.Home){
        bool dialog=screen==Screen.Confirm || screen==Screen.Error;
        var r=Bounds(width,height);
        if(dialog && listBounds.HasValue)r=CenterIn(area,listBounds.Value,r.Width,r.Height);
        if(!dialog && inDialog && listBounds.HasValue){
            r=CenterIn(area,listBounds.Value,r.Width,r.Height);
            Anchor(r);
        }
        inDialog=dialog;
        if(screen==Screen.Accounts)listBounds=r;
        else if(!dialog)listBounds=null;
        Box actual;
        if(GetWindowRect(hwnd,out actual) && RectOf(actual)==r)return;
        // The layered window paints its entire surface. Copying the old client
        // pixels into the resized surface can flash the previous page.
        const uint keepZAndFocus=0x0004|0x0010,noCopyBits=0x0100;
        if(!SetWindowPos(hwnd,IntPtr.Zero,(int)r.X,(int)r.Y,(int)r.Width,(int)r.Height,keepZAndFocus|noCopyBits))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
}
