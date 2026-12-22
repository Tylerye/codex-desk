global using System;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Linq;
global using System.Collections.Generic;
global using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodexAccountSwitcher.Core;
using HarnessPanel;

// The Swift host is the sole owner of profile operations. No credentials in this protocol.
static class Guard {
    public static int LoginAllowed;
    public static bool CopyLogin;
    internal static bool AllowedUrl(string? text){
        if(string.IsNullOrEmpty(text) || text.Length>16384 || text.Any(c=>char.IsControl(c)||c=='"'||c=='\\'))return false;
        if(!Uri.TryCreate(text,UriKind.Absolute,out var uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
            uri.UserInfo.Length!=0 || uri.Fragment.Length!=0 || uri.Query.Length<2)return false;
        return uri.IdnHost is "auth.openai.com" or "chatgpt.com";
    }
    internal static void OpenLogin(string? url){
        if(Interlocked.Exchange(ref LoginAllowed,0)!=1 || !AllowedUrl(url)){
            Failure=41;throw new IOException("Unexpected browser request");
        }
        try{
            if(CopyLogin){
                if(!Fixture)LoginClipboard.Copy(url!);
                Console.WriteLine("stage copied");
                return;
            }
            if(!Fixture)Process.Start(new ProcessStartInfo(url!){UseShellExecute=true})?.Dispose();
            Console.WriteLine("stage browser");
        }catch(Exception){Failure=CopyLogin?48:42;throw new IOException("Login action unavailable");}
    }
    public static volatile bool Confirmed,Fixture,Closed;
    internal static Action? Recheck,SimulatedClose;
    internal static int CloseRequests;
    public static volatile int Failure;
    public static void Prepare(ProcessStartInfo start){
        if(!Fixture)return;
        start.FileName=Environment.ProcessPath!;
        start.WorkingDirectory=AppContext.BaseDirectory;
        start.ArgumentList.Add(typeof(Guard).Assembly.Location);
        start.ArgumentList.Add("--fake-host");
    }
    public static async Task Desktop(bool close,Func<Task> real){
        if(!close && !Closed)throw new IOException("Unexpected restart.");
        Console.WriteLine(close?"stage close":"stage restart");
        try{
            if(!Fixture)await real();
            else if(close)SimulatedClose?.Invoke();
            Closed=close;
        }catch(Exception e){
            Failure=close?(e is ForeignDesktopException?52:e is TimeoutException?32:31):15;
            throw;
        }
    }
    public static void BeforeClose(){
        Interlocked.Increment(ref CloseRequests);
        if(!Confirmed)throw new IOException("No confirmed switch.");
        Confirmed=false;
        try{Recheck?.Invoke();}catch{Failure=51;throw new IOException("Profile changed before confirmation.");}
    }
}
sealed class SerialContext:SynchronizationContext {
    public override void Post(SendOrPostCallback d,object? o)=>d(o);
}
static class Bridge {
    static string operation="",expectedKey="",targetKey="",ticket="";
    static async Task<int> RecoveryTest(){
        var temp=Directory.CreateTempSubdirectory("Desk-AccountTest-");
        string data=Path.Combine(temp.FullName,"store"),home=temp.CreateSubdirectory("home").FullName;
        string path=Verify();
        // Synthetic identities only. Never start a real CLI in the isolated profile.
        Environment.SetEnvironmentVariable("CODEX_CLI_PATH",Path.Combine(temp.FullName,"missing.exe"));
        try{
            Guid first=Guid.Empty,second=Guid.Empty;
            foreach(string name in new[]{"first","second","first"}){
                string claims=Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new {email="shared@example.com"})).TrimEnd('=');
                string file=Path.Combine(home,"auth.json");
                File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(new {tokens=new {account_id=name,access_token="example",refresh_token="example",id_token="fake."+claims+".test"}}));
                using var input=LoginInspector.Open(file);
                var pre=LoginInspector.Inspect(input,data,false);
                if(!pre.Empty && !pre.Allows(name=="first"?second:first,pre.RecoveryKey))return 71;
                await using var core=new CoreClient(path,data,home);
                await core.InitializeAsync(true,pre.Proof).WaitAsync(TimeSpan.FromSeconds(15));
                if(core.State.ActiveAccountID is not Guid active || !Ready(core.State,active))return 72;
                if(!pre.Empty && !pre.Preserved(active,core.State.Accounts.Select(r=>r.Profile.Id)))return 73;
                if(first==Guid.Empty)first=active;
                else if(name=="second")second=active;
                else if(first!=active || core.State.Accounts.Length!=2)return 74;
                input.Position=0;
                if(LoginInspector.Inspect(input,data,false).Active!=active)return 75;
                foreach(var row in core.State.Accounts){
                    if(row.Profile.Id!=active && !LoginInspector.Saved(data,active,row.Profile.Id))return 77;
                    using var saved=LoginInspector.Open(Path.Combine(data,"accounts",row.Profile.Id.ToString("D"),"auth.json"));
                    if(LoginInspector.Decode(saved).Account!=(row.Profile.Id==first?"first":"second"))return 76;
                }
            }
            int regression=await HostRegression.Run(path,home,data,first,second);
            if(regression!=0)return regression;
            Console.WriteLine("Isolated host: first login, new login, saved login and both profiles verified.");
            return 0;
        }finally{temp.Delete(true);}
    }
    static async Task<int> CleanHost(){
        string path=Verify();
        var temp=Directory.CreateTempSubdirectory("Desk-Isolated-");
        string data=Path.Combine(temp.FullName,"store"),home=temp.CreateSubdirectory("home").FullName;
        try{
            await using var core=new CoreClient(path,data,home);
            int snapshots=0;core.Changed+=()=>Interlocked.Increment(ref snapshots);
            await core.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            if(snapshots==0 || core.State.ActiveAccountID!=null || core.State.Accounts.Length!=0 || core.State.Error!=null ||
                !Directory.Exists(Path.Combine(data,"accounts")))return 18;
            Console.WriteLine("Isolated host started; empty profile confirmed.");
            return 0;
        }finally{
            // Empty directories only, never recurse into user files.
            foreach(var dir in new[]{Path.Combine(data,"accounts"),data,home,temp.FullName})
                if(Directory.Exists(dir))Directory.Delete(dir,false);
        }
    }
    static readonly string Store=DeskPaths.Store;
    static readonly string Runtime=Path.Combine(AppContext.BaseDirectory,"Native");
    static string LocalHome(){
        var path=DeskPaths.Home();
        if(!Directory.Exists(path))throw new IOException("Start Codex first");
        DeskPaths.RejectLinks(path);
        string local=Path.Combine(DeskPaths.AppRoot,"LocalHome.txt");
        if(File.Exists(local) && Directory.Exists(DeskPaths.Alias)){
            var alias=new DirectoryInfo(DeskPaths.Alias);
            if(alias.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
               !DeskPaths.Same(alias.ResolveLinkTarget(false)?.FullName??"",path))throw new IOException();
        }
        if(DeskPaths.Same(path,Store) || path.StartsWith(Store+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException();
        return path;
    }
    static string Verify(){
        if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_SWITCHER_DATA_HOME")) ||
           !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_SWITCHER_HOST_PATH")))throw new IOException();
        foreach(string dir in new[]{Runtime,Path.GetDirectoryName(Runtime)!})
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        foreach(var pair in NativeHashes.Files){
            string path=Path.Combine(Runtime,pair.Key);
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            using var f=File.OpenRead(path);
            if(Convert.ToHexString(SHA256.HashData(f))!=pair.Value)throw new IOException();
        }
        var host=Path.Combine(Runtime,"SwitcherHost.exe");
        using var probe=Process.Start(new ProcessStartInfo(host,"--desk-protocol"){
            WorkingDirectory=Runtime,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        })??throw new IOException();
        probe.StandardInput.Close();
        if(!probe.WaitForExit(5000)){probe.Kill(true);throw new IOException();}
        if(probe.ExitCode!=0 || probe.StandardOutput.ReadToEnd().Trim()!="desk-host-104.3")throw new IOException();
        return host;
    }
    static bool AutoReset(){
        string file=Path.Combine(Store,"settings.json");
        if(!File.Exists(file))return false;
        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0 || new FileInfo(file).Length>65536)throw new IOException();
        using var f=File.OpenRead(file);
        using var obj=JsonDocument.Parse(f);
        return obj.RootElement.TryGetProperty("autoResetEnabled",out var flag) && flag.GetBoolean();
    }
    static int Main(string[] args){
        try {
            if(args.SequenceEqual(new[]{"--check-bundled-cli"})){
                bool found=CliDiscovery.Find(null)!=null;
                Console.WriteLine("Runnable CLI found="+found);
                return found?0:1;
            }
            if(args.SequenceEqual(new[]{"--clean-test"})){
                SynchronizationContext.SetSynchronizationContext(new SerialContext());
                int clean=CleanHost().GetAwaiter().GetResult();
                return clean==0?RecoveryTest().GetAwaiter().GetResult():clean;
            }
            if(args.SequenceEqual(new[]{"--test"}))return Test().GetAwaiter().GetResult();
            if(args.SequenceEqual(new[]{"--home-check"})){
                _=LocalHome();
                Console.WriteLine("Home matches physical profile. No host started.");
                return 0;
            }
            if(args.SequenceEqual(new[]{"--verify-runtime"})){_=Verify();Console.WriteLine("Local runtime verified");return 0;}
            if(args.SequenceEqual(new[]{"--fixture"}))return Fixture();
            if(args.SequenceEqual(new[]{"--fake-host"}))return SyntheticHost();
            if(args.SequenceEqual(new[]{"--inspect"})){
                if(!Console.IsOutputRedirected)return 2;
                try{return LoginInspector.Preview(LocalHome(),Store,DeskPaths.Legacy);}catch{return 33;}
            }
            if(args.Length>0 && !args.SequenceEqual(new[]{"--ready"}))return 2;
            DeskPaths.RejectLinks(Store);
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(DeskPaths.StoreFor(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),true)).ToUpperInvariant())));
            using var gate=new Mutex(true,@"Local\CodexAccountSwitcher-"+key,out var owner);
            if(!owner)return 10;
            try{
                if(Process.GetProcessesByName("SwitcherHost").Length!=0 || Process.GetProcessesByName("Codex-Account-Switcher").Length!=0)return 10;
                if(args.Length==0)Console.WriteLine("stage verify");
                string engine=Verify();
                if(AutoReset())return 11;
                if(args.Length!=0){Console.WriteLine("Engine verified, no account actions");return 0;}
                if(!Read(out Guid active,out Guid target))return 2;
                string home;
                try{home=LocalHome();}catch(Exception){return 33;}
                if(!File.Exists(Path.Combine(home,"auth.json")))return 28;
                if(!Directory.Exists(Store) && (operation!="bootstrap" || DeskPaths.Legacy))return 46;
                if(operation=="bootstrap" && DeskPaths.Legacy && !File.Exists(Path.Combine(Store,"accounts.json")))return 46;
                SynchronizationContext.SetSynchronizationContext(new SerialContext());
                return Execute(engine,home,active,target).GetAwaiter().GetResult();
            }finally{gate.ReleaseMutex();}
        }catch(Exception ex){
            if(args.SequenceEqual(new[]{"--test"}) || args.SequenceEqual(new[]{"--clean-test"}))Console.WriteLine($"Fixture exception: {ex.GetType().Name} in {ex.TargetSite?.Name}");
            return 12;
        }
    }
    static bool Read(out Guid active,out Guid target){
        active=target=Guid.Empty;
        if(!Console.IsInputRedirected || !Console.IsOutputRedirected)return false;
        string[] request=(Console.ReadLine()??"").TrimStart('\uFEFF').Split(' ');
        if(request.Length is not (3 or 4 or 5 or 6) || !Guid.TryParseExact(request[1],"N",out active) ||
           !Guid.TryParseExact(request[2],"N",out target) )return false;
        operation=request[0];
        Guard.CopyLogin=operation=="add-copy";
        if(Guard.CopyLogin)operation="add";
        if(request.Length==6){
            if(operation is not ("remove-confirmed" or "remove-damaged") || request[5].Length!=64 || !request[5].All(Uri.IsHexDigit))return false;
            ticket=request[5];
        }
        if(request.Length>=5){
            if(target==Guid.Empty || request[4].Length!=64 || !request[4].All(Uri.IsHexDigit))return false;
            targetKey=request[4];
        }
        if(request.Length>=4){
            if(request[3].Length!=64 || !request[3].All(Uri.IsHexDigit))return false;
            expectedKey=request[3];
        }
        if(operation=="bootstrap")return target==Guid.Empty && active==Guid.Empty;
        if(operation=="connect-current")return request.Length==4 && active!=Guid.Empty && target==Guid.Empty;
        if(active==Guid.Empty)return false;
        return (operation=="switch-confirmed" || operation=="remove-confirmed" || operation=="remove-damaged") && target!=active && target!=Guid.Empty ||
               (operation=="refresh" || operation=="add") && target==Guid.Empty;
    }
    static int Fixture(){
        if(!Read(out var source,out var target))return 2;
        Guid a=new Guid("11111111-1111-1111-1111-111111111111"),b=new Guid("22222222-2222-2222-2222-222222222222");
        if(operation!="bootstrap" && (source!=a || target!=b && target!=Guid.Empty))return 13;
        Guard.Fixture=true;
        SynchronizationContext.SetSynchronizationContext(new SerialContext());
        int rc=Execute(Environment.ProcessPath!,AppContext.BaseDirectory,source,target).GetAwaiter().GetResult();
        if(rc==0)Console.WriteLine("fixture-ok");
        return rc;
    }
    // Closed loop over stdio. No profile store, credentials, GUI or real desktop operations.
    static int SyntheticHost(){
        Guid a=new Guid("11111111-1111-1111-1111-111111111111"),b=new Guid("22222222-2222-2222-2222-222222222222");
        void Send(object message)=>Console.WriteLine(JsonSerializer.Serialize(message));
        var profiles=new List<Guid>{a,b};
        void Snapshot(Guid active,bool loaded=false,bool adding=false)=>Send(new {kind="snapshot",state=new {
            accounts=profiles.Select(id=>new {profile=new {id,displayName="test"},initials="X",usageStatus=loaded?"loaded":"idle"}).ToArray(),
            activeAccountID=active,settings=new {autoResetEnabled=false},isMutating=false,isAddingAccount=adding,activeIdentityConfirmed=true,strings=new {} }});
        string? command;
        while((command=Console.ReadLine())!=null){
            using var json=JsonDocument.Parse(command);
            var msg=json.RootElement;
            int id=msg.GetProperty("id").GetInt32();
            switch(msg.GetProperty("command").GetString()){
                case "initializeVerified":
                    if(operation=="bootstrap"){
                        profiles.Clear();
                        Snapshot(Guid.Empty);
                        profiles.Add(a);
                    }
                    Snapshot(a);break;
                case "add":
                    Snapshot(a,false,true);
                    Send(new {kind="platform",id=5,method="openBrowser",url="https://auth.openai.com/oauth/authorize?fixture=1"});
                    using(var reply=JsonDocument.Parse(Console.ReadLine()??"{}")){
                        if(reply.RootElement.GetProperty("error").ValueKind!=JsonValueKind.Null)return 2;
                    }
                    Send(new {kind="completed",id});
                    Thread.Sleep(500);
                    if(Console.In.Peek()>=0){
                        using var request=JsonDocument.Parse(Console.ReadLine()??"{}");
                        string? verb=request.RootElement.GetProperty("command").GetString();
                        if(verb!="cancelAdd" && verb!="fixtureComplete")return 2;
                        if(verb=="fixtureComplete")profiles.Add(Guid.NewGuid());
                        Snapshot(a,true);
                        Send(new {kind="completed",id=request.RootElement.GetProperty("id").GetInt32()});
                    }
                    continue;
                case "refresh":Snapshot(a,true);break;
                case "remove":
                    if(msg.GetProperty("accountID").GetGuid()!=b || !profiles.Remove(b))return 1;
                    Snapshot(a,true);break;
                case "switch":
                    if(msg.GetProperty("accountID").GetGuid()!=b)return 1;
                    foreach(var action in new[]{"closeDesktop","reopenDesktop"}){
                        Send(new {kind="platform",id=4,method=action});
                        using var reply=JsonDocument.Parse(Console.ReadLine()??"{}");
                        if(reply.RootElement.GetProperty("command").GetString()!="platformReply" ||
                           reply.RootElement.GetProperty("error").ValueKind!=JsonValueKind.Null)return 2;
                    }
                    Snapshot(b);break;
                default:return 1;
            }
            Send(new {kind="completed",id});
            if(msg.GetProperty("command").GetString()=="switch"){Thread.Sleep(400);Snapshot(b,true);}
        }
        return 0;
    }
    internal static HashSet<Guid> CachedFor(Guid poll,string store){
        var result=new HashSet<Guid>();
        try{
            string path=Path.Combine(store,"usage-cache.json");
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 || new FileInfo(path).Length>524288)return result;
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var data=JsonDocument.Parse(f);
            foreach(var entry in data.RootElement.GetProperty("entries").EnumerateArray()){
                long at=entry.GetProperty("fetchedAt").GetDateTimeOffset().ToUnixTimeSeconds();
                if(poll!=Guid.Empty && entry.TryGetProperty("pollID",out var marker) && marker.TryGetGuid(out var id) && id==poll &&
                   at<=DateTimeOffset.UtcNow.ToUnixTimeSeconds() && entry.TryGetProperty("usage",out var u) &&
                   u.ValueKind==JsonValueKind.Object)result.Add(entry.GetProperty("profileID").GetGuid());
            }
        }catch(Exception){result.Clear();}
        return result;
    }
    static string FailureKind(string? error)=>error switch{
        "The Codex executable could not be found."=>"missing",
        "Codex app-server did not respond before the timeout."=>"timeout",
        "Codex did not return an account identity."=>"login",
        "No weekly Codex Usage window is available."=>"weekly",
        _ when error?.StartsWith("Codex app-server failed to start:",StringComparison.Ordinal)==true=>"launch",
        _=>"unknown"
    };
    static async Task WaitForCache(CoreClient core){
        Console.WriteLine("stage quotas");
        var poll=core.State.PollID;
        if(!Guard.Fixture)Console.WriteLine($"poll {poll:N}");
        var watch=Stopwatch.StartNew();
        int last=-1;
        while(true){
            var rows=core.State.Accounts;
            var fresh=Guard.Fixture?rows.Where(x=>x.UsageStatus=="loaded").Select(x=>x.Profile.Id).ToHashSet():CachedFor(poll,Store);
            int count=rows.Count(x=>fresh.Contains(x.Profile.Id));
            if(count!=last){Console.WriteLine($"quotas {count} {rows.Length}");last=count;}
            if(count==rows.Length || watch.ElapsedMilliseconds>=25000 ||
               (watch.ElapsedMilliseconds>=3000 && rows.All(x=>fresh.Contains(x.Profile.Id) || x.UsageStatus is "stale" or "unavailable"))){
                if(count<rows.Length){
                    var kinds=rows.Where(x=>!fresh.Contains(x.Profile.Id)).Select(x=>FailureKind(x.UsageError)).Distinct().ToArray();
                    string reason=kinds.Length==1?kinds[0]:"unknown";
                    if(reason=="unknown" && watch.ElapsedMilliseconds>=25000)reason="timeout";
                    Console.WriteLine($"quota-error {reason} {count} {rows.Length}");
                }
                break;
            }
            await Task.Delay(250);
        }
    }
    static async Task<int> Execute(string path,string home,Guid active,Guid target){
        Console.WriteLine("stage init");
        FileStream? locked=null;
        LoginInspector.Inspection? recovery=null;
        string? removalProof=null;
        if(!Guard.Fixture){
            try{
                locked=LoginInspector.Open(Path.Combine(home,"auth.json"));
                var pre=LoginInspector.Inspect(locked,Store,DeskPaths.Legacy,target,targetKey,operation=="remove-damaged");
                if(operation is "remove-confirmed" or "remove-damaged"){
                    removalProof=pre.Proof;
                    if(removalProof==null || ticket!=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(removalProof)))){
                        locked.Dispose();return 44;
                    }
                }
                if(operation=="connect-current"){
                    if(!pre.Allows(active,expectedKey)){locked.Dispose();return 28;}
                    recovery=pre;
                }else if(operation=="bootstrap" ? !pre.Empty || expectedKey!=pre.Identity.Key
                    : pre.Empty || pre.Active!=active || expectedKey!=pre.Identity.Key){
                    locked.Dispose();return 28;
                }
            }catch{locked?.Dispose();return target==Guid.Empty?30:51;}
        }
        using var readGuard=locked;
        await using var core=new CoreClient(path,Guard.Fixture?AppContext.BaseDirectory:Store,home,!Guard.Fixture);
        try{await core.InitializeAsync(operation=="bootstrap" || recovery!=null,recovery?.Proof).WaitAsync(TimeSpan.FromSeconds(45));}
        catch(TimeoutException){return 25;}catch(Exception){return 26;}
        finally{locked?.Dispose();}
        Console.WriteLine("stage account");
        if(operation=="bootstrap" || recovery!=null){
            if(core.State.ActiveAccountID is not Guid saved || !Ready(core.State,saved))return 28;
            if(recovery!=null && !recovery.Preserved(saved,core.State.Accounts.Select(x=>x.Profile.Id)))return 45;
            active=saved;
        }
        int code;
        if(!Guard.Fixture && operation=="switch-confirmed")Guard.Recheck=()=>{
            using var file=LoginInspector.Open(Path.Combine(home,"auth.json"));
            var check=LoginInspector.Inspect(file,Store,DeskPaths.Legacy,target,targetKey);
            if(check.Active!=active || check.Identity.Key!=expectedKey)throw new InvalidDataException();
        };
        try{
            if(operation=="add" || operation=="remove-confirmed" || operation=="remove-damaged"){
                code=await Manage(core,active,target,operation=="add",removalProof);
            }else code=await Apply(core,active,target);
        }catch(Exception){return Guard.Failure!=0?Guard.Failure:27;}
        finally{Guard.Recheck=null;}
        if(Guard.Failure!=0)return Guard.Failure;
        if(code!=0)return code;
        if(!Guard.Fixture){
            Guid result=operation=="switch-confirmed"?target:active;
            try{
                using var read=LoginInspector.Open(Path.Combine(home,"auth.json"));
                var actual=LoginInspector.Inspect(read,Store,DeskPaths.Legacy);
                if(actual.Empty || actual.Active!=result || operation=="switch-confirmed" && actual.Identity.Key!=targetKey || recovery!=null && actual.Identity.Key!=recovery.Identity.Key)return 14;
                Console.WriteLine($"verified {result:N}");
            }catch{return 14;}
        }
        if(!Guard.Fixture || target!=Guid.Empty || operation=="add")await WaitForCache(core);
        foreach(var row in core.State.Accounts){
            Guid selected=operation=="switch-confirmed"?target:active;
            if(!Guard.Fixture && row.Profile.Id!=selected && LoginInspector.Evidence(Store,row.Profile.Id).Ticket is string version)
                Console.WriteLine($"ticket {row.Profile.Id:N} {version}");
            if(!Guard.Fixture && row.Profile.Id!=selected && !LoginInspector.Saved(Store,selected,row.Profile.Id)){
                Console.WriteLine($"invalid {row.Profile.Id:N}"+(LoginInspector.Damaged(Store,row.Profile.Id)?" removable":""));
                continue;
            }
            if(!Guard.Fixture && LoginInspector.SavedPlan(Store,row.Profile.Id,row.Profile.Email) is string plan)
                Console.WriteLine($"plan {row.Profile.Id:N} {plan}");
            if(row.Subscription!=null)
                Console.WriteLine(row.Profile.Id.ToString("N")+" "+row.Subscription.ActiveUntil.ToLocalTime().ToString("yyyy-MM-dd"));
        }
        return 0;
    }
    static async Task<int> Manage(IAccountClient core,Guid active,Guid target,bool add,string? proof=null){
        var s=core.State;
        if(!Ready(s,active) || !string.IsNullOrWhiteSpace(s.Error))return 13;
        var before=s.Accounts.Select(r=>r.Profile.Id).ToHashSet();
        if(!add){
            if(target==Guid.Empty || target==active || !before.Remove(target))return 13;
            Console.WriteLine("stage remove");
            if(core is CoreClient client)await client.RemoveAsync(target,operation=="remove-damaged",proof);
            else return 44;
            var result=core.State;
            if(!Ready(result,active) || !before.SetEquals(result.Accounts.Select(r=>r.Profile.Id)))return 44;
            if(!Guard.Fixture){
                if(Directory.Exists(Path.Combine(Store,"accounts",target.ToString("D"))))return 44;
                string cache=Path.Combine(Store,"usage-cache.json");
                if(File.Exists(cache)){
                    if(new FileInfo(cache).Length>524288 || (File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0)return 44;
                    using var data=JsonDocument.Parse(File.ReadAllBytes(cache));
                    if(data.RootElement.GetProperty("entries").EnumerateArray().Any(x=>x.GetProperty("profileID").GetGuid()==target))return 44;
                }
            }
            return 0;
        }
        if(before.Count>=100)return 50;
        if(target!=Guid.Empty)return 13;
        Console.WriteLine("stage login");
        bool cancel=false;
        Interlocked.Exchange(ref Guard.LoginAllowed,1);
        try{
            await core.CommandAsync("add");
            var stop=Task.Run(()=>Console.ReadLine());
            var elapsed=Stopwatch.StartNew();
            while(core.State.IsAddingAccount){
                if(!cancel && (stop.IsCompleted || elapsed.Elapsed.TotalSeconds>=600)){
                    cancel=true;Interlocked.Exchange(ref Guard.LoginAllowed,0);
                    await core.CommandAsync("cancelAdd");
                }else if(Guard.Fixture && !cancel && elapsed.ElapsedMilliseconds>=400){
                    await core.CommandAsync("fixtureComplete");
                }
                if(elapsed.Elapsed.TotalSeconds>625)return 45;
                await Task.Delay(150);
            }
        }finally{Interlocked.Exchange(ref Guard.LoginAllowed,0);}
        var final=core.State;
        if(!Ready(final,active))return 45;
        var current=final.Accounts.Select(r=>r.Profile.Id).ToHashSet();
        if(current.Count==before.Count+1 && before.IsSubsetOf(current)){
            var added=current.Except(before).Single();
            if(!Guard.Fixture && !LoginInspector.Saved(Store,active,added))return 49;
            Console.WriteLine("stage saved");
            await core.CommandAsync("refresh");
            return 0;
        }
        if(cancel && current.SetEquals(before) && string.IsNullOrWhiteSpace(final.Error))return 40;
        return 43;
    }
    static bool Ready(AccountSnapshot s,Guid current)=>s.ActiveAccountID==current && s.ActiveIdentityConfirmed &&
        !s.IsAddingAccount && !s.IsMutating && !s.Settings.AutoResetEnabled &&
        s.Accounts.Count(r=>r.Profile.Id==current)==1 && s.Accounts.Select(r=>r.Profile.Id).Distinct().Count()==s.Accounts.Length;
    static async Task<int> Apply(IAccountClient client,Guid active,Guid target){
        var s=client.State;
        if(s.Error?.Contains("4393")==true)return 33;
        if(!s.ActiveIdentityConfirmed || s.ActiveAccountID==null)return 28;
        if(s.IsAddingAccount || s.IsMutating)return 29;
        if(!Ready(s,active))return 13;
        if(target==Guid.Empty)return 0;
        if(!String.IsNullOrWhiteSpace(s.Error))return 30;
        if(target==active || !s.Accounts.Any(r=>r.Profile.Id==target))return 13;
        Guard.Confirmed=true;
        try{await client.CommandAsync("switch",target);}
        finally{Guard.Confirmed=false;}
        var after=client.State;
        if(!Guard.Fixture && client is CoreClient && after.ActiveAccountID==active && !after.ActiveIdentityConfirmed && after.Error!=null)return 53;
        if(!Ready(after,target) || !s.Accounts.Select(x=>x.Profile.Id).ToHashSet().SetEquals(after.Accounts.Select(x=>x.Profile.Id)))return 14;
        return after.Error==null?0:15;
    }
    sealed class Fake(AccountSnapshot input):IAccountClient {
        public AccountSnapshot State{get;private set;}=input;
        public bool fail;
        public int calls;
        public event Action? Changed {add{} remove{}}
        public Task CommandAsync(string c,Guid? accountID=null,bool? value=null,string? language=null){
            if(c!="switch" || !Guard.Confirmed)throw new Exception();
            calls++;Guard.BeforeClose();
            if(!fail)State=State with {ActiveAccountID=accountID};
            return Task.CompletedTask;
        }
    }
    static async Task<int> Test(){
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var rows=new[]{a,b}.Select(id=>new AccountRow(new Profile(id,"test",null),"X",null,null)).ToArray();
        var s=AccountSnapshot.Empty with {Accounts=rows,ActiveAccountID=a};
        if(LoginInspector.Test()!=0 || !CliDiscovery.Test() ||
           FailureKind("The Codex executable could not be found.")!="missing" ||
           FailureKind("private detail")!="unknown")return 1;
        if(DesktopController.SameOwner(1,2,true) || DesktopController.SameOwner(1,1,false) ||
            !DesktopController.SameOwner(1,1,true))return 1;
        using(var self=Process.GetCurrentProcess())DesktopController.CheckOwner(self);
        if(DesktopController.SelectDesktop(false,()=>throw new ForeignDesktopException()) ||
           !DesktopController.SelectDesktop(true,()=>{}))return 1;
        try{DesktopController.SelectDesktop(null,()=>{});return 1;}catch(IOException){}
        try{DesktopController.SelectDesktop(true,()=>throw new ForeignDesktopException());return 1;}catch(ForeignDesktopException){}
        DesktopProcessTree.VerifyNoLateChildren([1,2],[(2,1),(4,3)]);
        try{DesktopProcessTree.VerifyNoLateChildren([1,2],[(5,2)]);return 1;}catch(IOException){}
        int checks=18;
        foreach(var bad in new[]{s with {ActiveAccountID=b},s with {ActiveIdentityConfirmed=false},s with {IsMutating=true},
                s with {IsAddingAccount=true},s with {Error="test"},s with {Accounts=[rows[0],rows[0]]},
                s with {Settings=new Preferences(AutoResetEnabled:true)}}){
            var denied=new Fake(bad);
            if(await Apply(denied,a,b) is not (13 or 28 or 29 or 30) || denied.calls!=0)return 1;
            checks++;
        }
        var fake=new Fake(s);
        if(await Apply(fake,a,a)!=13||await Apply(fake,a,Guid.NewGuid())!=13||await Apply(fake,a,Guid.Empty)!=0||fake.calls!=0)return 1;
        if(await Apply(fake,a,b)!=0||await Apply(fake,b,a)!=0||fake.calls!=2||Guard.Confirmed)return 1;
        fake.fail=true;
        if(await Apply(fake,a,b)!=14 || Guard.Confirmed)return 1;
        try{Guard.BeforeClose();return 1;}catch(IOException){}
        if(!Guard.AllowedUrl("https://auth.openai.com/oauth/authorize?fixture=1") ||
           !Guard.AllowedUrl("https://chatgpt.com/login?fixture=1"))return 1;
        foreach(var bad in new[]{"file:///fake","http://auth.openai.com/?a=1","https://example.com/?a=1",
                "https://auth.openai.com.example.com/?a=1","https://auth.openai.com:8123/?a=1",
                "https://test@auth.openai.com/?a=1","https://auth.openai.com/"}){
            if(Guard.AllowedUrl(bad))return 1;checks++;
        }
        if(await Manage(fake,a,a,false)!=13 || await Manage(fake,a,Guid.Empty,false)!=13 ||
            await Manage(fake,a,Guid.NewGuid(),false)!=13 || await Manage(fake,a,b,true)!=13)return 1;
        Console.WriteLine("Bridge checks OK: "+(checks+13));return 0;
    }
}
