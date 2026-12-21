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
    static bool Fresh(DateTime? at,DateTime now){
        return at.HasValue && at<=now && at>now.AddMinutes(-6);
    }
    static bool Live(double? n,DateTime? reset,DateTime now){
        return n>=0 && n<=100 && reset.HasValue && reset.Value.ToUniversalTime()>now;
    }
    static int Reserve(Slot s,DateTime now){
        if(s.stale || !Fresh(s.measured,now) || !Live(s.week,s.weekReset,now))return -1;
        if(s.plan=="Pro" && !s.five.HasValue && !s.fiveReset.HasValue)return s.week.Value;
        if(!Live(s.five,s.fiveReset,now))return -1;
        return Math.Min(s.five.Value,s.week.Value);
    }
    internal static bool Eligible(Slot s,DeskSettings prefs,DateTime now){return prefs.suggestProfile && !s.active && Reserve(s,now)>prefs.Warning;}
    internal static QuotaAdvice Find(DeskState state,DeskSettings prefs,DateTime now){
        if(!prefs.suggestProfile || !state.identity.Connected || (state.working!=Operation.None && state.working!=Operation.Refresh) ||
           state.page!=Screen.Home || state.data.quota==null)return null;
        var slots=state.profiles.slots;
        if(slots.Length<2 || slots.Count(s=>s.active)!=1 || state.Current.id!=state.identity.active)return null;
        var q=state.data.quota;
        if(q.month.HasValue)return null; // The profile cache has no comparable monthly window.
        bool five=Live(q.five,q.fiveReset,now) && q.five<=prefs.Warning && Fresh(state.data.Measured(false),now);
        bool week=Live(q.week,q.weekReset,now) && q.week<=prefs.Warning && Fresh(state.data.Measured(true),now);
        if(!five && !week)return null;
        bool weekly=week && (!five || q.week<=q.five);
        var best=new QuotaAdvice{weekly=weekly,
            reset=(weekly?q.weekReset:q.fiveReset).Value.ToUniversalTime()};
        foreach(var s in slots){
            if(s.active || s.id==state.identity.active || s.id==Guid.Empty || string.IsNullOrWhiteSpace(s.email))continue;
            int available=Reserve(s,now);
            if(available<=prefs.Warning || slots.Count(x=>x.id==s.id)!=1 ||
               slots.Count(x=>String.Equals(s.email,x.email,StringComparison.OrdinalIgnoreCase))!=1)continue;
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
    internal Guid compared;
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
        string stamp=slot==null?null:String.Join("|",state.identity.active,slot.id,slot.email,slot.plan,slot.five,slot.week,
            result.weekly,result.reset.Ticks,slot.fiveReset,slot.weekReset);
        if(stamp==adviceStamp)return;
        adviceStamp=stamp;
        controls.Remove("advice");controls.Remove("hideAdvice");adviceHost.Child=null;
        if(slot==null)return;
        string title=settings.preferSmaller?"Меньший запас":"Наибольший запас";
        string balance=(slot.five.HasValue?"5 ч  "+slot.five+"%     ":"")+"7 д  "+slot.week+"%";
        var text=Stack(Txt(title,11.5,art.accent,600),
            Space(Txt(slot.email,compact?13:14,null,600),0,2,0,2),
            Txt((slot.plan==null?"":slot.plan+"      ")+balance,11.5,art.tone));
        var grid=Columns(-1,0,27);
        Put(grid,Space(text,0,0,5));
        var action=Put(grid,Btn("advice","Сравнить с "+slot.email,Center(Line(Txt("Сравнить",12,null,500),
            Space(art.Icon("right",13),3))),()=>{
                var latest=QuotaAdvice.Find(state,settings,DateTime.UtcNow);
                if(latest==null || latest.profile.id!=slot.id || latest.profile.email!=slot.email || latest.reset!=result.reset){
                    RefreshAdvice();ResizePanel();return;
                }
                // Scroll to the candidate. Only an explicit click on its card can open confirmation.
                anchor=slot.id;compared=slot.id;focusedSlot=Guid.Empty;rowOffset=0;Navigate(true);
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
        var grid=Columns(labels.Length==2?new double[]{-1,4,-1}:new double[]{-1,4,-1,4,-1});
        for(int i=0;i<labels.Length;i++){
            int index=i;bool active=i==selected;
            var b=Btn(id+i,labels[i],Center(Line(active?Space(art.Icon("check",13),0,0,4):null,
                Txt(labels[i],compact?11.5:12.5,active?art.ink:art.tone,active?600:400))),()=>select(index),32,10,false);
            b.Background=active?art.active:art.glass;b.BorderThickness=new Thickness(active?1.2:0);
            if(active)b.BorderBrush=art.B(art.accent);
            AutomationProperties.SetItemStatus(b,active?"Выбрано":"");
            Put(grid,b,i*2);
        }
        return grid;
    }
    void AdviceChanged(string id){
        hiddenOwner=Guid.Empty;
        double offset=viewport.VerticalOffset;
        Draw(id);viewport.ScrollToVerticalOffset(offset);SaveSoon();
    }
    FrameworkElement AdviceSettings(){
        var box=Stack(Option("Предлагать аккаунт",Toggle("adviceOn","Предлагать аккаунт",settings.suggestProfile,v=>{
            settings.suggestProfile=v;AdviceChanged("adviceOn");
        })));
        if(settings.suggestProfile){
            var thresholds=new[]{5,10,20};
            box.Children.Add(Space(Txt("Когда осталось не больше",12,art.tone),0,3,0,7));
            box.Children.Add(ChoiceRow("limit:",new[]{"5%","10%","20%"},Array.IndexOf(thresholds,settings.Warning),i=>{
                settings.warningPercent=thresholds[i];AdviceChanged("limit:"+i);
            }));
            box.Children.Add(Space(Txt("Какой запас выбрать",12,art.tone),0,12,0,7));
            box.Children.Add(ChoiceRow("order:",compact?new[]{"Больше","Меньше"}:new[]{"Самый большой","Самый маленький"},settings.preferSmaller?1:0,i=>{
                settings.preferSmaller=i==1;AdviceChanged("order:"+i);
            }));
            box.Children.Add(Space(Txt("Сравниваем меньший остаток у каждого аккаунта\nОба лимита должны быть выше порога",11.5,art.tone,400,true),0,9,0,6));
        }
        return Glass(Space(box,compact?10:14,3,compact?10:14,3),18);
    }
}
}
