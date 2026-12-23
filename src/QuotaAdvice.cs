using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace HarnessPanel {
internal sealed class QuotaAdvice {
    internal Slot profile;
    internal bool weekly;
    internal DateTime reset;
    internal int reserve;
    internal static bool Fresh(DateTime? at,DateTime now){
        return at.HasValue && at<=now && at>now.AddMinutes(-6);
    }
    internal static bool Live(double? n,DateTime? reset,DateTime now){
        return n>=0 && n<=100 && reset.HasValue && reset.Value.ToUniversalTime()>now;
    }
    static int Reserve(Slot s,DateTime now){
        if(s.stale || !Fresh(s.measured,now) || !Live(s.week,s.weekReset,now))return -1;
        if(s.Monthly)return -1;
        if(s.plan=="Pro")return s.week.Value;
        if(!Live(s.five,s.fiveReset,now))return -1;
        return Math.Min(s.five.Value,s.week.Value);
    }
    internal static QuotaAdvice Find(DeskState state,DeskSettings prefs,DateTime now,bool confirming=false){
        if(!prefs.suggestProfile || !state.identity.Connected || (state.working!=Operation.None && state.working!=Operation.Refresh) ||
           state.page!=(confirming?Screen.Confirm:Screen.Home) || state.data.quota==null)return null;
        var slots=state.profiles.slots;
        if(slots.Length<2 || slots.Count(s=>s.active)!=1 || state.Current.id!=state.identity.active)return null;
        var q=state.data.quota;
        if(q.month.HasValue || state.Current.Monthly || state.Current.pollFailed || state.Current.invalid)return null; // Do not compare monthly and weekly reserves.
        bool five=!state.Current.SingleWindow && state.data.Measured(false)>=state.refreshFloor && Live(q.five,q.fiveReset,now) && q.five<=prefs.Warning && Fresh(state.data.Measured(false),now);
        bool week=state.data.Measured(true)>=state.refreshFloor && Live(q.week,q.weekReset,now) && q.week<=prefs.Warning && Fresh(state.data.Measured(true),now);
        if(!five && !week)return null;
        bool weekly=week && (!five || q.week<=q.five);
        var best=new QuotaAdvice{weekly=weekly,
            reset=(weekly?q.weekReset:q.fiveReset).Value.ToUniversalTime()};
        foreach(var s in slots){
            if(s.invalid || s.measured<state.refreshFloor || s.active || s.id==state.identity.active || s.id==Guid.Empty || string.IsNullOrWhiteSpace(s.email))continue;
            int available=Reserve(s,now);
            if(available<=prefs.Warning || slots.Count(x=>x.id==s.id)!=1 ||
               !Profiles.DistinctWorkspace(slots,s))continue;
            if(best.profile!=null){
                if(available==best.reserve){
                    if(s.week<=best.profile.week)continue;
                }else if(prefs.preferSmaller?available>best.reserve:available<best.reserve)continue;
            }
            best.profile=s;best.reserve=available;
        }
        return best.profile==null?null:best;
    }
}
partial class Pulse {
    Guid hiddenOwner;
    DateTime hiddenUntil;
    Border adviceHost;
    string adviceStamp;
    void RefreshAdvice(){
        if(adviceHost==null)return;
        var now=DateTime.UtcNow;
        var result=QuotaAdvice.Find(state,settings,now);
        if(result!=null && hiddenOwner==state.identity.active && hiddenUntil==result.reset)result=null;
        var slot=result==null?null:result.profile;
        string stamp=slot==null?null:String.Join("|",state.identity.active,slot.id,slot.email,slot.workspace,slot.plan,slot.five,slot.week,
            result.weekly,result.reset.Ticks,slot.fiveReset,slot.weekReset);
        if(stamp==adviceStamp)return;
        adviceStamp=stamp;
        controls.Remove("advice");controls.Remove("hideAdvice");adviceHost.Child=null;
        if(slot==null)return;
        string title=slot.conflict?slot.Badge:settings.preferSmaller?"Меньший запас":"Наибольший запас";
        string balance=(slot.five.HasValue?"5 ч  "+slot.five+"%     ":"")+"7 д  "+slot.week+"%";
        var text=Stack(Txt(title,11.5,art.accent,600),
            Space(Txt(slot.email,compact?13:14,null,600),0,2,0,2),
            Txt((slot.plan==null || slot.conflict?"":slot.Badge+"    ")+balance,11.5,art.tone));
        var grid=Columns(-1,0,27);
        Put(grid,Space(text,0,0,5));
        var action=Put(grid,Btn("advice","Сменить на "+slot.Label,Center(Line(Txt("Сменить",12,null,500),
            Space(art.Icon("right",13),3))),()=>{
                var latest=QuotaAdvice.Find(state,settings,DateTime.UtcNow);
                if(latest==null || latest.profile.id!=slot.id || latest.profile.email!=slot.email || latest.profile.workspace!=slot.workspace || latest.reset!=result.reset){
                    RefreshAdvice();ResizePanel();return;
                }
                if(state.working!=Operation.None){Stage("Дождись обновления лимитов");return;}
                if(state.Choose(latest.profile,true)){state.suggestedReset=latest.reset;Draw("cancel");}
                else Stage("Проверь текущий вход и адрес профиля");
            },33,15),1);
        action.Width=compact?84:96;
        var next=slot.fiveReset.HasValue && slot.fiveReset<slot.weekReset?slot.fiveReset:slot.weekReset;
        Hint(action,(result.weekly?"Мало на неделю":"Мало на 5 часов")+"  "+slot.email+"  "+Art.ResetLabel(next,DateTime.Now));
        var hide=Put(grid,Btn("hideAdvice","Скрыть до сброса",Center(art.Icon("close",15,art.tone)),()=>{
            hiddenOwner=state.identity.active;hiddenUntil=result.reset;RefreshAdvice();ResizePanel();
        },28,14,false),2);
        Hint(hide,"Скрыть до сброса текущего лимита");
        adviceHost.Child=Space(Glass(Space(grid,compact?10:14,9,5,9),18,0,true),0,9);
    }
    FrameworkElement ChoiceRow(string id,string[] labels,int selected,Action<int> select){
        var grid=Columns(Enumerable.Range(0,labels.Length*2-1).Select(i=>i%2==0?-1d:3d).ToArray());
        for(int i=0;i<labels.Length;i++){
            int index=i;bool active=i==selected;
            var b=Btn(id+i,labels[i],Center(Txt(labels[i],compact?12.5:13.5,
                active?art.ink:art.tone,active?600:400)),()=>select(index),32,9,false);
            b.Background=active?art.active:System.Windows.Media.Brushes.Transparent;
            if(active){
                b.BorderBrush=art.B(art.light?"38253449":"46FFFFFF");b.BorderThickness=new Thickness(1);
                if(!art.north)b.Background=art.B(art.light?"E9FFFFFF":"35FFFFFF");
            }
            AutomationProperties.SetItemStatus(b,active?"Выбрано":"");
            Put(grid,b,i*2);
        }
        return new Border{Child=grid,Padding=new Thickness(3),CornerRadius=new CornerRadius(12),
            Background=art.B(art.light?"130E1E44":"50030610")};
    }
    void AdviceChanged(string id){
        hiddenOwner=Guid.Empty;
        RedrawOption(id);
    }
    void RedrawOption(string id){
        double offset=viewport.VerticalOffset;
        Draw(id);viewport.ScrollToVerticalOffset(offset);SaveSoon();
    }
    FrameworkElement AdviceSettings(){
        var box=Stack(Option("Предлагать аккаунт",Toggle("adviceOn","Предлагать аккаунт",settings.suggestProfile,v=>{
            settings.suggestProfile=v;AdviceChanged("adviceOn");
        })));
        box.Children.Add(Option("Уведомлять о лимите",Toggle("notifyLimit","Уведомлять о низком лимите",settings.notifyLimit,v=>{
            settings.notifyLimit=v;RedrawOption("notifyLimit");
            if(v && tour)ShowLimitAlert();
        }),38));
        box.Children.Add(Option("Уведомлять о сворачивании",Toggle("notifyTray","Уведомлять при сворачивании в трей",settings.notifyTray,v=>{
            settings.notifyTray=v;SaveSoon();
        }),38));
        if(settings.notifyLimit)
            box.Children.Add(Space(Txt("По одному уведомлению до сброса каждого лимита",12.5,art.tone,400,true),0,2,0,7));
        if(settings.suggestProfile || settings.notifyLimit){
            var thresholds=new[]{5,10,20};
            box.Children.Add(Space(Txt("Порог остатка на 5 часов или неделю",13,art.tone),0,3,0,7));
            box.Children.Add(ChoiceRow("limit:",new[]{"5%","10%","20%"},Array.IndexOf(thresholds,settings.Warning),i=>{
                settings.warningPercent=thresholds[i];AdviceChanged("limit:"+i);
            }));
        }
        if(settings.suggestProfile){
            box.Children.Add(Space(Txt("Какой профиль предложить",13,art.tone),0,12,0,7));
            box.Children.Add(ChoiceRow("order:",compact?new[]{"Больше","Меньше"}:new[]{"Больше запаса","Меньше запаса"},settings.preferSmaller?1:0,i=>{
                settings.preferSmaller=i==1;AdviceChanged("order:"+i);
            }));
            box.Children.Add(Space(Txt("У подходящего профиля каждый доступный лимит выше "+settings.Warning+"%",12.5,art.tone,400,true),0,9,0,6));
        }
        return SettingsBody(box);
    }
}
}
