using System;
using System.Runtime.InteropServices;

namespace HarnessPanel {
// The running button, the jump list and a freshly created pin must agree.
// These properties do not depend on the existence of a .lnk file.
internal static class ShellIdentity {
    internal const string Id="Tylerye.CodexDesk";
    const uint Command=2,Icon=3,Name=4,AppId=5;
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    struct Key {
        public Guid fmt;
        public uint id;
        public Key(uint index){
            fmt=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");id=index;
        }
    }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Value {
        [FieldOffset(0)]public ushort type;
        [FieldOffset(8)]public IntPtr text;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore {
        void GetCount(out uint count);
        void GetAt(uint index,out Key key);
        void GetValue(ref Key key,out Value value);
        void SetValue(ref Key key,ref Value value);
        void Commit();
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value v);
    internal static void Initialize(){SetCurrentProcessExplicitAppUserModelID(Id);}
    static string Get(IStore store,uint property){
        var key=new Key(property);Value value;
        store.GetValue(ref key,out value);
        try{return value.type==31?Marshal.PtrToStringUni(value.text):value.type==0?null:"?";}
        finally{PropVariantClear(ref value);}
    }
    static void Put(IStore store,uint property,string text){
        var key=new Key(property);var value=new Value();
        if(text!=null){value.type=31;value.text=Marshal.StringToCoTaskMemUni(text);}
        try{store.SetValue(ref key,ref value);}finally{PropVariantClear(ref value);}
    }
    internal static string ShortcutId(object shortcut){return Get((IStore)shortcut,AppId);}
    internal static bool ShortcutMatches(object shortcut,string exe,string icon){
        var store=(IStore)shortcut;
        return Get(store,AppId)==Id && Get(store,Icon)==icon+",0" &&
            Get(store,Name)=="Codex Desk" && Get(store,Command)=="\""+exe+"\"";
    }
    internal static void SetShortcut(object shortcut,string exe,string icon){
        var store=(IStore)shortcut;
        Put(store,Command,"\""+exe+"\"");
        Put(store,Name,"Codex Desk");
        Put(store,Icon,icon+",0");
        Put(store,AppId,Id);
    }
    static IStore Open(IntPtr hwnd){
        var guid=typeof(IStore).GUID;IStore store;
        SHGetPropertyStoreForWindow(hwnd,ref guid,out store);return store;
    }
    internal static void Set(IntPtr hwnd,string exe,string icon){
        var store=Open(hwnd);
        try{
            Put(store,Command,"\""+exe+"\"");
            Put(store,Name,"Codex Desk");
            Put(store,Icon,icon+",0");
            Put(store,AppId,Id);
        }finally{Marshal.ReleaseComObject(store);}
    }
    internal static bool Matches(IntPtr hwnd,string exe,string icon){
        var store=Open(hwnd);
        try{
            return Get(store,AppId)==Id && Get(store,Command)=="\""+exe+"\"" &&
                Get(store,Name)=="Codex Desk" && Get(store,Icon)==icon+",0";
        }finally{Marshal.ReleaseComObject(store);}
    }
    internal static void Clear(IntPtr hwnd){
        if(hwnd==IntPtr.Zero)return;
        try{
            var store=Open(hwnd);
            try{foreach(uint key in new[]{AppId,Icon,Name,Command})Put(store,key,null);}
            finally{Marshal.ReleaseComObject(store);}
        }catch(COMException){}
    }
}
}
