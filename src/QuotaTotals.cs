using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HarnessPanel {
sealed class QuotaTotals {
    // Only the active profile snapshot can supplement a window in its own cache.
    internal static double? Reading(Slot slot,Snapshot active,bool weekly,DateTime now,DateTime floor,
        out DateTime? at,out DateTime? reset){
        double? value=weekly?slot.LongValue:slot.five;
        reset=weekly?slot.LongReset:slot.fiveReset;
        at=slot.stale?null:slot.measured;
        if(slot.pollFailed || slot.invalid || (!weekly && slot.SingleWindow))return null;
        if(slot.active && active!=null && active.quota!=null){
            var q=active.quota;
            var recent=weekly?(slot.Monthly?q.month:q.week):q.five;
            var measured=slot.Monthly?active.MonthMeasured:active.Measured(weekly);
            if(recent.HasValue && (!at.HasValue || measured>=at) && measured<=now){
                value=recent;reset=weekly?(slot.Monthly?q.monthReset:q.weekReset):q.fiveReset;at=measured;
            }
        }
        return at>=floor && QuotaAdvice.Fresh(at,now) && QuotaAdvice.Live(value,reset,now)?value:null;
    }
    internal sealed class Window {
        internal double sum;
        internal int count;
        internal DateTime? next;
        internal void Include(double? value,DateTime? reset){
            if(!value.HasValue)return;
            sum+=value.Value;count++;
            var utc=reset.Value.ToUniversalTime();
            if(next==null || utc<next)next=utc;
        }
    }
    internal sealed class Group {
        internal Window five=new Window(),week=new Window(),month=new Window();
        internal int profiles,total;
    }
    internal readonly SortedDictionary<string,Group> plans=new SortedDictionary<string,Group>();
    internal int included,stale,missing,unknown;
    internal DateTime? oldest;
    internal static QuotaTotals Compute(Slot[] slots,DateTime now,DateTime floor=default(DateTime),Snapshot active=null){
        var result=new QuotaTotals();
        foreach(var entries in slots.GroupBy(x=>x.id)){
            var s=entries.First();
            if(s.invalid || s.id==Guid.Empty || entries.Count()!=1){result.missing++;continue;}
            Group g=null;
            if(!String.IsNullOrWhiteSpace(s.plan)){
                if(!result.plans.TryGetValue(s.DisplayPlan,out g))result.plans[s.DisplayPlan]=g=new Group();
                g.total++;
            }
            DateTime? at5,at7,reset5,reset7;
            var five=Reading(s,active,false,now,floor,out at5,out reset5);
            var week=Reading(s,active,true,now,floor,out at7,out reset7);
            if(!five.HasValue && !week.HasValue){
                if(s.measured.HasValue && (s.stale || s.measured<floor || !QuotaAdvice.Fresh(s.measured,now)))result.stale++;
                else result.missing++;
                continue;
            }
            if(g==null){result.unknown++;continue;}
            g.five.Include(five,reset5);
            (s.Monthly?g.month:g.week).Include(week,reset7);
            g.profiles++;result.included++;
            var first=!five.HasValue?at7:!week.HasValue || at5<at7?at5:at7;
            if(!result.oldest.HasValue || first<result.oldest)result.oldest=first;
        }
        return result;
    }
}
partial class Pulse {
    internal bool allLimits;
    internal static string ProfileCount(int count){
        int last=count%10;
        bool teen=count%100>=11 && count%100<=14;
        return count+(teen?" профилей":last==1?" профиль":last>=2 && last<=4?" профиля":" профилей");
    }
    internal static string UpdatedAt(DateTime at,DateTime now){
        var age=now-at;
        return age.TotalSeconds<60?"Обновлено только что":age.TotalMinutes<60?
            "Обновлено "+(int)age.TotalMinutes+" мин назад":"Обновлено в "+at.ToLocalTime().ToString("HH:mm");
    }
    internal static string Allowance(QuotaTotals.Window w){
        if(w.count==0)return "Нет замеров";
        return (w.sum/100d).ToString("0.##",Art.Ru)+" из "+w.count+" ("+
            (w.sum/w.count).ToString("0",Art.Ru)+"%)";
    }
    FrameworkElement TotalBar(string name,QuotaTotals.Window w,int total){
        var label=Columns(-1,0);
        Put(label,Txt(name,compact?12:13,art.tone,500));
        if(w.count<total)Put(label,Txt(w.count+"/"+total,11.5,art.tone,500),1);
        var amount=Txt(Allowance(w),compact?13:15,null,600,true);
        var bar=Stack(label,Space(amount,0,2),Space(art.Meter(w.sum/(100*w.count)),0,6,0,5),
            ResetText(w.next,compact?11.5:12));
        Hint(bar,"Учтено "+w.count+" из "+total+" — "+name+"\nБлижайший сброс: "+
            w.next.Value.ToLocalTime().ToString("d MMMM yyyy, HH:mm",Art.Ru));
        return bar;
    }
    FrameworkElement Totals(){
        var now=DateTime.UtcNow;
        var slots=state.profiles.slots;
        var totals=QuotaTotals.Compute(slots,now,state.refreshFloor,state.data);
        var header=Columns(-1,0);
        bool busy=state.QuotasPending;
        var info=Stack(Txt("Учтено профилей: "+totals.included+" из "+slots.Length,compact?13:14,null,600,true));
        string status=busy?"Обновляю лимиты":totals.oldest.HasValue?UpdatedAt(totals.oldest.Value,now):null;
        if(status!=null)info.Children.Add(Space(Txt(status,12.5,art.tone),0,2));
        if(!busy && totals.oldest.HasValue)Hint(info,"Время самого раннего замера в сводке");
        Put(header,info);
        var update=Put(header,ActionButton("refreshTotals","Обновить",()=>Begin(Operation.Refresh),"refresh",false,34),1);
        update.Width=compact?103:115;update.IsEnabled=state.working==Operation.None;
        update.Opacity=busy?.55:1;
        var box=Stack(Space(header,2,4,1,3));
        var notes=new List<string>();
        if(totals.stale>0)notes.Add("Без свежего замера: "+totals.stale);
        if(totals.missing>0)notes.Add((busy?"Ждем замер: ":"Нет данных: ")+totals.missing);
        if(totals.unknown>0)notes.Add("Тариф неизвестен: "+totals.unknown);
        if(!busy && quotaProblem!=null)notes.Add(quotaProblem);
        if(notes.Count>0)box.Children.Add(Space(Txt(String.Join("\n",notes),12.5,art.tone,400,true),2,3,0,3));
        string primary=state.Current==null?null:state.Current.DisplayPlan;
        foreach(var entry in totals.plans.OrderByDescending(x=>x.Key==primary).ThenByDescending(x=>x.Value.profiles)){
            var g=entry.Value;
            bool both=g.five.count>0 && g.week.count>0;
            var bars=both?Columns(-1,22,-1):Columns(-1);
            if(g.five.count>0)Put(bars,TotalBar("5 часов",g.five,g.total));
            if(g.week.count>0)Put(bars,TotalBar("Неделя",g.week,g.total),both?2:0);
            var title=Columns(-1,0);
            Put(title,Line(Txt(entry.Key,16,null,600),
                Space(new Border{Background=art.active,CornerRadius=new CornerRadius(8),Padding=new Thickness(8,3,8,3),
                    Child=Txt(g.profiles==g.total?ProfileCount(g.total):"Учтено "+g.profiles+" из "+g.total,12.5,art.accent,600)},9)));
            var group=Stack(title);
            if(g.profiles==0)group.Children.Add(Space(Txt("Нет свежих замеров",12.5,art.tone),0,8));
            if(g.five.count+g.week.count>0)group.Children.Add(Space(bars,0,8));
            if(g.month.count>0)group.Children.Add(Space(TotalBar("Месяц",g.month,g.total),0,8));
            var card=Glass(group,16,13);
            card.BorderBrush=art.B(art.edge);
            box.Children.Add(Space(card,0,8));
        }
        if(totals.included>0)box.Children.Add(Space(Txt("Процент — средний остаток по тарифу\nПод шкалой — время до ближайшего сброса",12,art.tone,400,true),3,8));
        return box;
    }
}
}
