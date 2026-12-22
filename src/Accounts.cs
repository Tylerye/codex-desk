using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Linq;

namespace HarnessPanel {
[DataContract] class ProfileKey {
    [DataMember] public Guid id;
    [DataMember] public string email,accountID;
}
[DataContract] class RegistryView {
    [DataMember] public ProfileKey[] accounts;
    [DataMember] public Guid activeAccountID;
}
[DataContract] class LocalUsage {
    [DataMember] public int? remainingPercent,fiveHourRemainingPercent,resetCreditsRemaining;
    [DataMember] public string resetsAt,fiveHourResetsAt;
}
[DataContract] class Entry {
    [DataMember] public Guid profileID;
    [DataMember] public string fetchedAt,pollID;
    [DataMember] public LocalUsage usage;
}
[DataContract] class UsageView {
    [DataMember] public Entry[] entries;
}
class Slot {
    internal Guid id;
    internal bool active;
    internal int? five,week,credits;
    internal string email,subscription,plan,workspace;
    internal bool conflict,invalid,removable,pollFailed;
    internal string ticket;
    internal Guid poll;
    internal string Badge {get{
        string type=plan=="Team"?"Business":plan??"Пространство";
        return conflict && workspace!=null?type+"  #"+workspace.Substring(0,6):type;
    }}
    internal string Label {get{return (email??"Нет адреса")+(conflict?"  /  "+Badge:"");}}
    internal DateTime? fiveReset,weekReset;
    internal DateTime? measured;
    internal bool stale;
    internal string age="—";
}
sealed class Identity {
    public int code;
    public string label,key;
    public Guid active;
    public Guid expected,existing;
    public bool Mismatch {get{return code==47 && expected!=Guid.Empty;}}
    public bool Recoverable {get{return Mismatch && key!=null;}}
    public bool Connected {get{return code==0 && active!=Guid.Empty;}}
    public bool New {get{return code==0 && active==Guid.Empty;}}
}
class Profiles {
    public Slot[] slots=new Slot[0];
    internal const int Capacity=100;
    internal static bool DistinctWorkspace(Slot[] list,Slot slot){
        var same=list.Where(x=>String.Equals(x.email,slot.email,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(same.Length<2)return true;
        return same.All(x=>x.workspace!=null && x.workspace.Length==64) &&
            same.Select(x=>x.workspace.Substring(0,6)).Distinct().Count()==same.Length;
    }
    public string message;
    public bool emptyStore;
    internal bool datesChecked;
    public void KeepVisibleDates(Profiles previous){
        if(datesChecked || previous==null)return;
        foreach(var item in slots){
            var old=previous.slots.FirstOrDefault(x=>x.id==item.id && x.email==item.email);
            if(old!=null){item.subscription=old.subscription;item.plan=old.plan;}
        }
    }
    static readonly string Folder=DeskPaths.Store;
    static readonly string RegistryPath=Path.Combine(Folder,"accounts.json");
    static FileStream OpenLocal(string p){
        DeskPaths.RejectLinks(Folder);
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_SWITCHER_DATA_HOME")) ||
           (File.GetAttributes(Folder)&FileAttributes.ReparsePoint)!=0 ||
           (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0 || new FileInfo(p).Length>524288)throw new IOException();
        return new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
    }
    static T Read<T>(string p){
        using(var file=OpenLocal(p))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(file);
    }
    static DateTime Time(string iso){
        DateTime value;
        return DateTime.TryParse(iso,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out value)?value:DateTime.MinValue;
    }
    static int? Remaining(int? percent,string reset,DateTime now){
        return percent>=0 && percent<=100 && Time(reset)>now?percent:null;
    }
    public static Profiles Map(RegistryView r,UsageView cache,DateTime now){
        if(r==null || r.accounts==null || r.accounts.Length<1 ||
           r.accounts.Any(p=>p==null || p.id==Guid.Empty) || r.accounts.Select(p=>p.id).Distinct().Count()!=r.accounts.Length ||
           r.accounts.Count(p=>p.id==r.activeAccountID)!=1)return new Profiles{message="Подключи текущий вход Codex"};
        var list=new List<Slot>();
        foreach(var p in r.accounts){
            var v=new Slot{id=p.id,active=p.id==r.activeAccountID,email=p.email,
                workspace=String.IsNullOrWhiteSpace(p.accountID)?null:DeskSettings.Opaque(p.accountID+"\n"+(p.email??"").ToUpperInvariant()),
                conflict=r.accounts.Count(x=>String.Equals(x.email,p.email,StringComparison.OrdinalIgnoreCase))>1};
            list.Add(v);
            if(cache==null || cache.entries==null)continue;
            var matches=cache.entries.Where(x=>x!=null && x.profileID==p.id).ToArray();
            if(matches.Length!=1 || matches[0].usage==null)continue;
            var item=matches[0];
            Guid.TryParse(item.pollID,out v.poll);
            var measured=Time(item.fetchedAt);
            double mins=(now-measured).TotalMinutes;
            if(mins<0 || mins>=1440){v.age="старые";continue;}
            v.measured=measured;v.stale=mins>=20;
            v.age=mins<1?"<1 мин":mins<60?(int)mins+" мин":(int)(mins/60)+" ч";
            v.five=Remaining(item.usage.fiveHourRemainingPercent,item.usage.fiveHourResetsAt,now);
            v.week=Remaining(item.usage.remainingPercent,item.usage.resetsAt,now);
            if(v.five.HasValue)v.fiveReset=Time(item.usage.fiveHourResetsAt);
            if(v.week.HasValue)v.weekReset=Time(item.usage.resetsAt);
            if(!v.stale && item.usage.resetCreditsRemaining>=0)v.credits=item.usage.resetCreditsRemaining;
        }
        return new Profiles{slots=list.ToArray()};
    }
    public static Profiles Get(bool includeDates=false){
        try{
            if(!File.Exists(RegistryPath))return new Profiles{emptyStore=!DeskPaths.Legacy&&!Directory.Exists(RegistryPath),message=DeskPaths.Legacy?"Хранилище Switcher не найдено":"Войди в Codex, затем подключи профиль"};
            var reg=Read<RegistryView>(RegistryPath);
            if(!DeskPaths.Legacy && reg!=null && reg.accounts!=null && reg.accounts.Length==0 && reg.activeAccountID==Guid.Empty)
                return new Profiles{emptyStore=true};
            UsageView cache=null;
            try{cache=Read<UsageView>(Path.Combine(Folder,"usage-cache.json"));}catch(Exception){}
            var v=Map(reg,cache,DateTime.UtcNow);
            if(includeDates){AttachDates(v);v.datesChecked=true;}
            return v;
        }catch(Exception){return new Profiles{message="Список профилей недоступен"};}
    }
    public static bool Valid(Slot[] slots,Guid target,Guid active){
        return target!=Guid.Empty && target!=active && slots.Count(x=>x.active)==1 && slots.Any(x=>x.active && x.id==active) &&
            slots.Count(x=>x.id==target && !x.active)==1;
    }
    public static int Probe(){
        var v=Get();
        Program.Report("Profiles={0} Active={1} Fresh={2} Credits={3}",v.slots.Length,v.slots.Count(x=>x.active),v.slots.Count(x=>!x.stale && (x.week.HasValue||x.five.HasValue)),v.slots.Count(x=>x.credits.HasValue));
        return v.slots.Length>0?0:1;
    }
    public static string Status(int code,bool change){
        switch(code){
            case 0:return change?"Аккаунт изменен\nПроверь запуск Codex":"Обновление завершено";
            case 10:return "Закрой Switcher через трей и повтори";
            case 11:return "Проверь автосброс в Switcher";
            case 12:return "Движок недоступен\nПроверь установку";
            case 13:return "Список профилей изменился";
            case 14:return "Новый вход не подтвержден";
            case 15:return "Аккаунт сменился, запуск не подтвержден";
            case 2:return "Не удалось передать команду";
            case 20:return "Не удалось прочитать список профилей";
            case 21:return "Не удалось запустить компонент .NET";
            case 22:return "Команда не дошла до движка";
            case 23:return "Не получен ответ движка";
            case 25:return "Движок не ответил за 45 секунд";
            case 26:return "Не удалось загрузить данные входа";
            case 27:return "Прервалась связь с движком";
            case 28:return "Текущий вход не подтвержден";
            case 29:return "Движок занят другой операцией";
            case 30:return "Ошибка проверки профилей";
            case 31:return "Не удалось закрыть Codex";
            case 32:return "За 30 секунд Codex не закрылся";
            case 33:return "Не подтвержден путь профиля Codex";
            case 40:return "Добавление отменено";
            case 41:return "Неожиданный адрес входа";
            case 42:return "Браузер не открылся";
            case 43:return "Вход не завершен или профиль уже есть";
            case 44:return "Обнови список и выбери профиль заново";
            case 46:return "Сначала подключи профиль Codex";
            case 48:return "Не удалось скопировать ссылку\nПопробуй снова или открой браузер";
            case 50:return "Можно сохранить до 100 профилей";
            case 51:return "Проверь сохраненный вход выбранного пространства";
            case 52:return "Закрой Codex в другом сеансе Windows";
            case 53:return "Не удалось проверить или сохранить текущий вход";
            case 49:return "Не удалось подтвердить сохранение входа\nПроверь список профилей";
            case 45:return "Проверь список аккаунтов";
            default:return "Проверь вход в Codex";
        }
    }
    internal static string Hint(int code){
        if(code==31 || code==32)return "Выйди из Codex через Ctrl+Q";
        if(code==10)return "Оставь только Codex Desk";
        if(code==43)return "Проверь выбранную почту";
        if(code==44)return "Обнови список профилей";
        if(code==15)return "Открой Codex вручную";
        if(code==33)return "Проверь .codex и LocalHome.txt";
        if(code==28 || code==30)return "Проверь вход в Codex";
        if(code==13 || code==29)return "Обнови список аккаунтов";
        return "Проверь текущий вход перед повтором";
    }
    static readonly object TimeLock=new object();
    internal static bool ValidCount(int count,int total,int existing){
        return count>=0 && total>0 && count<=total && total<=Math.Max(Capacity,existing+1);
    }
    internal sealed class Result {
        public string Summary;
        public string Problem;
        internal static string Diagnosis(string code){
            switch(code){
                case "missing":return "Не найден codex.exe\nПроверь установку Codex Desktop";
                case "launch":return "Не удалось запустить codex.exe";
                case "timeout":return "Codex не ответил вовремя\nПопробуй еще раз";
                case "login":return "Проверь вход в Codex Desktop";
                case "weekly":return "Codex не вернул недельный лимит";
                default:return "Попробуй обновить лимиты позже";
            }
        }
    }
    static Guid lastPoll;
    static HashSet<Guid> removableSlots=new HashSet<Guid>();
    internal static void CheckPoll(Slot row,Guid poll){
        if(poll==Guid.Empty || row.poll==poll)return;
        row.pollFailed=row.stale=true;row.credits=null;
    }
    static HashSet<Guid> invalidSlots=new HashSet<Guid>();
    static Dictionary<Guid,string> dates=new Dictionary<Guid,string>();
    static Dictionary<Guid,string> tickets=new Dictionary<Guid,string>();
    static Dictionary<Guid,string> plans=new Dictionary<Guid,string>();
    internal static void AttachDates(Profiles v){
        lock(TimeLock)foreach(var row in v.slots){
            CheckPoll(row,lastPoll);
            tickets.TryGetValue(row.id,out row.ticket);
            if(invalidSlots.Contains(row.id)){
                row.removable=removableSlots.Contains(row.id);
                row.invalid=true;row.five=row.week=row.credits=null;row.measured=null;
                row.fiveReset=row.weekReset=null;row.age="Проверь вход";
                continue;
            }
            dates.TryGetValue(row.id,out row.subscription);
            plans.TryGetValue(row.id,out row.plan);
        }
    }
    static ProcessStartInfo EngineStart(string option){
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Engine");
        string dotnet=Path.Combine(folder,"dotnet","dotnet.exe");
        var psi=new ProcessStartInfo(dotnet,"DeskEngine.dll"+option){
            WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        psi.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        psi.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"]="0";
        return psi;
    }
    internal static string Stamp(){
        try{
            string home=DeskPaths.Home();
            string auth=Path.Combine(home,"auth.json");
            var current=new FileInfo(auth);var list=new FileInfo(RegistryPath);
            return (current.Exists?current.LastWriteTimeUtc.Ticks+"-"+current.Length:"none")+":"+
                (list.Exists?list.LastWriteTimeUtc.Ticks+"-"+list.Length:"none");
        }catch{return null;}
    }
    internal static Identity Inspect(){
        try{
            using(var p=Process.Start(EngineStart(" --inspect"))){
                p.StandardInput.Close();
                p.ErrorDataReceived+=(o,e)=>{};p.BeginErrorReadLine();
                var output=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(10000)){try{p.Kill();}catch{}return new Identity{code=25};}
                if(p.ExitCode!=0)return new Identity{code=p.ExitCode};
                string[] fields=output.Result.Trim().Split(' ');
                Guid id;
                Guid existing;
                if(fields.Length==5 && fields[0]=="mismatch" && Guid.TryParseExact(fields[1],"N",out id) &&
                    id!=Guid.Empty && Guid.TryParseExact(fields[4],"N",out existing) &&
                    (fields[2]=="-" || fields[2].Length==64 && fields[2].All(Uri.IsHexDigit)) && fields[3].Length<2048)
                    return new Identity{code=47,expected=id,existing=existing,key=fields[2]=="-"?null:fields[2],
                        label=Encoding.UTF8.GetString(Convert.FromBase64String(fields[3]))};
                if(fields.Length==4 && fields[0]=="identity" && Guid.TryParseExact(fields[1],"N",out id) &&
                    fields[2].Length==64 && fields[2].All(Uri.IsHexDigit) && fields[3].Length<2048)
                    return new Identity{active=id,key=fields[2],label=Encoding.UTF8.GetString(Convert.FromBase64String(fields[3]))};
            }
        }catch{}
        return new Identity{code=12};
    }
    internal static int CheckHome(){
        using(var child=Process.Start(EngineStart(" --home-check"))){
            child.StandardInput.Close();
            child.WaitForExit();
            return child.ExitCode;
        }
    }
    internal static int Request(Guid target,Guid active,string expectedEmail,bool fixture=false,Action<string> progress=null,
            bool add=false,bool remove=false,CancellationToken cancel=default(CancellationToken),bool bootstrap=false,
            string identityKey=null,Action<Guid> verified=null,Result result=null,bool recover=false,bool copyLogin=false,string workspace=null,bool damaged=false,string ticket=null){
        bool change=target!=Guid.Empty && !remove;
        if(add && (remove || target!=Guid.Empty) || remove && target==Guid.Empty)return 13;
        if(result==null)result=new Result();
        int step=20;
        try{
            var before=fixture?null:Get();
            var slots=fixture?new[]{new Slot{id=active,active=true},new Slot{id=target,email=expectedEmail}}:before.slots;
            if(!fixture && (String.IsNullOrEmpty(identityKey) || identityKey.Length!=64 || !identityKey.All(Uri.IsHexDigit)))return 28;
            if(recover && (bootstrap || fixture || add || remove || change))return 13;
            if(bootstrap){
                if(active!=Guid.Empty || target!=Guid.Empty || slots.Length!=0 || add || remove || fixture || !before.emptyStore)return 13;
            }else if(active==Guid.Empty || !slots.Any(s=>s.id==active&&s.active))return 13;
            if(add && slots.Length>=Capacity)return 50;
            if((change||remove) && (!Valid(slots,target,active)||string.IsNullOrWhiteSpace(expectedEmail)||
                slots.Single(s=>s.id==target).email!=expectedEmail || !fixture && (workspace==null || slots.Single(s=>s.id==target).workspace!=workspace || !DistinctWorkspace(slots,slots.Single(s=>s.id==target)))))return 13;
            if(remove && !fixture && String.IsNullOrEmpty(ticket))return 44;
            var psi=EngineStart(fixture?" --fixture":"");
            step=21;
            using(var child=Process.Start(psi)){
                step=22;
                child.ErrorDataReceived+=(o,e)=>{};child.BeginErrorReadLine();
                string op=recover?"connect-current":bootstrap?"bootstrap":add?(copyLogin?"add-copy":"add"):remove?(damaged?"remove-damaged":"remove-confirmed"):change?"switch-confirmed":"refresh";
                byte[] command=Encoding.ASCII.GetBytes(op+" "+active.ToString("N")+" "+target.ToString("N")+(fixture?"":" "+identityKey+(change||remove?" "+workspace:"")+(remove?" "+ticket:""))+"\n");
                child.StandardInput.BaseStream.Write(command,0,command.Length);
                child.StandardInput.BaseStream.Flush();
                if(!add)child.StandardInput.Close();
                using(var registration=add?cancel.Register(()=>{try{child.StandardInput.Close();}catch(Exception){}}):default(CancellationTokenRegistration)){
                Guid poll=Guid.Empty;
                var confirmed=new Dictionary<Guid,string>();
                var removable=new HashSet<Guid>();
                var invalid=new HashSet<Guid>();
                var fresh=new Dictionary<Guid,string>();var labels=new Dictionary<Guid,string>();
                string line;bool seen=false;
                step=23;
                while((line=child.StandardOutput.ReadLine())!=null){
                    if(progress!=null)switch(line){
                        case "stage login":progress(copyLogin?"Готовлю ссылку":"Открываю страницу входа");break;
                        case "stage copied":progress("Ссылка скопирована\nВставь ее в нужный профиль браузера");break;
                        case "stage saved":progress("Профиль сохранен на этом ПК");break;
                        case "stage browser":progress("Заверши вход в браузере");break;
                        case "stage remove":progress("Удаляю локальный профиль");break;
                        case "stage quotas":progress(add?"Профиль сохранен\nОбновляю лимиты":"Обновляю лимиты");break;
                        case "stage verify":progress("Проверяю движок");break;
                        case "stage init":progress("Загружаю профили");break;
                        case "stage account":progress("Сверяю текущий вход");break;
                        case "stage close":progress("Закрываю Codex");break;
                        case "stage restart":progress("Запускаю Codex");break;
                    }
                    if(fixture && line=="fixture-ok")seen=true;
                    string[] parts=line.Split(' ');
                    int count,total;
                    if(parts.Length==4 && parts[0]=="quota-error" && int.TryParse(parts[2],out count) &&
                       int.TryParse(parts[3],out total) && count<total && ValidCount(count,total,slots.Length)){
                        result.Summary=count==0?"Лимиты не получены":"Обновлено "+count+" из "+total;
                        result.Problem=Result.Diagnosis(parts[1]);continue;
                    }
                    if(parts.Length==3 && parts[0]=="quotas" && int.TryParse(parts[1],out count) && int.TryParse(parts[2],out total)
                       && ValidCount(count,total,slots.Length)){
                        result.Summary=count==total?"Лимиты обновлены  "+count+" из "+total:"Обновлено "+count+" из "+total;
                        if(progress!=null)progress((add?"Профиль сохранен\n":"")+"Обновляю лимиты  "+count+" из "+total);
                        continue;
                    }
                    Guid id;DateTime t;
                    if(parts.Length==3 && parts[0]=="ticket" && Guid.TryParseExact(parts[1],"N",out id) &&
                       parts[2].Length==64 && parts[2].All(Uri.IsHexDigit)){confirmed[id]=parts[2];continue;}
                    if(parts.Length==2 && parts[0]=="poll" && Guid.TryParseExact(parts[1],"N",out id)){poll=id;continue;}
                    if((parts.Length==2 || parts.Length==3 && parts[2]=="removable") && parts[0]=="invalid" && Guid.TryParseExact(parts[1],"N",out id)){
                        if(parts.Length==3)removable.Add(id);
                        invalid.Add(id);continue;
                    }
                    if(parts.Length==3 && parts[0]=="plan" && Guid.TryParseExact(parts[1],"N",out id) &&
                       new[]{"Free","Go","Plus","Pro","Team","Business","Enterprise","Edu"}.Contains(parts[2])){
                        labels[id]=parts[2];continue;
                    }
                    if(parts.Length==2 && parts[0]=="verified" && Guid.TryParseExact(parts[1],"N",out id) && id!=Guid.Empty){
                        if(verified!=null && (recover || bootstrap || id==(change?target:active)))verified(id);
                        continue;
                    }
                    if(parts.Length==2 && Guid.TryParseExact(parts[0],"N",out id) && (add||slots.Any(s=>s.id==id)) &&
                       DateTime.TryParseExact(parts[1],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out t))
                        fresh[id]=t.ToString("dd.MM.yy");
                }
                child.WaitForExit();
                if(child.ExitCode!=0)return child.ExitCode;
                if(fixture)return seen?0:24;
                var after=Get().slots;
                if(bootstrap && after.Count(s=>s.active)!=1)return 28;
                if(recover && (after.Count(s=>s.active)!=1 || slots.Any(s=>!after.Any(a=>a.id==s.id))))return 45;
                if(!recover && !bootstrap && !after.Any(s=>s.active && s.id==(change?target:active)))return 14;
                if(change && !new HashSet<Guid>(slots.Select(s=>s.id)).SetEquals(after.Select(s=>s.id)))return 13;
                if(remove && !new HashSet<Guid>(slots.Where(s=>s.id!=target).Select(s=>s.id)).SetEquals(after.Select(s=>s.id)))return 44;
                if(add && (after.Length!=slots.Length+1 || slots.Any(s=>!after.Any(a=>a.id==s.id))))return 45;
                if(poll==Guid.Empty)return 24;
                lock(TimeLock){lastPoll=poll;tickets=confirmed;removableSlots=removable;dates=fresh;plans=labels;invalidSlots=invalid;}
                return 0;
                }
            }
        }catch(Exception){return step;}
    }
}
}
