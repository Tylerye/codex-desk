using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HarnessPanel {
partial class Pulse {
    internal void FixtureRefresh(Profiles profiles,Guid focus){
        if(!snapshotMode || !demo)throw new InvalidOperationException();
        focusedSlot=focus;RefreshCards(profiles);
    }
    internal bool InAccountView(Guid id){
        var row=cards[id];
        double y=row.TranslatePoint(new Point(),accountScroll).Y;
        return y>=-1 && y+row.ActualHeight<=accountScroll.ViewportHeight+1;
    }
    internal void FixtureConfirm(Profiles visible){
        if(!snapshotMode || !demo)throw new InvalidOperationException();
        var id=visible.slots.Single(s=>s.active).id;
        CommitSelection(id,visible,new Identity{active=id},DateTime.UtcNow);
        Draw();
    }
    internal Guid FirstVisibleOrder {get{return layout.cells[0].slot.id;}}
    internal void CancelSortFixture(){DismissPicker(true);}
    internal int TimerMinutes {get{return (int)sync.Interval.TotalMinutes;}}
}
static partial class Tests {
    static void PendingPoll(int count){
        var stable=Program.ExampleProfiles(count);
        var previous=Guid.NewGuid();var next=Guid.NewGuid();
        foreach(var s in stable.slots){
            s.plan="Plus";s.poll=previous;s.measured=now;
            s.five=60;s.week=40;s.fiveReset=now.AddSeconds(20);s.weekReset=now.AddDays(1);
        }
        var registry=new RegistryView{activeAccountID=stable.slots[0].id,
            accounts=stable.slots.Select(s=>new ProfileKey{id=s.id,email=s.email}).ToArray()};
        var cache=new UsageView{entries=stable.slots.Select((s,i)=>new Entry{
            profileID=s.id,pollID=(i==count-1?previous:next).ToString(),fetchedAt=now.ToString("o"),
            usage=new LocalUsage{remainingPercent=90,resetsAt=now.AddHours(2).ToString("o")}
        }).ToArray()};
        var during=Profiles.Map(registry,null,now).ForDisplay(stable,now.AddSeconds(10));
        Check(during.slots.All(s=>!s.pollFailed && s.poll==previous && s.week==40) &&
            QuotaTotals.Compute(during.slots,now.AddSeconds(10)).included==count,"slow poll keeps coherent totals "+count);
        var expired=Profiles.Map(registry,null,now).ForDisplay(stable,now.AddMinutes(6));
        Check(expired.slots.All(s=>!s.five.HasValue) && QuotaTotals.Compute(expired.slots,now.AddMinutes(6)).included==0 &&
            stable.slots[0].five==60,"pending poll still expires without changing source "+count);
        var partial=Profiles.Map(registry,cache,now);
        foreach(var s in partial.slots){s.plan="Plus";Profiles.CheckPoll(s,next);}
        Check(partial.slots.Count(s=>s.pollFailed)==1 && QuotaTotals.Compute(partial.slots,now).included==count-1,
            "one real refusal after poll "+count);
        cache.entries.Last().pollID=next.ToString();
        var complete=Profiles.Map(registry,cache,now);
        foreach(var s in complete.slots){s.plan="Plus";Profiles.CheckPoll(s,next);}
        Check(complete.slots.All(s=>!s.pollFailed && s.week==90) && QuotaTotals.Compute(complete.slots,now).included==count,
            "completed poll replaces all quotas "+count);
        foreach(var key in registry.accounts)key.accountID="space"+key.id;
        var original=Profiles.Map(registry,cache,now);
        foreach(var slot in original.slots)slot.plan="Plus";
        original.slots[0].week=3;original.slots[1].week=87;
        registry.activeAccountID=registry.accounts[1].id;
        var verified=Profiles.Map(registry,null,now).ForDisplay(original,now);
        foreach(int seconds in new[]{0,5,10}){
            var at=now.AddSeconds(seconds);
            var visible=Profiles.Map(registry,null,at).ForDisplay(verified,at);
            Check(visible.slots.Single(s=>s.active).week==87 && visible.slots[0].week==3 &&
                visible.slots.All(s=>!s.pollFailed) && QuotaTotals.Compute(visible.slots,at).included==count,
                "verified readings stay with each workspace "+count+" at "+seconds);
        }
        Check(original.slots[0].active && !original.slots[1].active,"immutable baseline "+count);
        registry.accounts[1].accountID="new-space";
        var pending=Profiles.Map(registry,null,now).ForDisplay(original,now);
        Check(pending.slots[1].waiting && pending.slots[1].week==null && !pending.slots[1].pollFailed &&
            QuotaTotals.Compute(pending.slots,now).included==count-1,"new workspace waits "+count);
        registry.accounts[0].accountID="other";
        var changed=Profiles.Map(registry,null,now).ForDisplay(stable,now);
        Check(!changed.slots[0].measured.HasValue && changed.slots[0].ticket==null,"workspace change drops previous quota "+count);
    }
    static void AccountProjection(){
        PendingPoll(3);PendingPoll(24);PendingPoll(100);
        foreach(int count in new[]{2,3,6,7,24,100}){
            var sample=Program.ExampleProfiles(count);
            foreach(int order in new[]{0,1,2,3})foreach(bool grouped in new[]{false,true}){
                var config=new DeskSettings{accountGrid=true,accountOrder=order,groupPlans=grouped};
                var wide=new AccountLayout(sample.slots,config,true,now,default(DateTime));
                var narrow=new AccountLayout(sample.slots,config,false,now,default(DateTime));
                var visual=wide.cells.GroupBy(c=>grouped?c.slot.DisplayPlan:null)
                    .SelectMany(g=>g.OrderBy(c=>c.column).ThenBy(c=>c.row));
                Check(visual.Select(c=>c.slot.id).SequenceEqual(narrow.cells.Select(c=>c.slot.id)) &&
                    wide.cells.Select(c=>c.row*2+c.column).Distinct().Count()==count,"column-first order "+count+" "+order);
            }
        }
        var free=Program.ExampleProfiles(6).slots[5];
        free.measured=now;free.monthReset=now.AddDays(20);free.month=3;free.active=true;
        var monthly=QuotaTotals.Compute(new[]{free},now).plans["Free"];
        Check(monthly.month.sum==3 && monthly.week.count==0 && monthly.five.count==0 && free.SingleWindow,"free monthly only");
        Check(Pulse.LowLimit(free,free.id,new DeskSettings{notifyLimit=true},now,DateTime.MinValue).Contains("месяц"),"monthly alert");
        var model=Profiles.Map(new RegistryView{activeAccountID=free.id,accounts=new[]{new ProfileKey{id=free.id}}},
            new UsageView{entries=new[]{new Entry{profileID=free.id,fetchedAt=now.ToString("o"),usage=new LocalUsage{
                monthRemainingPercent=64,monthResetsAt=now.AddDays(20).ToString("o"),monthDays=30}}}},now);
        var snapshot=new Snapshot();snapshot.UseActiveQuota(model,now);
        Check(model.slots[0].week==null && snapshot.quota.month==64 && snapshot.quota.week==null,"monthly cache has own period");
        model.slots[0].plan="Go";
        Check(model.slots[0].Monthly,"explicit duration regardless of plan");
        foreach(string planName in new[]{"Free","Plus","Pro","Go"}){
            var mixed=new Slot{plan=planName,week=37,month=77,monthDays=30,
                weekReset=now.AddDays(4),monthReset=now.AddDays(23),measured=now,id=Guid.NewGuid()};
            mixed.ApplyPeriod();
            var periods=QuotaTotals.Compute(new[]{mixed},now).plans[planName];
            Check(planName=="Free"?periods.month.sum==77 && periods.week.count==0:
                periods.week.sum==37 && periods.month.count==0,"independent mixed periods "+planName);
        }
        Check(!DeskPaths.HasPeriod("Free",true,true,false) && !DeskPaths.HasPeriod("Pro",true,false,true) &&
            DeskPaths.HasPeriod("Plus",true,false,false) && DeskPaths.HasPeriod("Free",false,true,true),
            "bridge and display period rules");
        var prefs=new DeskSettings{accountGrid=true,accountOrder=1};
        var slots=Program.ExampleProfiles(6).slots;
        var ids=slots.Select(s=>s.id).ToArray();
        foreach(var s in slots){
            s.measured=now;s.weekReset=now.AddDays(2);
            if(s.five.HasValue)s.fiveReset=now.AddHours(1);
        }
        slots[0].five=98;slots[0].week=3;
        slots[1].five=95;slots[1].week=96;slots[1].pollFailed=true;
        slots[2].week=46;slots[2].five=46;
        slots[3].week=77;
        slots[4].week=100;slots[4].measured=now.AddMinutes(-6);
        slots[5].plan="Plus";slots[5].monthDays=0;slots[5].month=null;slots[5].monthReset=null;
        slots[5].week=46;slots[5].five=46;slots[5].fiveReset=now.AddSeconds(10);
        Func<AccountLayout> make=()=>new AccountLayout(slots,prefs,true,now,DateTime.MinValue);
        Check(make().cells.Select(c=>c.slot).SequenceEqual(new[]{slots[3],slots[2],slots[5],slots[0],slots[1],slots[4]}),"reserve, weekly Pro, stable ties, failed and stale last");
        prefs.accountOrder=2;
        Check(make().cells.First().slot==slots[5],"earliest live reset");
        slots[5].fiveReset=now;slots[3].weekReset=now.AddSeconds(1);
        Check(make().cells.First().slot==slots[3],"past excluded, weekly reset");
        prefs.accountOrder=3;
        Check(make().cells.First().slot.email=="base@example.com","alphabetical address");
        slots[2].plan="Team";slots[3].plan="Business";slots[4].plan=null;
        prefs.groupPlans=true;
        var layout=make();
        Check(layout.cells.First().heading=="Plus" && layout.cells.Last().heading=="Тариф неизвестен","active plan first, unknown last");
        Check(layout.cells.Single(c=>c.heading=="Business").size==2 && layout.cells.Where(c=>c.heading!=null).All(c=>c.column==0),"merged plan starts row");
        Check(layout.cells.Last().stride==AccountLayout.LineHeight && layout.cells[0].stride==116,"single group spans grid compactly");
        Check(ids.SequenceEqual(slots.Select(s=>s.id)) && slots[0].active,"source order unchanged");
        prefs.pollMinutes=90;prefs.accountOrder=-1;
        Check(prefs.Minutes==1 && prefs.Order==0,"invalid preferences use defaults");
        Check(Art.Until(null,now)=="Нет данных" && Art.Until(now,now)=="Ждем обновления" &&
            Art.Until(now.AddSeconds(1),now)=="Через 1 мин" && Art.Until(now.AddMinutes(61),now,true)=="1 ч 1 мин" &&
            Art.Until(now.AddHours(27).ToLocalTime(),now)=="Через 1 д 3 ч","reset boundaries, local and UTC");
        var pair=Program.ExampleProfiles(2).slots;
        foreach(var item in pair){item.measured=now;item.fiveReset=now.AddHours(2);item.weekReset=now.AddDays(1);item.five=72;}
        pair[1].weekReset=now;
        var plan=QuotaTotals.Compute(pair,now).plans["Plus"];
        Check(Pulse.Allowance(plan.five)=="1,44 из 2 (72%)" && plan.week.count==1 && plan.total==2,"independent coverage and percentage");
        pair[0].stale=pair[1].stale=true;
        plan=QuotaTotals.Compute(pair,now).plans["Plus"];
        Check(plan.total==2 && plan.profiles==0 && plan.five.count==0 && Pulse.Allowance(plan.five)=="Нет замеров","empty plan never counted as zero quota");
    }
    static void PendingSession(Pulse w,Operation op,bool known){
        w.Scenario("done");var s=w.state;
        var before=Program.ExampleProfiles(3);
        foreach(var slot in before.slots)slot.workspace=slot.id.ToString();
        before.slots[0].week=1;before.slots[1].week=83;
        s.profiles=before;s.data.quota=new Row{week=1,time=DateTime.UtcNow};
        s.working=op;
        Check(s.Locked && !s.QuotasPending,"unconfirmed profile locked "+op);
        var live=Program.ExampleProfiles(3);
        foreach(var slot in live.slots)slot.workspace=slot.id.ToString();
        live.slots[0].active=false;live.slots[1].active=true;
        if(!known)live.slots[1].workspace="fresh";
        w.FixtureConfirm(live.ForDisplay(before,DateTime.UtcNow));
        var epoch=s.epoch;
        Check(s.QuotasPending && !s.Locked && s.data.rows.Count==0 &&
            (known?s.data.quota!=null && s.data.quota.week==83:s.data.quota==null),"no old counters "+op);
        w.Navigate(true);
        Check(!w.HasText("Сбой обновления") && (known || w.HasText("Ждем замер")),"early list "+op);
        w.Navigate(false);w.Click("limits:1");
        Check(w.HasText("Обновляю лимиты") && !w.Control("refreshTotals").IsEnabled &&
            w.HasText(known?"Учтено профилей: 3 из 3":"Учтено профилей: 2 из 3"),"pending totals "+op);
        s.FinishOperation();
        Check(!s.QuotasPending && s.epoch!=epoch,"reject late pending read "+op);
    }
    static async Task AccountScreens(Pulse w){
        PendingSession(w,Operation.Switch,true);
        PendingSession(w,Operation.Connect,true);
        PendingSession(w,Operation.Connect,false);
        var s=w.state;
        w.previewWidth=714;w.previewHeight=590;w.Scenario("one");w.Draw();
        Check(w.columnCount==1 && !w.HasButton("view:1") && !w.Control("slot:"+s.Current.id).IsEnabled,"single account");
        w.Scenario("tour");w.Navigate(true);w.Click("plans");
        var single="slot:"+s.profiles.slots[1].id;
        Check(w.Bounds(single).Width>w.Bounds("slot:"+s.Current.id).Width*2 && w.Bounds(single).Height<80,"singleton plan spans the row");
        Check(Math.Abs(w.accountScroll.ViewportHeight-368)<1,"no partial next group on open");
        w.Click("more");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.Control("current").Visibility==Visibility.Visible,"jump to active offered");
        w.Click("current");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.InAccountView(s.Current.id),"active reachable");
        w.Click("plans");w.settings.suggestProfile=false;
        w.Scenario("many");w.Draw();w.Click("view:0");w.Click("plans");w.Click("sort");w.Click("pick:sort1");
        Check(s.profiles.slots.Length==24 && w.columnCount==1 && w.settings.groupPlans && w.settings.Order==1,"grouped list");
        var current=s.Current;
        var other=s.profiles.slots[8];
        Check(w.Bounds("slot:"+other.id).Top<w.Bounds("slot:"+current.id).Top,"reserve controls visible order");
        Check(AutomationProperties.GetHelpText(w.Control("slot:"+other.id)).Contains(Art.ExactReset(other.fiveReset)),"precise local date");
        w.accountScroll.ScrollToEnd();await Dispatcher.Yield(DispatcherPriority.Background);
        var bottom=s.profiles.slots[23].id;
        Check(w.InAccountView(bottom),"bottom of grouped list");
        w.Click("view:1");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.columnCount==2 && w.accountScroll.VerticalOffset>0 && s.Current==current,"view preserves scroll and current");
        w.previewWidth=320;w.Draw();
        Check(w.columnCount==1 && w.settings.accountGrid==true && w.HiddenHeight<2,"narrow fallback remembers choice");
        w.previewWidth=714;w.Draw();
        Check(w.columnCount==2,"grid restored");
        var fresh=Program.ExampleProfiles(24);
        fresh.slots[1].measured=DateTime.UtcNow.AddMinutes(-7);
        fresh.slots[8].five=0;
        w.FixtureRefresh(fresh,other.id);await Dispatcher.Yield(DispatcherPriority.Background);
        Check(AutomationProperties.GetName(w.Control("slot:"+fresh.slots[1].id)).Contains("Сохраненный замер"),"excluded cache marked on card");
        Check(w.InAccountView(other.id) && !w.Control("slot:"+current.id).IsEnabled,"focused ID follows new rank");
        w.Click("slot:"+other.id);
        Check(s.pending==Operation.Switch && s.target==fresh.slots[8],"sorted confirmation uses ID");
        w.Click("cancel");await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.InAccountView(other.id),"cancel to same card");
        w.Click("manage");w.Click("slot:"+other.id);
        Check(s.pending==Operation.Remove && s.target==fresh.slots[8],"sorted delete targets ID");
        w.Click("cancel");w.Click("manage");w.Click("sync");await w.current;
        Check(s.working==Operation.None && s.Current.id==current.id && w.Control("sync").IsEnabled,"manual refresh");
        w.settings.groupPlans=false;w.settings.accountOrder=1;
        foreach(int choice in new[]{-1,1,2}){
            w.Scenario("many");w.Draw();w.Click("sort");
            var option=w.Control("pick:sort1");
            var before=w.FirstVisibleOrder;
            var changed=Program.ExampleProfiles(24);
            changed.slots[4].week=changed.slots[4].five=100;
            w.FixtureRefresh(changed,Guid.Empty);
            var latest=Program.ExampleProfiles(24);
            latest.slots[7].week=latest.slots[7].five=100;
            w.FixtureRefresh(latest,Guid.Empty);
            Check(w.HasButton("pick:sort1") && w.Control("pick:sort1")==option && w.FirstVisibleOrder==before,
                "updates keep the same open sort menu "+choice);
            if(choice<0)w.CancelSortFixture();else w.Click("pick:sort"+choice);
            Check(!w.HasButton("pick:sort1") && w.FirstVisibleOrder==latest.slots[choice==2?0:7].id &&
                w.settings.Order==(choice==2?2:1),"latest pending order on dismiss or selection "+choice);
        }
        w.settings.groupPlans=true;
        w.Scenario("capacity");w.Draw();
        Check(s.profiles.slots.Length==100 && !w.Control("add").IsEnabled,"100 profiles");
        w.Click("sort");w.Click("pick:sort2");w.Click("view:0");
        w.accountScroll.ScrollToEnd();await Dispatcher.Yield(DispatcherPriority.Background);
        Check(w.InAccountView(s.profiles.slots[93].id),"100 profiles reach last group");
        w.Click("back");w.Click("settings");
        var expanded=w.settings.Expanded;
        if(!w.settings.IsOpen(SettingsSection.Startup))w.Click("section:Startup");
        foreach(int i in new[]{3,1,2,0}){
            w.Click("interval:"+i);
            Check(w.TimerMinutes==new[]{1,2,3,5}[i] && w.TimerMinutes==w.settings.Minutes,"interval applied "+i);
        }
        w.settings.Expanded=expanded;w.settings.groupPlans=false;w.settings.accountGrid=null;w.settings.accountOrder=0;
        w.previewWidth=w.previewHeight=0;w.Scenario("home");w.Draw();
    }
}
}
