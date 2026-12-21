using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace HarnessPanel {
    // This endpoint accepts only the existing voice protocol. Task Scheduler
    // receives neither a command line from Desk nor the name of a file to run.
    internal static class SkyAccess {
        static string CurrentUser(){
            using(var identity=WindowsIdentity.GetCurrent())return identity.User.Value;
        }
        static readonly string user=CurrentUser();
        internal static readonly string Folder=Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Codex Desk Voice "+user);
        internal static readonly string Helper=Path.Combine(Folder,"Skydive.Voice.exe");
        internal static readonly string TaskName="Codex Desk Skydive "+user;
        internal static string Endpoint {
            get {using(var p=Process.GetCurrentProcess())return "Sky."+user+"."+p.SessionId;}
        }
        internal static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static string Hash(string file){
            using(var sha=SHA256.Create())
            using(var stream=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        internal static bool Approved(string path,string[] pin){
            return pin.Length==2 && Same(Path.GetFileName(path),"CodexDesk.exe") && Same(pin[0],path)
                && pin[1].Length==64 && Hash(path)==pin[1];
        }
        internal static bool Approved(string path){
            return Approved(path,File.ReadAllLines(Path.Combine(Folder,"desk.pin")));
        }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,int flags,StringBuilder path,ref int n);
        internal static string Image(Process p){
            using(var me=Process.GetCurrentProcess())if(p.SessionId!=me.SessionId)throw new IOException();
            var h=OpenProcess(0x1000,false,p.Id);
            if(h==IntPtr.Zero)throw new IOException();
            try{
                int n=1024;var path=new StringBuilder(n);
                if(!QueryFullProcessImageName(h,0,path,ref n))throw new IOException();
                return path.ToString();
            }finally{CloseHandle(h);}
        }
    }
}
