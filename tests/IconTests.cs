using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HarnessPanel {
static partial class Tests {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    internal struct FileInfoW {
        internal IntPtr image;
        internal int index;
        public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)]public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)]public string type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    internal static extern IntPtr SHGetFileInfo(string name,uint attrs,out FileInfoW info,uint size,uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr image);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,UIntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);

    // Classify the icon returned by Windows, not the button selection in Desk.
    // Include alpha and color. The small and big WPF icons can be downsampled.
    static byte[] Pixels(BitmapSource image){
        var fmt=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
        byte[] data=new byte[fmt.PixelWidth*fmt.PixelHeight*4];
        fmt.CopyPixels(data,fmt.PixelWidth*4,0);return data;
    }
    static bool Matches(IntPtr handle,Art art,Mark mark,string source){
        if(handle==IntPtr.Zero)return false;
        var bitmap=Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        int dim=bitmap.PixelWidth;
        if(dim!=bitmap.PixelHeight || dim<12 || dim>256)return false;
        byte[] actual=Pixels(bitmap);
        int best=-1;double low=Double.MaxValue;
        for(int shape=0;shape<=2;shape++){
            var candidate=mark.Copy();candidate.shape=shape;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())art.DrawMark(dc,candidate,dim);
            var render=new RenderTargetBitmap(dim,dim,96,96,PixelFormats.Pbgra32);
            render.Render(visual);
            var expected=Pixels(render);
            long total=0;int count=0;
            for(int i=0;i<expected.Length;i++){
                // The lower left of a shortcut may carry the Windows arrow.
                if(source=="Shell" && i/4%dim<dim/2 && i/4/dim>=dim/2)continue;
                total+=Math.Abs(expected[i]-actual[i]);count++;
            }
            double error=(double)total/count;
            if(error<low){low=error;best=shape;}
        }
        Program.Report("{0} {1}px expected={2} observed={3} pixel delta={4:F2}",source,dim,mark.shape,best,low);
        return best==mark.shape && low<5;
    }
    static bool ShellMatches(string path,Art art,Mark mark){
        FileInfoW info;
        if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(FileInfoW)),0x100)==IntPtr.Zero)return false;
        try{return Matches(info.image,art,mark,"Shell");}finally{DestroyIcon(info.image);}
    }
    static bool WindowMatches(IntPtr hwnd,Art art,Mark mark){
        bool ok=true;
        for(uint kind=0;kind<=1;kind++){
            IntPtr icon;
            if(SendMessageTimeout(hwnd,0x007F,new UIntPtr(kind),IntPtr.Zero,2,500,out icon)==IntPtr.Zero)return false;
            ok&=Matches(icon,art,mark,kind==0?"WindowSmall":"WindowLarge");
        }
        return ok;
    }
    public static int IconCheck(){
        var prefs=DeskSettings.Load(DeskSettings.FileName(false));
        var art=new Art(prefs.theme);var mark=prefs.marks[1];
        using(var self=Process.GetCurrentProcess()){
            foreach(var proc in Process.GetProcessesByName(self.ProcessName))using(proc){
                if(proc.Id==self.Id || proc.SessionId!=self.SessionId || proc.MainWindowHandle==IntPtr.Zero ||
                    !DeskPaths.Same(proc.MainModule.FileName,self.MainModule.FileName))continue;
                bool ok=WindowMatches(proc.MainWindowHandle,art,mark);
                var bytes=TaskbarMark.Render(art,mark);
                bool relaunch=ShellIdentity.Matches(proc.MainWindowHandle,TaskbarMark.Executable,TaskbarMark.ImagePath(bytes));
                Program.Report("RelaunchMatches={0}",relaunch);
                ok&=relaunch;
                if(File.Exists(TaskbarMark.Launcher)){
                    bool launcher=TaskbarMark.UpdateLink(TaskbarMark.Launcher,TaskbarMark.Executable,TaskbarMark.Folder,bytes,true);
                    Program.Report("FolderShortcutMatches={0}",launcher);
                    ok&=launcher && ShellMatches(TaskbarMark.Launcher,art,mark);
                }
                if(File.Exists(TaskbarMark.Shortcut)){
                    bool exact=TaskbarMark.Apply(TaskbarMark.Render(art,mark),true);
                    Program.Report("PinnedLinkMatches={0}",exact);
                    ok&=exact && ShellMatches(TaskbarMark.Shortcut,art,mark);
                }
                return ok?0:1;
            }
        }
        Program.Report("Desk window not found");return 2;
    }
}
}
