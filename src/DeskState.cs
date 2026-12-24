using System;
using System.Collections.Generic;
using System.Linq;
namespace HarnessPanel {
enum Screen { Welcome, Home, Accounts, Settings, Icons, Confirm, Error, Shortcut }
enum Operation { None, Connect, Refresh, Switch, Add, Remove }
enum Outcome { Success, Unchanged, LaunchFailed, Unknown }
sealed class DeskState {
    public Screen page=Screen.Welcome,iconFrom=Screen.Home,settingsFrom=Screen.Home;
    public Operation pending,working;
    public bool manage,forwardList,forwardManage,verified;
    public Slot target;
    public Profiles profiles=new Profiles();
    public Identity identity=new Identity{code=-1};
    public Guid source;
    public string notice,error;
    public long epoch;
    public DateTime boundary=DateTime.MinValue;
    // A recent cached value can still predate a failed refresh.
    internal DateTime refreshFloor;
    public Snapshot data=new Snapshot();
    public string chosen;
    public readonly HashSet<string> folded=new HashSet<string>();
    public readonly HashSet<string> expanded=new HashSet<string>();
    public readonly List<string> order=new List<string>();
    public Slot Current {get{return profiles.slots.SingleOrDefault(s=>s.active);}}
    public Row Selected {get{return data.rows.FirstOrDefault(x=>x.id==chosen);}}
    internal bool QuotasPending {get{return working==Operation.Refresh ||
        verified && (working==Operation.Switch || working==Operation.Connect);}}
    internal void FinishOperation(){
        // A timer read started after early confirmation must not replace the final poll.
        if(QuotasPending)epoch++;
        working=Operation.None;verified=false;
    }
    public bool Locked {get{return working!=Operation.None && !verified && working!=Operation.Refresh;}}
    public void Clear(DateTime since){
        epoch++;refreshFloor=DateTime.MinValue;boundary=since;data=new Snapshot();chosen=null;order.Clear();folded.Clear();expanded.Clear();
    }
    public void Apply(Snapshot next,Selection saved){
        if(data.launch!=next.launch && data.launch!=default(DateTime)){order.Clear();chosen=null;folded.Clear();}
        if(data.rows.Count>1 && next.rows.Count>1 && data.launch==next.launch){
            // Activity order in SQLite changes on every write. Keep existing rows stationary.
            var rank=data.rows.Select((r,i)=>new {r.id,i}).Where(x=>x.id!=null).ToDictionary(x=>x.id,x=>x.i);
            next.rows=next.rows.OrderBy(r=>r.id!=null && rank.ContainsKey(r.id)?rank[r.id]:int.MaxValue).ToList();
        }
        data=next;
        order.RemoveAll(k=>!next.rows.Any(r=>r.projectKey==k));
        expanded.RemoveWhere(k=>next.rows.Count(r=>r.projectKey==k)<=3);
        folded.RemoveWhere(k=>!order.Contains(k));
        foreach(var r in next.rows)
            if(!order.Contains(r.projectKey)){
                order.Add(r.projectKey);
                if(saved.folded.Contains(DeskSettings.Opaque(r.projectKey)))folded.Add(r.projectKey);
            }
        if(Selected!=null)return;
        var restored=next.rows.FirstOrDefault(r=>saved.chosen!=null && DeskSettings.Opaque(r.id)==saved.chosen)
            ?? next.rows.Where(r=>!r.finished && !r.quiet).OrderByDescending(r=>r.lastEvent).FirstOrDefault()
            ?? next.rows.OrderByDescending(r=>r.lastEvent).FirstOrDefault();
        chosen=restored==null?null:restored.id;
    }
    internal bool fromHome;
    internal DateTime? suggestedReset;
    public bool Choose(Slot slot,bool direct=false){
        var current=Current;
        if((direct ? page!=Screen.Home || !identity.Connected : page!=Screen.Accounts) || working!=Operation.None || current==null || slot==null || current.id!=identity.active ||
           slot.active || !profiles.slots.Contains(slot) || String.IsNullOrWhiteSpace(slot.email) ||
           slot.NeedsLogin && (!manage || direct) ||
           slot.invalid && (!manage || direct || !slot.removable) || !Profiles.DistinctWorkspace(profiles.slots,slot) ||
           !Profiles.Valid(profiles.slots,slot.id,current.id))return false;
        fromHome=direct;suggestedReset=null;
        if(direct)manage=false;
        target=slot;source=current.id;pending=manage?Operation.Remove:Operation.Switch;
        page=Screen.Confirm;notice=null;return true;
    }
    public bool CanRetry(){
        return pending==Operation.Switch && Current!=null && identity.active==source && Current.id==source &&
            target!=null && Profiles.Valid(profiles.slots,target.id,source) &&
            profiles.slots.Any(s=>s.id==target.id && s.email==target.email && s.workspace==target.workspace && !s.invalid && !s.NeedsLogin);
    }
    internal static Outcome SwitchResult(int code,Guid from,Guid to,Guid actual){
        if(actual==Guid.Empty || from==to)return Outcome.Unknown;
        if(actual==from)return Outcome.Unchanged;
        if(actual!=to)return Outcome.Unknown;
        if(code==0)return Outcome.Success;
        return code==15?Outcome.LaunchFailed:Outcome.Unknown;
    }
}
}
