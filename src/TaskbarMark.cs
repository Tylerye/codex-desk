using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HarnessPanel {
// WPF updates the running window, while Explorer may keep showing the icon
// from an existing pinned shortcut. Only update an exact, plain Desk shortcut.
internal static partial class TaskbarMark {
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILink {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string text);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string path);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string text);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int mode);
        void SetShowCmd(int mode);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string path,uint reserved);
        void Resolve(IntPtr window,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(uint eventId,uint flags,[MarshalAs(UnmanagedType.LPWStr)]string path,IntPtr other);
    [ComImport,Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    class TaskbarList {}
    [ComImport,Guid("56FDF342-FD6D-11D0-958A-006097C9A090"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
    }
    // Explorer can keep the old running button even after resolving the correct
    // shortcut. Re-register this HWND only. This does not change the user's pins.
    internal static void RefreshButton(IntPtr hwnd){
        if(hwnd==IntPtr.Zero)return;
        var obj=new TaskbarList();
        try{
            var list=(ITaskbarList)obj;
            list.HrInit();
            list.DeleteTab(hwnd);
            list.AddTab(hwnd);
        }finally{Marshal.FinalReleaseComObject(obj);}
    }
    // Explorer caches icons by location, even after SHCNE_UPDATEITEM.
    // A single ICO path must never represent two different images.
    static string ImageName(byte[] data){
        using(var hash=SHA256.Create())
            return "Desk-"+BitConverter.ToString(hash.ComputeHash(data)).Replace("-","")+".ico";
    }
    static bool GeneratedName(string path,string folder){
        var name=Path.GetFileName(path);
        return System.Text.RegularExpressions.Regex.IsMatch(name,@"\ADesk-[0-9A-F]{64}\.ico\z") &&
            DeskPaths.Same(path,Path.Combine(folder,name));
    }
    static bool OwnedImage(string path,string folder){
        if(!GeneratedName(path,folder) || !File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
            new FileInfo(path).Length>1048576)return false;
        return Path.GetFileName(path)==ImageName(File.ReadAllBytes(path));
    }
    static bool WriteImage(string icon,string folder,byte[] bytes){
        if(File.Exists(icon))return OwnedImage(icon,folder);
        Directory.CreateDirectory(folder);
        string temp=Path.Combine(folder,"Desk-"+Guid.NewGuid().ToString("N")+".tmp");
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
        File.Move(temp,icon);
        return true;
    }
    internal static ImageSource WindowIcon(byte[] bytes){
        using(var stream=new MemoryStream(bytes)){
            var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            return decoder.Frames[decoder.Frames.Count-1];
        }
    }
    internal static byte[] Render(Art art,Mark mark){
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        using(var stream=new MemoryStream())
        using(var output=new BinaryWriter(stream)){
            output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int size in sizes){
                var icon=new DrawingVisual();
                using(var dc=icon.RenderOpen())art.DrawMark(dc,mark,size);
                var image=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
                image.Render(icon);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using(var frame=new MemoryStream()){
                    png.Save(frame);
                    output.Write((byte)(size%256));output.Write((byte)(size%256));
                    output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)32);
                    output.Write((int)frame.Length);output.Write(offset);
                    long resume=stream.Position;
                    stream.Position=offset;frame.WriteTo(stream);offset+=(int)frame.Length;
                    stream.Position=resume;
                }
            }
            return stream.ToArray();
        }
    }
    internal static bool UpdateLink(string shortcut,string expected,string folder,byte[] bytes,bool checkOnly=false,bool retire=true){
        if(!File.Exists(shortcut))return false;
        if((File.GetAttributes(shortcut)&FileAttributes.ReparsePoint)!=0)return false;
        DeskPaths.RejectLinks(Path.GetDirectoryName(shortcut));
        DeskPaths.RejectLinks(folder);
        var obj=new ShellLink();
        try{
            var store=(IPersistFile)obj;var link=(ILink)obj;
            store.Load(shortcut,checkOnly?0:2);
            var target=new StringBuilder(2048);
            link.GetPath(target,target.Capacity,IntPtr.Zero,4);
            if(!DeskPaths.Same(expected,target.ToString()))return false;
            var args=new StringBuilder(2048);
            link.GetArguments(args,args.Capacity);
            if(!String.IsNullOrEmpty(args.ToString()))return false;
            var current=new StringBuilder(2048);int index;
            link.GetIconLocation(current,current.Capacity,out index);
            string previous=current.ToString();
            string id=ShellIdentity.ShortcutId(obj);
            if(!String.IsNullOrEmpty(id) && id!=ShellIdentity.Id)return false;
            string a=Path.Combine(folder,"Desk-A.ico"),b=Path.Combine(folder,"Desk-B.ico");
            bool owned=OwnedImage(previous,folder);
            if(previous.Length!=0 && !DeskPaths.Same(expected,previous) &&
               !DeskPaths.Same(previous,a) && !DeskPaths.Same(previous,b) && !owned &&
               !(GeneratedName(previous,folder) && !File.Exists(previous)))return false;
            string icon=Path.Combine(folder,ImageName(bytes));
            if(owned && DeskPaths.Same(previous,icon) && index==0 && ShellIdentity.ShortcutMatches(obj,expected,icon))return true;
            if(checkOnly)return false;
            if(!WriteImage(icon,folder,bytes))return false;
            link.SetIconLocation(icon,0);ShellIdentity.SetShortcut(obj,expected,icon);store.Save(shortcut,true);
            RefreshItem(shortcut,false);
            // Retire only this shortcut's previous generated cache entry.
            // Keep legacy A/B files and all unrelated or modified images.
            if(retire && owned && !DeskPaths.Same(previous,icon)){
                try{File.Delete(previous);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return true;
        }finally{Marshal.FinalReleaseComObject(obj);}
    }
    internal static string Shortcut {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Codex Desk.lnk");}
    }
    internal static string Executable{get{return Path.Combine(DeskPaths.AppRoot,"CodexDesk.exe");}}
    internal static string Folder{get{return Path.Combine(Path.GetDirectoryName(DeskSettings.FileName(false)),"Icons");}}
    internal static string ImagePath(byte[] bytes){return Path.Combine(Folder,ImageName(bytes));}
    internal static string Prepare(string folder,byte[] bytes){
        DeskPaths.RejectLinks(folder);
        var path=Path.Combine(folder,ImageName(bytes));
        if(!WriteImage(path,folder,bytes))throw new IOException();
        return path;
    }
    internal static bool Apply(byte[] bytes,bool checkOnly=false){
        return UpdateLink(Shortcut,Executable,Folder,bytes,checkOnly,false);
    }
    internal static string Launcher{get{return Path.Combine(DeskPaths.AppRoot,"Codex Desk.lnk");}}
    internal static bool EnsureLauncher(string path,string exe,string folder,byte[] bytes){
        if(File.Exists(path))return UpdateLink(path,exe,folder,bytes,false,false);
        DeskPaths.RejectLinks(Path.GetDirectoryName(path));
        var icon=Prepare(folder,bytes);
        var obj=new ShellLink();
        string temp=Path.Combine(Path.GetDirectoryName(path),".desk-"+Guid.NewGuid().ToString("N")+".lnk");
        try{
            var link=(ILink)obj;
            link.SetPath(exe);link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetDescription("Codex Desk");link.SetIconLocation(icon,0);
            ShellIdentity.SetShortcut(obj,exe,icon);
            ((IPersistFile)obj).Save(temp,true);
            File.Move(temp,path);
            SHChangeNotify(2,0x2005,path,IntPtr.Zero);
            return true;
        }finally{
            Marshal.FinalReleaseComObject(obj);
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal static bool ApplyShell(byte[] bytes){
        // Update the old cached image locations before retiring any Desk ICOs.
        bool clean=true,pinned=false;
        try{clean=EnsureLauncher(Launcher,Executable,Folder,bytes);}
        catch(IOException){clean=false;}catch(UnauthorizedAccessException){clean=false;}catch(COMException){clean=false;}
        foreach(string shortcut in KnownLinks()){
            if(!File.Exists(shortcut))continue;
            try{
                bool applied=UpdateLink(shortcut,Executable,Folder,bytes,false,false);
                if(!applied)clean=false;
                if(shortcut==Shortcut)pinned=applied;
            }
            catch(IOException){clean=false;}catch(UnauthorizedAccessException){clean=false;}catch(COMException){clean=false;}
        }
        if(clean)TrimCache(Folder,ImagePath(bytes));
        return pinned;
    }
    static System.Collections.Generic.IEnumerable<string> KnownLinks(){
        yield return Shortcut;
        foreach(var special in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}){
            var folder=Environment.GetFolderPath(special);
            if(DeskPaths.Local(folder))yield return Path.Combine(folder,"Codex Desk.lnk");
        }
    }
    static void TrimCache(string folder,string current){
        // Keep a few previous images so Explorer can finish asynchronous extraction.
        try{
            DeskPaths.RejectLinks(folder);
            var other=Array.FindAll(Directory.GetFiles(folder,"Desk-*.ico"),p=>!DeskPaths.Same(p,current) && GeneratedName(p,folder));
            Array.Sort(other,(x,y)=>File.GetLastWriteTimeUtc(y).CompareTo(File.GetLastWriteTimeUtc(x)));
            for(int i=3;i<other.Length;i++)if(OwnedImage(other[i],folder))File.Delete(other[i]);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

}
partial class Pulse {
    string appliedIcon;
    bool refreshPin;
    readonly System.Windows.Threading.DispatcherTimer pinDelay=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromMilliseconds(1200)
    };
    byte[] pendingPin;
    void SchedulePinRefresh(byte[] bytes){
        pinDelay.Stop();
        pendingPin=refreshPin?bytes:null;
        if(pendingPin!=null && TaskbarMark.NeedsRefresh(settings.lastButton,bytes))pinDelay.Start();
    }
    void FlushPin(){
        pinDelay.Stop();
        var bytes=pendingPin;pendingPin=null;
        if(bytes==null || demo || snapshotMode || closed)return;
        try{
            if(TaskbarMark.NotifyPin(settings.lastButton,bytes,()=>TaskbarMark.Apply(bytes,true),TaskbarMark.RefreshShell)){
                settings.lastButton=TaskbarMark.ImageKey(bytes);SaveSoon();
            }
        }catch(COMException){}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ReadyTaskbar(){
        if(closed || demo || snapshotMode || !IsLoaded)return;
        try{
            TaskbarMark.RefreshBinaries();
            if(!inTray && IsVisible && refreshPin && File.Exists(TaskbarMark.Shortcut))TaskbarMark.RefreshButton(new WindowInteropHelper(this).Handle);
        }catch(COMException){}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void UpdateTaskbar(){
        var mark=settings.marks[1];
        string stamp=mark.shape+"|"+(mark.fill?(mark.own?"custom:"+mark.color:art.main+art.shine+art.light):art.ink);
        if(closed || stamp==appliedIcon)return;
        var hwnd=new WindowInteropHelper(this).Handle;
        // SourceInitialized will render once the real HWND exists.
        if(!demo && !snapshotMode && hwnd==IntPtr.Zero)return;
        byte[] bytes=TaskbarMark.Render(art,mark);
        var image=TaskbarMark.WindowIcon(bytes);
        if(!snapshotMode)SetTrayImage(bytes);
        if(demo || snapshotMode){Icon=image;appliedIcon=stamp;return;}
        try{
            string path=TaskbarMark.Prepare(TaskbarMark.Folder,bytes);
            ShellIdentity.Set(hwnd,TaskbarMark.Executable,path);
            refreshPin=TaskbarMark.ApplyShell(bytes);
            Icon=image;
            appliedIcon=stamp;SchedulePinRefresh(bytes);
            if(!inTray && IsVisible && IsLoaded && refreshPin)TaskbarMark.RefreshButton(hwnd);
        }catch{Icon=image;state.notice="Windows не обновила значок на панели задач";}
    }
}
}
