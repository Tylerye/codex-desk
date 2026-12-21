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
    // A visible WindowsApps file can still deny process creation. Prefer the
    // per-user CLI installed by Desktop. Do not launch the GUI as a probe.
    static IEnumerable<string> Candidates(string? configured,string local,string path,IEnumerable<string> roots){
        string? value=configured?.Trim().Trim('"');
        if(!string.IsNullOrWhiteSpace(value) && Path.IsPathFullyQualified(value))yield return value;
        var bin=Path.Combine(local,"OpenAI","Codex","bin");
        string[] versions=[];
        try{
            if(Directory.Exists(bin))versions=Directory.GetDirectories(bin)
                .OrderByDescending(Directory.GetLastWriteTimeUtc).Take(8).ToArray();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        foreach(var dir in versions)yield return Path.Combine(dir,"codex.exe");
        yield return Path.Combine(bin,"codex.exe");
        foreach(var root in roots)yield return Path.Combine(root,"app","resources","codex.exe");
        foreach(var folder in new[]{@"Programs\Codex",@"OpenAI\Codex"})
            yield return Path.Combine(local,folder,"resources","codex.exe");
        foreach(var item in path.Split(';')){
            var dir=item.Trim().Trim('"');
            if(Path.IsPathFullyQualified(dir) && !dir.StartsWith(@"\\",StringComparison.Ordinal))
                yield return Path.Combine(dir,"codex.exe");
        }
    }
    static bool Runnable(string file){
        if(!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !File.Exists(file) ||
            (File.Exists(Path.Combine(Path.GetDirectoryName(file)!,"resources","app.asar")) &&
             Path.GetFileName(file).Equals("codex.exe",StringComparison.OrdinalIgnoreCase)))return false;
        try{
            var info=new System.Diagnostics.ProcessStartInfo(file,"--version"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                RedirectStandardInput=true,WorkingDirectory=AppContext.BaseDirectory
            };
            using var child=System.Diagnostics.Process.Start(info)!;
            child.StandardInput.Close();
            var output=child.StandardOutput.ReadLineAsync();
            var errors=child.StandardError.BaseStream.CopyToAsync(Stream.Null);
            if(!child.WaitForExit(2500)){child.Kill();return false;}
            return child.ExitCode==0 && output.Wait(300) && output.Result?.StartsWith("codex-cli ",StringComparison.Ordinal)==true;
        }catch{return false;}
    }
    static string? Select(IEnumerable<string> files,Func<string,bool> check)=>
        files.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(check);
    internal static string? Find(string? configured){
        try{
            string[] roots;
            try{roots=Roots().ToArray();}catch{roots=[];}
            return Select(Candidates(configured,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetEnvironmentVariable("PATH")??"",roots),Runnable);
        }catch{return null;}
    }
    internal static bool Test(){
        string root=@"C:\Test Folder\Package",cli=Path.Combine(root,"app","resources","codex.exe");
        string custom=@"D:\Tools\codex.exe";
        var local=Path.Combine(root,"local");
        var bin=Path.Combine(local,"OpenAI","Codex","bin","codex.exe");
        var list=Candidates(custom,local,@"D:\Other",[root]).ToArray();
        return Select(list,p=>p==cli)==cli && Select(list,p=>true)==custom &&
            Select(list,p=>p==cli || p==bin)==bin && Select(list,p=>false)==null &&
            Select(list,p=>p==@"D:\Other\codex.exe")==@"D:\Other\codex.exe" &&
            Select(list,p=>p==Path.Combine(root,"app","Codex.exe"))==null;
    }
}
