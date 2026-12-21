using System.Runtime.InteropServices;
using System.Text;

// Only called for a user-requested manual sign-in. Keep the URL off the bridge's stdout.
internal static class LoginClipboard {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr data);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,nuint length);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr handle);
    static void Put(uint format,byte[] bytes){
        if(format==0)throw new IOException();
        var handle=GlobalAlloc(2,(nuint)bytes.Length);
        if(handle==IntPtr.Zero)throw new IOException();
        try{
            var dest=GlobalLock(handle);
            if(dest==IntPtr.Zero)throw new IOException();
            try{Marshal.Copy(bytes,0,dest,bytes.Length);}finally{GlobalUnlock(handle);}
            if(SetClipboardData(format,handle)==IntPtr.Zero)throw new IOException();
            handle=IntPtr.Zero;
        }finally{if(handle!=IntPtr.Zero)GlobalFree(handle);}
    }
    internal static void Copy(string url){
        if(!Guard.AllowedUrl(url))throw new InvalidDataException();
        var window=CreateWindowEx(0,"STATIC","",0,0,0,0,0,new IntPtr(-3),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(window==IntPtr.Zero)throw new IOException();
        try{
            for(int i=0;!OpenClipboard(window);i++){
                if(i>=8)throw new IOException();
                Thread.Sleep(30);
            }
            try{
                if(!EmptyClipboard())throw new IOException();
                Put(RegisterClipboardFormat("CanIncludeInClipboardHistory"),new byte[4]);
                Put(RegisterClipboardFormat("CanUploadToCloudClipboard"),new byte[4]);
                Put(13,Encoding.Unicode.GetBytes(url+"\0"));
            }finally{CloseClipboard();}
        }finally{DestroyWindow(window);}
    }
}
