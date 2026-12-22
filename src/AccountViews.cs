using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;

namespace HarnessPanel {
partial class Pulse {
    const int Pitch=116;
    internal ScrollViewer accountScroll;
    internal int columnCount;
    Guid anchor,focusedSlot;
    double rowOffset;
    TextBlock listNote;
    DateTime listDate=DateTime.Today;
    readonly Dictionary<Guid,Button> cards=new Dictionary<Guid,Button>();
    readonly Dictionary<Guid,TextBlock> badges=new Dictionary<Guid,TextBlock>();
    readonly Dictionary<Guid,Border> tags=new Dictionary<Guid,Border>();
    readonly Dictionary<Guid,FrameworkElement> bins=new Dictionary<Guid,FrameworkElement>();

    void RememberList(){
        if(accountScroll==null || columnCount==0 || accountScroll.ScrollableHeight<=0 && !accountScroll.IsArrangeValid)return;
        double offset=accountScroll.VerticalOffset;
        int i=(int)Math.Floor(offset/Pitch)*columnCount;
        var list=state.profiles.slots;
        if(i<list.Length){anchor=list[i].id;rowOffset=offset%Pitch;}
        foreach(var p in cards)if(p.Value.IsKeyboardFocused)focusedSlot=p.Key;
    }
    void RestoreList(){
        int index=Array.FindIndex(state.profiles.slots,x=>x.id==anchor);
        double offset=index>=0?Math.Max(0,index/columnCount*Pitch+rowOffset):0;
        if(focusedSlot!=Guid.Empty){
            int focused=Array.FindIndex(state.profiles.slots,x=>x.id==focusedSlot);
            if(focused>=0){
                double y=focused/columnCount*Pitch;
                if(y<offset)offset=y;
                else if(y+Pitch-7>offset+accountScroll.ViewportHeight)offset=y+Pitch-7-accountScroll.ViewportHeight;
            }
        }
        accountScroll.ScrollToVerticalOffset(offset);accountScroll.UpdateLayout();UpdateRange();
    }
    void UpdateRange(){
        if(accountScroll==null || !controls.ContainsKey("more"))return;
        int n=state.profiles.slots.Length;
        double offset=accountScroll.VerticalOffset,view=accountScroll.ViewportHeight;
        bool more=accountScroll.ScrollableHeight>2,bottom=accountScroll.ScrollableHeight-offset<2;
        int to=Math.Min(n,(int)Math.Floor((offset+view+(Pitch+7)/2.0)/Pitch)*columnCount);
        var b=controls["more"];
        b.Visibility=more?Visibility.Visible:Visibility.Collapsed;
        SetText(b,bottom?"В начало ↑":"Еще "+Math.Max(1,n-to)+" ↓");
        Hint(b,bottom?"К первому аккаунту":"Показать следующие аккаунты");
        listNote.Text=state.manage?"Выбери профиль для удаления":
            state.notice??("Всего аккаунтов: "+n+(compact?"":"   Обновление раз в минуту"));
        listNote.Foreground=art.B(state.manage?Danger:art.tone);
        Hint(listNote,listNote.Text);
        if(controls.ContainsKey("support")){
            var support=controls["support"];
            var show=!state.manage && quotaProblem!=null && state.working==Operation.None;
            support.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(show){
                var text=(TextBlock)support.Content;
                text.Text=quotaProblem+"\nНаписать @Tylerye в Telegram";
            }
        }
    }
    void NextProfiles(){
        var s=accountScroll;
        if(s==null)return;
        s.ScrollToVerticalOffset(s.ScrollableHeight-s.VerticalOffset<2?0:s.VerticalOffset+Math.Max(Pitch,Math.Floor((s.ViewportHeight+7)/Pitch)*Pitch));
    }
    FrameworkElement UsageLine(string title,int? n,DateTime? reset){
        var grid=Columns(36,-1,43,compact?83:96);
        grid.Height=23;
        Put(grid,Txt(title,12,art.tone,500));Put(grid,art.Meter(n/100.0),1);
        var percent=Put(grid,Txt(n.HasValue?n+"%":"—",12,null,600),2);percent.TextAlignment=TextAlignment.Right;
        string when=reset.HasValue?Art.ResetLabel(reset,DateTime.Now,true):"—";
        var label=Put(grid,Txt(when,11.5,art.tone),3);label.TextAlignment=TextAlignment.Right;OnlyWhenCut(label,label,when);
        return grid;
    }
    string Danger {get{return art.light?"A91936":"FFBEC6";}}
    UIElement CardContent(Slot item){
        var head=Columns(-1,0);
        var title=Put(head,Txt(item.email??"Нет адреса",14,null,600));
        var badge=Txt("",11.5,art.tone,500);badges[item.id]=badge;
        var bin=Space(art.Icon("trash",13,Danger),0,0,4);bins[item.id]=bin;
        var tag=Put(head,Space(new Border{CornerRadius=new CornerRadius(9),Child=Line(bin,badge),Height=21},5),1);
        tags[item.id]=tag;
        var bottom=Columns(-1,0);
        string caption=item.plan??"Тариф неизвестен";
        if(item.conflict)caption=item.Badge;
        else if(item.subscription!=null)caption=(item.plan??"Подписка")+" до "+item.subscription;
        if(item.invalid)caption=item.removable?"Переподключи профиль":"Проверь файл входа";
        var tariff=Put(bottom,Txt(caption,11.5,art.tone));
        Hint(tariff,"По данным последнего входа  "+caption);
        Put(bottom,Txt("Сбросов: "+(item.credits.HasValue?item.credits.ToString():"—"),11.5,art.tone),1);
        return Space(Stack(Space(head,0,0,0,3),item.plan=="Pro" && !item.five.HasValue && item.week.HasValue ? (FrameworkElement)Space(Txt("Только недельный лимит",11.5,art.dim),0,4,0,4) : UsageLine("5 ч",item.five,item.fiveReset),UsageLine("7 д",item.week,item.weekReset),
            Space(bottom,0,3)),13,0,13);
    }
    void UpdateActions(){
        if(accountScroll==null)return;
        bool allowed=state.working==Operation.None && state.identity.Connected;
        controls["manage"].IsEnabled=allowed;
        bool full=state.profiles.slots.Length>=Profiles.Capacity;
        controls["sync"].IsEnabled=allowed && !state.manage;
        controls["add"].IsEnabled=allowed && !state.manage && !full;
        Hint(controls["add"],full?"Достигнут лимит в 100 профилей. Сначала освободи место":"Добавить профиль");
        controls["add"].Opacity=controls["sync"].Opacity=state.manage?.52:1;
        var manage=controls["manage"];
        SetText(manage,state.manage?"Готово":"Удаление");
        manage.Background=state.manage?art.B(art.light?"FFDBE1":"732333"):art.glass;
        manage.BorderBrush=state.manage?art.B(art.light?"BA334E":"FF879A"):art.outline;
        var icon=((StackPanel)manage.Content).Children[0] as FrameworkElement;
        if(icon!=null && (icon.Tag as string)!=(state.manage?"check":"trash")){
            var group=(StackPanel)manage.Content;
            group.Children.RemoveAt(0);
            string glyph=state.manage?"check":"trash";
            var mark=Space(art.Icon(glyph,17,state.manage?Danger:art.tone),0,0,7);mark.Tag=glyph;
            group.Children.Insert(0,mark);
        }
        SetText(controls["sync"],state.working==Operation.Refresh?"Обновляю":"Обновить");
        foreach(var slot in state.profiles.slots){
            Button b;if(!cards.TryGetValue(slot.id,out b))continue;
            b.IsEnabled=allowed&&!slot.active && (!slot.invalid || state.manage && slot.removable) && Profiles.DistinctWorkspace(state.profiles.slots,slot);
            bool deleting=state.manage && !slot.active && b.IsEnabled;
            b.Background=slot.active?art.active:art.glass;
            b.Opacity=state.manage && slot.active?.62:1;
            b.BorderBrush=deleting?art.B(art.light?"9FC43752":"8AFF8C9C"):art.outline;
            var tag=tags[slot.id];
            tag.Background=deleting?art.B(art.light?"FFE1E7":"992F0414"):slot.active?art.B(art.light?"B5FFFFFF":"29FFFFFF"):Brushes.Transparent;
            tag.Padding=new Thickness(deleting || slot.active?7:0,0,deleting || slot.active?7:0,0);
            bins[slot.id].Visibility=deleting?Visibility.Visible:Visibility.Collapsed;
            string label=slot.active?"Текущий":deleting?"Удалить":slot.invalid?"Проверь вход":(slot.stale?"≈ ":"")+slot.age;
            badges[slot.id].Text=label;
            badges[slot.id].Foreground=art.B(deleting?Danger:slot.active?art.ink:art.tone);
            string info=slot.Label+"  "+label+(slot.stale?"  Сохраненный замер":"");
            Hint(b,info);AutomationProperties.SetName(b,info);
        }
        UpdateRange();
    }
    void ToggleManage(){
        if(state.working!=Operation.None)return;
        state.manage=!state.manage;state.forwardManage=false;state.notice=null;
        UpdateActions();
    }
    void Pick(Guid id){
        var slot=state.profiles.slots.FirstOrDefault(x=>x.id==id);
        if(!state.Choose(slot)){state.notice="Проверь текущий вход и адрес профиля";UpdateRange();return;}
        focusedSlot=id;Draw("cancel");
    }
    FrameworkElement AccountList(){
        cards.Clear();badges.Clear();
        columnCount=panelWidth>570 && state.profiles.slots.Length>=4?2:1;
        var add=ActionButton("add","Добавить",()=>{
            if(state.Current==null || state.working!=Operation.None || state.profiles.slots.Length>=Profiles.Capacity)return;
            copyLogin=false;
            state.fromHome=false;state.suggestedReset=null;state.source=state.Current.id;state.target=null;state.pending=Operation.Add;state.page=Screen.Confirm;state.notice=null;Draw("cancel");
        },"plus");
        var manage=ActionButton("manage","Удаление",ToggleManage,"trash");
        var list=columnCount==1?Columns(-1):Columns(-1,7,-1);
        int n=state.profiles.slots.Length;
        for(int i=0;i<n;i++){
            Slot item=state.profiles.slots[i];
            int index=i/columnCount;
            if(i%columnCount==0)list.RowDefinitions.Add(new RowDefinition{Height=new GridLength(Pitch)});
            var card=Btn("slot:"+item.id,item.email??"Профиль",CardContent(item),()=>Pick(item.id),Pitch-7,17);
            card.VerticalAlignment=VerticalAlignment.Top;cards[item.id]=card;
            Put(list,card,(i%columnCount)*2,index);
        }
        accountScroll=Scroller();accountScroll.Content=list;accountScroll.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        accountScroll.Height=Math.Max(109,Math.Min(Math.Min(3,(n+columnCount-1)/columnCount)*Pitch,heightLimit-(compact?225:188)));
        accountScroll.ScrollChanged+=(o,e)=>{if(o==accountScroll){focusedSlot=Guid.Empty;UpdateRange();}};
        accountScroll.PreviewMouseWheel+=(o,e)=>{
            if(accountScroll.ScrollableHeight<=0)return;
            accountScroll.ScrollToVerticalOffset(accountScroll.VerticalOffset-Math.Sign(e.Delta)*Pitch);e.Handled=true;
        };
        var footer=Columns(0,-1,0);
        var more=Put(footer,ActionButton("more","Еще",NextProfiles,null,false,35));more.Padding=new Thickness(9,0,9,0);
        listNote=Txt("",12,art.tone,400,true);listNote.TextAlignment=TextAlignment.Left;listNote.MaxHeight=38;
        var sync=Put(footer,ActionButton("sync","Обновить",()=>Begin(Operation.Refresh),"refresh",false,35),2);
        sync.Padding=new Thickness(12,0,12,0);
        if(compact)foot.Child=Space(Stack(footer,Space(listNote,2,5,0,0)),0,5);
        else {Put(footer,Space(listNote,9,0,5),1);foot.Child=Space(footer,0,6);}
        var support=Support();support.Height=double.NaN;
        var details=(TextBlock)support.Content;details.TextWrapping=TextWrapping.Wrap;details.TextAlignment=TextAlignment.Center;
        var content=foot.Child;foot.Child=null;
        foot.Child=Stack(content, support);
        UpdateActions();
        return Stack(Space(Pair(add,manage),0,0,0,12),accountScroll);
    }
    void RefreshCards(Profiles next){
        if(!state.profiles.slots.Select(s=>s.id).SequenceEqual(next.slots.Select(s=>s.id))){
            RememberList();
            if(anchor!=Guid.Empty && !next.slots.Any(s=>s.id==anchor)){
                int old=Array.FindIndex(state.profiles.slots,x=>x.id==anchor);
                anchor=next.slots.Length>0?next.slots[Math.Max(0,Math.Min(old,next.slots.Length-1))].id:Guid.Empty;
            }
            accountScroll=null;state.profiles=next;Draw();return;
        }
        var previous=state.profiles;state.profiles=next;
        foreach(var slot in next.slots){
            var old=previous.slots.First(x=>x.id==slot.id);
            if(slot.workspace!=old.workspace || slot.removable!=old.removable || slot.invalid!=old.invalid || slot.conflict!=old.conflict || slot.plan!=old.plan || slot.email!=old.email || slot.five!=old.five || slot.week!=old.week || slot.subscription!=old.subscription ||
               slot.fiveReset!=old.fiveReset || slot.weekReset!=old.weekReset || slot.credits!=old.credits ||
               DateTime.Today!=listDate)
                cards[slot.id].Content=CardContent(slot);
        }
        listDate=DateTime.Today;
        UpdateActions();
    }
    FrameworkElement Dialog(){
        bool failure=state.page==Screen.Error,add=state.pending==Operation.Add,remove=state.pending==Operation.Remove;
        var old=state.profiles.slots.FirstOrDefault(x=>x.id==state.source);
        string address=state.target==null?"":state.target.Label;
        string title=failure?(state.pending==Operation.Switch?"Не удалось сменить аккаунт":"Операция не завершена"):
            add?"Добавить аккаунт?":remove?"Удалить профиль?":"Сменить аккаунт?";
        if(state.Locked && !add){
            var busy=Stack(Space(Center(art.Logo(settings.marks[0],42)),0,16,0,14),
                Para(remove?"Удаляю профиль":"Меняю аккаунт",compact?19:21,null,600),
                Space(Para(address,14,art.tone),0,5,0,12));
            return Space(Glass(busy,18,8),6,4,6,4);
        }
        var body=Stack(Space(Para(title,compact?20:22,null,600),0,14,0,12));
        if(failure){
            body.Children.Add(Para(state.error,14,art.tone));
            body.Children.Add(Support());
            if(!String.IsNullOrEmpty(address))body.Children.Add(Space(Para(address,15,null,600),0,7));
            if(state.identity.Connected && state.Current!=null)
                body.Children.Add(Space(Glass(Stack(Para(state.identity.active==state.source?"Текущий аккаунт не изменился":"Текущий аккаунт",12,art.tone),
                    Para(state.Current.email,15,null,600)),16,11),0,14));
        }else if(add){
            body.Children.Add(Para(demo && !snapshotMode?"Добавится демопрофиль\nБраузер не откроется":
                "Для другого профиля браузера скопируй ссылку и открой ее на этом ПК\nНикому ее не отправляй",14,art.tone));
        }else{
            bool sameAddress=!remove && old!=null && state.target!=null &&
                String.Equals(old.email,state.target.email,StringComparison.OrdinalIgnoreCase);
            if(sameAddress){
                body.Children.Add(Space(Para(old.email,13,art.tone),0,0,0,12));
                var pair=Columns(-1,25,-1);
                Put(pair,Stack(Para("Сейчас",11.5,art.tone),Space(Para(old.Badge,13,null,600),0,4)));
                Put(pair,Center(art.Icon("right",16)),1);
                Put(pair,Stack(Para("После смены",11.5,art.tone),Space(Para(state.target.Badge,13,art.accent,600),0,4)),2);
                body.Children.Add(Glass(pair,16,13));
            }else if(!remove){
                body.Children.Add(Para(old==null?"":old.Label,15,art.tone));
                var down=art.Icon("right",19);down.RenderTransformOrigin=new Point(.5,.5);down.RenderTransform=new RotateTransform(90);
                body.Children.Add(Space(Center(down),0,5,0,5));
            }
            if(!sameAddress)body.Children.Add(Para(address,16,null,600));
            string message=remove?(demo?"Профиль исчезнет из демосписка":"Сохраненный вход удалится с этого компьютера"+
                (DeskPaths.Legacy?"\nПрофиль общий со Switcher":"")):demo && !snapshotMode?"В демо твой вход в Codex останется прежним":"Сначала сохрани работу\nCodex перезапустится и прервет задачи";
            body.Children.Add(Space(Para(message,14,art.tone),4,12,4,0));
        }
        Button cancel=ActionButton("cancel",failure?(state.identity.Connected?(state.fromHome?"На главную":"К списку"):"Проверить вход"):"Отмена",()=>History(false));
        if(failure){
            body.Children.Add(Space(state.CanRetry()?(FrameworkElement)Pair(cancel,ActionButton("retry","Повторить",()=>{
                if(!state.CanRetry())return;
                state.page=Screen.Confirm;state.notice=null;Draw("cancel");
            },null,true)):cancel,0,20));
        }else{
            Button confirm=ActionButton("confirm",add?"Открыть браузер":remove?"Удалить":"Сменить",()=>{copyLogin=false;
                if(state.suggestedReset.HasValue && state.pending==Operation.Switch){
                    var current=state.Current;
                    if(!demo){
                        var fresh=Profiles.Get(true);
                        var live=fresh.slots.SingleOrDefault(x=>x.active);
                        if(current==null || live==null || live.id!=current.id || live.workspace!=current.workspace ||
                           Profiles.Stamp()!=lastStamp){
                            History(false);Stage("Профили изменились. Проверь вход");return;
                        }
                        state.profiles=fresh;
                        state.data.UseActiveQuota(fresh,DateTime.UtcNow);
                    }
                    var suggestion=QuotaAdvice.Find(state,settings,DateTime.UtcNow,true);
                    if(suggestion==null || suggestion.profile.id!=state.target.id || suggestion.reset!=state.suggestedReset ||
                       suggestion.profile.workspace!=state.target.workspace || suggestion.profile.email!=state.target.email){
                        History(false);Stage("Подсказка устарела. Обнови лимиты");return;
                    }
                }
                Begin(state.pending);
            },null,true);
            // A double click on a card must never accept the dialog appearing under it.
            confirm.PreviewMouseLeftButtonDown+=(o,e)=>{if(e.ClickCount>1)e.Handled=true;};
            confirm.PreviewKeyDown+=(o,e)=>{if(e.IsRepeat)e.Handled=true;};
            confirm.IsEnabled=state.working==Operation.None;
            cancel.IsEnabled=confirm.IsEnabled || add;
            if(add){
                var copy=ActionButton("copyLogin","Скопировать ссылку входа",()=>{copyLogin=true;Begin(Operation.Add);});
                copy.PreviewMouseLeftButtonDown+=(o,e)=>{if(e.ClickCount>1)e.Handled=true;};
                copy.IsEnabled=confirm.IsEnabled;
                body.Children.Add(Space(Stack(confirm,Space(copy,0,8,0,8),cancel),0,16));
            }else body.Children.Add(Space(Pair(cancel,confirm),0,20));
        }
        return Space(body,6,0,6,6);
    }
}
}
