using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HarnessPanel {
internal static partial class TaskbarMark {
    internal static string ImageKey(byte[] bytes){return Release.Hash(bytes);}
    internal static bool NeedsRefresh(string last,byte[] bytes){return last!=ImageKey(bytes);}
    internal static bool NotifyPin(string last,byte[] bytes,Func<bool> stillPinned,Action notify){
        if(!NeedsRefresh(last,bytes) || !stillPinned())return false;
        notify();return true;
    }
    internal static void RefreshShell(){
        // Windows 10 may still paint the old pinned icon even when both the
        // shortcut and WM_GETICON are correct. Coalesce changes before this
        // shell-wide notification. Never delete cache files or restart Explorer.
        SHChangeNotify(0x08000000,0x2000,null,IntPtr.Zero); // ASSOCCHANGED, FLUSHNOWAIT
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FileInfoW {
        public IntPtr image;
        public int index;
        public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)]public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=80)]public string type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string name,uint attrs,out FileInfoW info,uint size,uint flags);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHUpdateImage(string location,int index,uint flags,int imageIndex);

    // Invalidate only the old resource of each of our EXEs. Never reset the
    // system image list or restart Explorer. The .lnk has its own icon location.
    internal static void RefreshItem(string path,bool executable){
        if(executable){
            FileInfoW info;
            if(SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(FileInfoW)),0x4000)!=IntPtr.Zero && info.index>0)
                SHUpdateImage(path,0,0,info.index);
        }
        SHChangeNotify(0x2000,0x2005,path,IntPtr.Zero);
    }
    internal static void RefreshBinaries(){
        foreach(string file in new[]{Executable,VoiceLink.FileFor(0),VoiceLink.FileFor(1)}){
            if(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)continue;
            RefreshItem(file,true);
        }
        if(File.Exists(Launcher))RefreshItem(Launcher,false);
        if(File.Exists(Shortcut))RefreshItem(Shortcut,false);
    }
}
}
