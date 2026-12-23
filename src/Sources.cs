using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HarnessPanel {
[DataContract] class WindowLimit { [DataMember] public double? used_percent; [DataMember] public int? window_minutes; [DataMember] public long? resets_at; }
[DataContract] class Limits { [DataMember] public string limit_id; [DataMember] public WindowLimit primary,secondary; }
[DataContract] class Usage { [DataMember] public long? input_tokens,cached_input_tokens,total_tokens; }
[DataContract] class Info { [DataMember] public Usage last_token_usage,total_token_usage; [DataMember] public long? model_context_window; }
[DataContract] class Counter { [DataMember] public Info info; [DataMember] public Limits rate_limits; }
class Row {
    public string id,projectKey,project,title,model,effort;
    public bool aborted,quiet;
    public Row Copy(){return (Row)MemberwiseClone();}
    public DateTime lastEvent;
    public DateTime time;
    public bool started,finished;
    public long? input,window,cache,taskTokens;
    internal bool taskChecked;
    public double? five,week,month;
    public int monthDays;
    public DateTime? monthReset;
    public DateTime? fiveReset,weekReset;
    public int? Percent {get{return input>0 && cache.HasValue && cache>=0 && cache<=input ?
        (int?)Math.Floor(100.0*cache.Value/input.Value) : null;}}
}
class Snapshot {
    public string quotaAge;
    public DateTime launch;
    public string status="Codex закрыт";
    public List<Row> rows=new List<Row>();
    public Row quota;
    internal void UseActiveQuota(Profiles profiles,DateTime now){
        if(profiles.slots.Count(x=>x.active)!=1)return;
        var current=profiles.slots.First(x=>x.active);
        if(current.stale || !current.measured.HasValue || current.measured>now || current.measured<=now.AddMinutes(-20))return;

        if(!current.five.HasValue && !current.week.HasValue && !current.month.HasValue)return;
        MergeQuota(new Row{time=current.measured.Value,month=current.month,monthReset=current.monthReset,monthDays=current.monthDays,five=current.five,week=current.week,fiveReset=current.fiveReset,weekReset=current.weekReset});
        quotaAge=current.age;
    }
    // Keep the two quota windows independently. A newer event can omit one of them.
    internal void MergeQuota(Row sample){
        if(sample==null || (!sample.five.HasValue && !sample.week.HasValue && !sample.month.HasValue))return;
        if(quota==null)quota=new Row();
        if(sample.five.HasValue && (!quota.five.HasValue || sample.time>=(fiveTime==default(DateTime)?quota.time:fiveTime))){
            quota.five=sample.five;quota.fiveReset=sample.fiveReset;fiveTime=sample.time;
        }
        if(sample.week.HasValue && (!quota.week.HasValue || sample.time>=(weekTime==default(DateTime)?quota.time:weekTime))){
            quota.week=sample.week;quota.weekReset=sample.weekReset;weekTime=sample.time;
        }
        if(sample.month.HasValue && sample.time>=monthTime){
            quota.month=sample.month;quota.monthDays=sample.monthDays;quota.monthReset=sample.monthReset;monthTime=sample.time;
        }
        if(sample.time>quota.time)quota.time=sample.time;
    }
    DateTime fiveTime,weekTime,monthTime;
    internal DateTime MonthMeasured {get{return monthTime==default(DateTime) && quota!=null?quota.time:monthTime;}}
    internal DateTime Measured(bool weekly){
        var t=weekly?weekTime:fiveTime;
        return t==default(DateTime) && quota!=null?quota.time:t;
    }
    public void Add(Row r){
        if(r==null)return;
        MergeQuota(r);
        rows.Add(r);
    }
}
static partial class Counters {
    static readonly byte[] Tail=new byte[524288];
    static readonly DataContractJsonSerializer Decoder=new DataContractJsonSerializer(typeof(Counter));
    // Match only the fixed event header. Never deserialize a session or message.
    static readonly Regex Header=new Regex(@"^\{""timestamp"":""([0-9T:Z.+-]{20,35})"",(?:""ordinal"":\d+,)?""type"":""event_msg"",""payload"":\{""type"":""(token_count|task_started|task_complete|turn_aborted)""",RegexOptions.CultureInvariant);
    static readonly byte[] Marker=Encoding.ASCII.GetBytes("{\"timestamp\":\"");
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static void SetLimit(Row r,WindowLimit l,DateTime now){
        if(l==null || !(l.used_percent>=0 && l.used_percent<=100) || !(l.resets_at>0 && l.resets_at<253402300800L))return;
        DateTime reset=Epoch.AddSeconds(l.resets_at.Value);
        if(reset<=now)return;
        if(l.window_minutes==300){r.five=100-l.used_percent;r.fiveReset=reset;}
        if(l.window_minutes==10080){r.week=100-l.used_percent;r.weekReset=reset;}
        if(l.window_minutes>=28*1440 && l.window_minutes<=31*1440 && l.window_minutes%1440==0){
            r.month=100-l.used_percent;r.monthReset=reset;r.monthDays=l.window_minutes.Value/1440;
        }
    }
    public static Row Parse(byte[] b,int length,bool partial,DateTime since,DateTime now,out bool done){
        done=false;
        int end=length;
        Row r=null;DateTime last=DateTime.MinValue;
        while(end>0){
            int start=Array.LastIndexOf<byte>(b,10,end-1)+1;
            int len=end-start;end=start-1;
            if((partial && start==0)||len<Marker.Length)continue;
            int j=0;while(j<Marker.Length && b[start+j]==Marker[j])j++;
            if(j!=Marker.Length)continue;
            Match m=Header.Match(Encoding.ASCII.GetString(b,start,Math.Min(180,len)));
            if(!m.Success)continue;
            DateTime stamp;
            if(!DateTime.TryParse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture,
               System.Globalization.DateTimeStyles.AdjustToUniversal|System.Globalization.DateTimeStyles.AssumeUniversal,out stamp))continue;
            if(stamp<since)break;
            if(stamp>now.AddSeconds(3))continue;
            if(last==DateTime.MinValue)last=stamp;
            string type=m.Groups[2].Value;
            if(type=="turn_aborted"){if(r==null)done=true;break;}
            if(type=="task_complete"){
                if(r!=null || done)break;
                done=true;continue;
            }
            if(type=="task_started"){if(r==null && !done)r=new Row{time=stamp};if(r!=null)r.started=!done;break;}
            if(r!=null || len>16384)continue;
            try {
                // Deserialize only the counter payload; unknown fields are ignored.
                int off=m.Value.IndexOf("\"payload\":",StringComparison.Ordinal)+10;
                int tail=start+len-1;
                if(b[tail]==13)tail--;
                if(b[tail]!=125 || b[tail-1]!=125)continue;
                Counter c;
                using(var payload=new MemoryStream(b,start+off,tail-start-off,false))
                    c=(Counter)Decoder.ReadObject(payload);
                if(c==null)continue;
                r=new Row{time=stamp};
                if(c.info!=null && c.info.last_token_usage!=null){
                    Usage u=c.info.last_token_usage;
                    if(u.input_tokens>0)r.input=u.input_tokens;
                    if(c.info.model_context_window>0)r.window=c.info.model_context_window;
                    r.cache=u.cached_input_tokens;
                }
                if(c.rate_limits!=null && c.rate_limits.limit_id=="codex"){
                    SetLimit(r,c.rate_limits.primary,now);SetLimit(r,c.rate_limits.secondary,now);
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}catch(SerializationException){}catch(System.Xml.XmlException){}
        }
        if(r!=null){r.finished=done;r.lastEvent=last;}
        return r;
    }
    public static Row Read(string file,DateTime since,DateTime now,out bool done){
        DateTime latest;bool aborted;
        return Read(file,since,now,out done,out latest,out aborted);
    }
    public static Row Read(string file,DateTime since,DateTime now,out bool done,out DateTime latest,out bool aborted){
        latest=DateTime.MinValue;aborted=false;
        done=false;
        lock(Tail)using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long length=s.Length;
            int n=(int)Math.Min(length,524288);
            byte[] buf=Tail;
            try {
                s.Position=length-n;
                int used=0,k;
                while(used<n && (k=s.Read(buf,used,n-used))>0)used+=k;
                Row row=Parse(buf,used,length>n,since,now,out done);
                if(row!=null)latest=row.lastEvent;
                else if(done){
                    // A cancelled or empty turn still has a state, never borrow old token figures.
                    for(int end=used;end>0;){
                        int start=Array.LastIndexOf<byte>(buf,10,end-1)+1;
                        int len=end-start;end=start-1;
                        if(len<20 || buf[start]!=123)continue;
                        Match m=Header.Match(Encoding.ASCII.GetString(buf,start,Math.Min(180,len)));
                        if(!m.Success)continue;
                        if(m.Groups[2].Value=="turn_aborted" || m.Groups[2].Value=="task_complete"){
                            DateTime stamp;
                            if(DateTime.TryParse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.AdjustToUniversal|System.Globalization.DateTimeStyles.AssumeUniversal,out stamp)
                                && stamp>=since && stamp<=now.AddSeconds(3)){latest=stamp;aborted=m.Groups[2].Value=="turn_aborted";break;}
                        }
                    }
                }
                return row;
            }finally{Array.Clear(buf,0,n);}
        }
    }
}
static class Desktop {
    // Recheck creation time as well as PID. A reused PID is a different session.
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long born,out long end,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    static readonly object launchLock=new object();
    static int oldest;
    static DateTime created;
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr process,uint milliseconds);
    static bool StillRunning(){
        if(oldest==0)return false;
        IntPtr h=OpenProcess(0x101000,false,oldest);
        if(h==IntPtr.Zero)return false;
        try{
            long born,end,kernel,user;
            return GetProcessTimes(h,out born,out end,out kernel,out user) &&
                born==created.ToFileTimeUtc() && WaitForSingleObject(h,0)==258;
        }finally{CloseHandle(h);}
    }
    public static DateTime Launch(){
        lock(launchLock){
            if(StillRunning())return created;
            oldest=0;
            return Scan();
        }
    }
    static DateTime Scan(){
        DateTime first=DateTime.MaxValue;
        foreach(Process p in Process.GetProcessesByName("ChatGPT").Concat(Process.GetProcessesByName("Codex")))using(p){
            try{
                string file=p.MainModule.FileName;
                if(file.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0 &&
                   !file.EndsWith(@"\Programs\Codex\Codex.exe",StringComparison.OrdinalIgnoreCase) &&
                   !file.EndsWith(@"\OpenAI\Codex\Codex.exe",StringComparison.OrdinalIgnoreCase))continue;
                DateTime t=p.StartTime.ToUniversalTime();
                if(t<first){first=t;oldest=p.Id;created=t;}
            }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
        return first;
    }
}
static class Source {
    internal const string Waiting="Начни задачу в Codex, чтобы увидеть расход токенов";
    internal static readonly TimeSpan Recent=TimeSpan.FromMinutes(15);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle f,StringBuilder name,uint size,uint flags);
    internal static string PhysicalHome(string home){
        if(!Regex.IsMatch(home,@"^[a-zA-Z]:\\"))throw new IOException();
        string file=Path.Combine(home,"state_5.sqlite");
        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            var name=new StringBuilder(2048);
            uint n=GetFinalPathNameByHandle(stream.SafeFileHandle,name,(uint)name.Capacity,0);
            if(n==0||n>=name.Capacity)throw new IOException();
            string physical=Local(name.ToString());
            if(!Regex.IsMatch(physical,@"^[a-zA-Z]:\\") || Path.GetFileName(physical)!="state_5.sqlite")throw new IOException();
            return Path.GetDirectoryName(physical);
        }
    }
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr d,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare16_v2(IntPtr d,[MarshalAs(UnmanagedType.LPWStr)]string sql,int bytes,out IntPtr st,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr st);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr st,int col);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr st);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr d);
    static string Col(IntPtr st,int i){return Marshal.PtrToStringUni(sqlite3_column_text16(st,i))??"";}
    static string Local(string p){return p.StartsWith(@"\\?\")?p.Substring(4):p;}
    static bool SafeFile(string home,string f){
        if(!Regex.IsMatch(f,@"^[a-zA-Z]:\\") || f.IndexOf(':',2)>=0)return false;
        string root=Path.Combine(home,"sessions")+@"\";
        if(!Path.GetFullPath(f).StartsWith(root,StringComparison.OrdinalIgnoreCase)||
            !Regex.IsMatch(f.Substring(root.Length),@"^\d{4}\\\d{2}\\\d{2}\\rollout-[\dT.Za-f-]+\.jsonl$"))return false;
        for(string p=f;p.Length>=root.Length-1;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal sealed class ThreadInfo {
        public string Id,File,Title,Model,Effort,Folder,Project,Name;
    }
    internal static string NormalizePath(string path){
        return Local(path??"").Replace('/','\\').TrimEnd('\\');
    }
    internal static void AssignProject(ThreadInfo item,Dictionary<string,string[]> roots){
        if(!string.IsNullOrEmpty(item.Project) && !string.IsNullOrWhiteSpace(item.Name))return;
        string cwd=NormalizePath(item.Folder);
        string best=null;
        foreach(string root in roots.Keys)
            if(root.Length>0 && (best==null || root.Length>best.Length) &&
               (cwd.Equals(root,StringComparison.OrdinalIgnoreCase)||cwd.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase)))best=root;
        if(best!=null){item.Project=roots[best][0];item.Name=roots[best][1];}
        if(String.IsNullOrWhiteSpace(item.Name)){item.Project="";item.Name="Без проекта";}
    }
    internal static string Model(string raw){
        if(String.IsNullOrWhiteSpace(raw))return "Модель неизвестна";
        Match m=Regex.Match(raw,@"^gpt-(\d+(?:\.\d+)*)(?:-(astra|sol))?$",RegexOptions.IgnoreCase);
        return m.Success?"GPT-"+m.Groups[1].Value+(!m.Groups[2].Success?"":" "+Cap(m.Groups[2].Value)):raw;
    }
    internal static string Cap(string text){
        return string.IsNullOrWhiteSpace(text)?"—":char.ToUpperInvariant(text[0])+text.Substring(1);
    }
    static void Query(IntPtr db,string sql,Action<IntPtr> read){
        IntPtr st=IntPtr.Zero;
        try{
            if(sqlite3_prepare16_v2(db,sql,-1,out st,IntPtr.Zero)!=0)throw new IOException();
            int rc;
            while((rc=sqlite3_step(st))==100)read(st);
            if(rc!=101)throw new IOException();
        }finally{if(st!=IntPtr.Zero)sqlite3_finalize(st);}
    }
    static HashSet<string> Columns(IntPtr db,string table){
        var cols=new HashSet<string>();
        Query(db,"PRAGMA table_info("+table+")",st=>cols.Add(Col(st,1)));
        return cols;
    }
    internal static List<ThreadInfo> Index(string home,DateTime since,DateTime now,HashSet<string> tracked){
        var threads=new List<ThreadInfo>();
        var roots=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        IntPtr db=IntPtr.Zero;
        try{
            byte[] path=Encoding.UTF8.GetBytes(Path.Combine(home,"state_5.sqlite")+"\0");
            if(sqlite3_open_v2(path,out db,1,IntPtr.Zero)!=0)throw new IOException();
            var fields=Columns(db,"threads");
            var projects=Columns(db,"projects");
            bool names=projects.Contains("id") && projects.Contains("name");
            bool linked=names && fields.Contains("project_id");
            var rootFields=Columns(db,"project_roots");
            if(names && rootFields.Contains("path") && rootFields.Contains("project_id")){
                Query(db,@"SELECT r.path,p.id,p.name FROM project_roots r JOIN projects p ON p.id=r.project_id
                    ORDER BY p.id",st=>{
                    string key=NormalizePath(Col(st,0));
                    if(!roots.ContainsKey(key))roots.Add(key,new[]{Col(st,1),Col(st,2)});
                    else if(roots[key][0]!=Col(st,1))roots[key]=new[]{"","Без проекта"};
                });
            }
            Func<string,string> field=n=>fields.Contains(n)?"t."+n:"''";
            // Only Desktop metadata, never first_user_message, preview, or message payloads.
            string title=fields.Contains("name")?"COALESCE(NULLIF(trim(t.name),''),"+field("title")+")":field("title");
            long cutoff=(long)(new DateTime(Math.Max(since.Ticks,now.Subtract(Recent).Ticks),DateTimeKind.Utc)-new DateTime(1970,1,1)).TotalSeconds;
            string retained=String.Join(",",tracked.Where(k=>Regex.IsMatch(k,@"^[0-9a-fA-F-]{1,64}$")).Select(k=>"'"+k+"'"));
            string sql="SELECT t.id,t.rollout_path,"+title+","+field("model")+","+field("reasoning_effort")+","+field("cwd")+","+
                (linked?"p.id,p.name":"'', ''")+" FROM threads t "+(linked?"LEFT JOIN projects p ON p.id=t.project_id ":"")+
                "WHERE t.archived=0 AND t.originator='Codex Desktop' AND t.creator_account_id IS NOT NULL AND (t.updated_at>="+cutoff+
                (retained.Length>0?" OR t.id IN ("+retained+")":"")+") ORDER BY t.updated_at DESC,t.id LIMIT 128";
            Query(db,sql,st=>{
                var t=new ThreadInfo{Id=Col(st,0),File=Local(Col(st,1)),Title=Col(st,2),Model=Col(st,3),Effort=Col(st,4),
                                      Folder=Col(st,5),Project=Col(st,6),Name=Col(st,7)};
                AssignProject(t,roots);threads.Add(t);
            });
        }finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
        return threads;
    }

    // Instance scoped to one UI lifetime. Never share cached rows between account sessions.
    internal sealed class Reader {
        sealed class Cached {public string path;public long length;public DateTime stamp;public Row row;}
        readonly Dictionary<string,Cached> cache=new Dictionary<string,Cached>();
        int cursor;
        DateTime launch;
        Guid owner;
        string physical;
        internal int FilesRead;
        public Snapshot Get(Profiles profiles, DateTime boundary, string selected){
            var active=profiles.slots.SingleOrDefault(x=>x.active);
            if(active==null)return new Snapshot{status="Проверь вход в Codex"};
            DateTime start=Desktop.Launch(),now=DateTime.UtcNow;
            if(start==DateTime.MaxValue){
                cache.Clear();launch=start;
                var idle=new Snapshot{status="Codex не обнаружен",launch=start};
                idle.UseActiveQuota(profiles,now);return idle;
            }
            string home=PhysicalHome(DeskPaths.Home());
            if(start!=launch || active.id!=owner || physical!=home){
                cache.Clear();launch=start;owner=active.id;physical=home;
            }
            var result=Read(home,boundary>start?boundary:start,now,selected);
            if(Desktop.Launch()!=start)throw new IOException();
            result.launch=start;result.UseActiveQuota(profiles,now);
            return result;
        }
        internal Snapshot Read(string home,DateTime since,DateTime now,string selected){
            var result=new Snapshot{status=Waiting};
            var tracked=new HashSet<string>(cache.Where(x=>x.Value.row!=null &&
                x.Value.row.lastEvent>now-Recent && (!x.Value.row.finished || x.Key==selected)).Select(x=>x.Key));
            var all=Index(home,since,now,tracked);
            foreach(string gone in cache.Keys.Where(k=>!all.Any(t=>t.Id==k)).ToList())cache.Remove(gone);
            if(all.Count==0)return result;
            int next=cursor%all.Count, reads=0;
            var batch=all.Skip(next).Concat(all.Take(next)).OrderByDescending(x=>x.Id==selected);
            foreach(var t in batch){
                Cached c;
                cache.TryGetValue(t.Id,out c);
                try{
                    if(!SafeFile(home,t.File)){cache.Remove(t.Id);continue;}
                    var file=new FileInfo(t.File);
                    if(!file.Exists || file.LastWriteTimeUtc<since){cache.Remove(t.Id);continue;}
                    if(c==null || c.path!=t.File || c.stamp!=file.LastWriteTimeUtc || c.length!=file.Length){
                        if(reads>=8)continue;
                        reads++;FilesRead++;
                        bool done,abort;DateTime stamp;
                        var row=Counters.Read(t.File,since,now,out done,out stamp,out abort);
                        if(row==null && done && stamp!=DateTime.MinValue)
                            row=new Row{finished=true,aborted=abort,time=stamp,lastEvent=stamp};
                        cache[t.Id]=new Cached{path=t.File,stamp=file.LastWriteTimeUtc,length=file.Length,row=row};
                    }
                }catch(Exception ex){
                    if(!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException))throw;
                    cache.Remove(t.Id);
                }
            }
            cursor=(next+7)%all.Count;
            Row latestFinished=null;
            foreach(var t in all){
                Cached c;
                if(!cache.TryGetValue(t.Id,out c)||c.row==null || c.row.time<since)continue;
                if(c.row.lastEvent<=now-Recent)continue;
                var r=c.row.Copy();
                r.id=t.Id;r.projectKey=t.Project;r.project=t.Name;
                r.title=String.IsNullOrWhiteSpace(t.Title)?"Чат без названия":Regex.Replace(t.Title,@"\s+"," ").Trim();
                r.model=Model(t.Model);r.effort=Cap(t.Effort);
                r.quiet=!r.finished && now-r.lastEvent>TimeSpan.FromMinutes(5);
                if(r.fiveReset<=now)r.five=null;
                if(r.weekReset<=now)r.week=null;
                if(r.monthReset<=now)r.month=null;
                if(r.time<now.AddMinutes(-20)){r.five=null;r.week=null;r.month=null;}
                // A chat event does not establish the current workspace. Only use the profile cache for quotas.
                if(!r.finished || r.id==selected)result.rows.Add(r);
                else if(latestFinished==null || r.lastEvent>latestFinished.lastEvent)latestFinished=r;
            }
            if(result.rows.Count==0 && latestFinished!=null)result.rows.Add(latestFinished);
            // At most one deeper counter scan per poll, even with many finished chats.
            var chosen=result.rows.FirstOrDefault(r=>r.id==selected) ??
                result.rows.Where(r=>!r.finished && !r.quiet).OrderByDescending(r=>r.lastEvent).FirstOrDefault() ??
                result.rows.OrderByDescending(r=>r.lastEvent).FirstOrDefault();
            if(chosen!=null && !chosen.taskChecked && (chosen.input.HasValue || chosen.finished && !chosen.aborted)){
                var entry=cache[chosen.id];
                var current=all.First(t=>t.Id==chosen.id);
                if(current.File==entry.path && SafeFile(home,entry.path)){
                    chosen.taskTokens=entry.row.taskTokens=Counters.TaskTotal(entry.path,entry.length,entry.stamp,chosen.time,since,now,chosen.input.HasValue?null:chosen);
                    entry.row.input=chosen.input;entry.row.cache=chosen.cache;entry.row.window=chosen.window;entry.row.time=chosen.time;
                    entry.row.taskChecked=true;
                }
            }
            if(result.rows.Count>0)result.status=null;
            return result;
        }
    }
    public static Snapshot Get(){
        try{return new Reader().Get(Profiles.Get(),DateTime.MinValue,null);}
        catch{return new Snapshot{status="Данные недоступны"};}
    }
}
}
