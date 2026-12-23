using System;
using System.IO;
using System.Text;
using System.Linq;

namespace HarnessPanel {
internal static class DeskPaths {
    // Older Desk versions interpret every remainingPercent as a weekly balance.
    internal const string UsageFile="usage-cache-v2.json";
    internal static bool UseMonth(string plan,bool hasWeek,bool hasMonth){
        return plan=="Free" || (plan!="Pro" && !hasWeek && hasMonth);
    }
    internal static bool HasPeriod(string plan,bool five,bool week,bool month){
        if(UseMonth(plan,week,month))return month;
        return week || (plan!="Pro" && five);
    }
    // Shared by the WPF client and its out-of-process bridge.
    internal static readonly string AppRoot=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
#if DESK_ENGINE
        ".."
#else
        "."
#endif
    ));
    internal static bool Legacy {get{return File.Exists(Path.Combine(AppRoot,"UseExistingSwitcher.flag"));}}
    internal static string StoreFor(string data,bool legacy){
        return legacy?Path.Combine(data,"Codex Account Switcher"):Path.Combine(data,"CodexDesk","Profiles");
    }
    internal static string Store {get{return StoreFor(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Legacy);}}
    internal static string Alias {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");}}
    internal static string Home(){
        string path=Environment.GetEnvironmentVariable("CODEX_HOME")??"";
        string file=Path.Combine(AppRoot,"LocalHome.txt");
        if(File.Exists(file)){
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || new FileInfo(file).Length>4096)throw new IOException();
            string selected=File.ReadAllText(file,Encoding.UTF8).Trim();
            if(!String.IsNullOrWhiteSpace(path) && !Same(path,selected) && !Same(path,Alias))throw new IOException();
            path=selected;
        }
        if(String.IsNullOrWhiteSpace(path))path=Alias;
        if(!Local(path))throw new IOException();
        return Path.GetFullPath(path).TrimEnd('\\');
    }
    internal static bool Same(string a,string b){
        return Local(a)&&Local(b)&&String.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Local(string p){
        return !string.IsNullOrWhiteSpace(p) && p.Length>3 && ((p[0]>='A'&&p[0]<='Z')||(p[0]>='a'&&p[0]<='z')) &&
            p[1]==':' && (p[2]=='\\'||p[2]=='/') && p.IndexOf(':',2)<0 && !p.Split('\\','/').Contains("..");
    }
    internal static void RejectLinks(string path){
        if(!Local(path))throw new IOException();
        for(var dir=new DirectoryInfo(path);dir!=null;){
            if(dir.Exists && (dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Indirect directory");
            if(dir.Parent==null)break;
            dir=dir.Parent;
        }
    }
}
}
