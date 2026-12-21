using System.Runtime.InteropServices;
using System.Text;

internal static class CliDiscovery {
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,[Out] IntPtr[]? names,ref uint length,IntPtr buffer);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName(string name,ref uint length,StringBuilder? path);

    // Resolve the current user's registered package, never scan other users' WindowsApps folders.
    static IEnumerable<string> Roots(){
        uint count=0,size=0;
        if(GetPackagesByPackageFamily(Family,ref count,null,ref size,IntPtr.Zero)!=122 ||
            count is 0 or >128 || size is 0 or >65536)yield break;
        var names=new IntPtr[count];
        var buffer=Marshal.AllocHGlobal((int)size*2);
        try{
            if(GetPackagesByPackageFamily(Family,ref count,names,ref size,buffer)!=0)yield break;
            var packages=new List<(Version version,string name)>();
            foreach(var ptr in names){
                var name=Marshal.PtrToStringUni(ptr);
                var parts=name?.Split('_');
                if(parts is {Length:5} && parts[0]=="OpenAI.Codex" && parts[3]=="" &&
                   parts[4]=="2p2nqsd0c76g0" && Version.TryParse(parts[1],out var version))
                    packages.Add((version,name!));
            }
            foreach(var package in packages.OrderByDescending(p=>p.version)){
                uint n=0;
                if(GetPackagePathByFullName(package.name,ref n,null)!=122 || n is 0 or >32768)continue;
                var path=new StringBuilder((int)n);
                if(GetPackagePathByFullName(package.name,ref n,path)==0)yield return path.ToString();
            }
        }finally{Marshal.FreeHGlobal(buffer);}
    }
    internal static string? Resolve(string? configured,IEnumerable<string> roots,Func<string,bool> exists){
        var value=configured?.Trim();
        if(!string.IsNullOrEmpty(value)){
            if(!Path.IsPathFullyQualified(value))return value;
            if(exists(value))return value;
        }
        foreach(var root in roots){
            string cli=Path.Combine(root,"app","resources","codex.exe");
            if(exists(cli))return cli;
        }
        return null; // Keep native PATH and local bin discovery.
    }
    internal static string? Find(string? configured){
        try{return Resolve(configured,Roots(),File.Exists);}
        catch{return configured;}
    }
    internal static bool Test(){
        string root=@"C:\Test Folder\Package",cli=Path.Combine(root,"app","resources","codex.exe");
        string custom=@"D:\Tools\codex.exe";
        return Resolve(null,[root],p=>p==cli)==cli && Resolve(custom,[root],p=>true)==custom &&
            Resolve(custom,[root],p=>p==cli)==cli && Resolve(null,[root],p=>false)==null &&
            Resolve(null,[root],p=>p==Path.Combine(root,"app","Codex.exe"))==null;
    }
}
