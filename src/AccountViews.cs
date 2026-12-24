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
    AccountLayout layout;
    internal ScrollViewer accountScroll;
    internal int columnCount;
    Guid anchor,focusedSlot;
    double rowOffset;
    bool restoringList,sortLayoutPending;
    TextBlock listNote,pollNote;
    long listMinute;
    readonly Dictionary<Guid,Button> cards=new Dictionary<Guid,Button>();
    readonly Dictionary<Guid,TextBlock> badges=new Dictionary<Guid,TextBlock>();
    readonly Dictionary<Guid,Border> tags=new Dictionary<Guid,Border>();
    readonly Dictionary<Guid,FrameworkElement> bins=new Dictionary<Guid,FrameworkElement>();

    AccountLayout LayoutFor(Profiles profiles){
        return new AccountLayout(profiles.slots,settings,panelWidth>570,DateTime.UtcNow,state.refreshFloor);
    }
    void RememberList(){
        if(accountScroll==null || layout==null || !accountScroll.IsArrangeValid)return;
        double offset=accountScroll.VerticalOffset;
        var top=layout.cells.FirstOrDefault(x=>x.y+x.stride>offset);
        if(top!=null){anchor=top.slot.id;rowOffset=offset-top.y;}
        foreach(var p in cards)if(p.Value.IsKeyboardFocused)focusedSlot=p.Key;
    }
    void RestoreList(){
        AccountLayout.Cell top,focus;
        double offset=layout.positions.TryGetValue(anchor,out top)?Math.Max(0,top.y+Math.Min(rowOffset,top.stride-8)):0;
        if(layout.positions.TryGetValue(focusedSlot,out focus)){
            if(focus.y<offset)offset=focus.y;
            else if(focus.y+focus.stride-7>offset+accountScroll.ViewportHeight)
                offset=focus.y+focus.stride-7-accountScroll.ViewportHeight;
        }else focusedSlot=Guid.Empty;
        restoringList=true;
        try{accountScroll.ScrollToVerticalOffset(offset);accountScroll.UpdateLayout();UpdateRange();}
        finally{restoringList=false;}
    }
    void RestoreCardFocus(){
        Button target;
        if(!keyboardMode || snapshotMode || focusedSlot==Guid.Empty || !cards.TryGetValue(focusedSlot,out target) ||
            !target.IsEnabled || picker!=null || target.IsKeyboardFocused)return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{
            if(!closed && IsActive && target.IsEnabled && target.IsVisible && picker==null &&
               (Keyboard.FocusedElement==null || !IsKeyboardFocusWithin || Keyboard.FocusedElement==this))target.Focus();
        }));
    }
    void UpdateRange(){
        if(accountScroll==null || !controls.ContainsKey("more"))return;
        int n=state.profiles.slots.Length;
        double offset=accountScroll.VerticalOffset,view=accountScroll.ViewportHeight;
        bool more=accountScroll.ScrollableHeight>2,bottom=accountScroll.ScrollableHeight-offset<2;
        int to=layout.cells.Count(x=>x.y+(x.stride-7)/2.0<=offset+view);
        if(controls.ContainsKey("current")){
            AccountLayout.Cell cell;
            bool visible=layout.positions.TryGetValue(state.identity.active,out cell) &&
                (cell.y<offset-1 || cell.y+cell.stride-7>offset+view+1);
            var jump=controls["current"];
            jump.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            SetText(jump,cell!=null && cell.y<offset?"Текущий ↑":"Текущий ↓");
        }
        var b=controls["more"];
        b.Visibility=more?Visibility.Visible:Visibility.Collapsed;
        SetText(b,bottom?"В начало ↑":"Еще "+Math.Max(1,n-to)+" ↓");
        Hint(b,bottom?"К первому аккаунту":"Показать следующие аккаунты");
        listNote.Text=state.manage?"Выбери профиль для удаления":
            state.notice??("Всего аккаунтов: "+n+(compact?"":"   Интервал "+settings.Minutes+" мин"));
        listNote.Foreground=art.B(state.manage?Danger:art.tone);
        Hint(listNote,listNote.Text);
        if(controls.ContainsKey("support")){
            var support=controls["support"];
            var show=!state.manage && quotaProblem!=null && state.working==Operation.None;
            support.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            pollNote.Visibility=support.Visibility;
            pollNote.Text=show?quotaProblem:"";
        }
    }
    void NextProfiles(){
        var s=accountScroll;
        if(s==null)return;
        if(s.ScrollableHeight-s.VerticalOffset<2){s.ScrollToTop();return;}
        var next=layout.cells.OrderBy(x=>x.y).FirstOrDefault(x=>x.y>s.VerticalOffset+1 && x.y+x.stride-7>s.VerticalOffset+s.ViewportHeight+1);
        double top=next==null?s.ScrollableHeight:next.y-(next.heading==null?0:AccountLayout.Header);
        s.ScrollToVerticalOffset(top>s.VerticalOffset+1?top:s.VerticalOffset+s.ViewportHeight);
    }
    FrameworkElement UsageLine(string title,int? n,DateTime? reset){
        var grid=Columns(36,-1,43,compact?83:96);
        grid.Height=23;
        Put(grid,Txt(title,12,art.tone,500));Put(grid,art.Meter(n/100.0),1);
        var percent=Put(grid,Txt(n.HasValue?n+"%":"—",12,null,600),2);percent.TextAlignment=TextAlignment.Right;
        var label=Put(grid,ResetText(reset,11.5,true),3);label.TextAlignment=TextAlignment.Right;
        return grid;
    }
    string Danger {get{return art.light?"A91936":"FFBEC6";}}
    internal static string PollHint(Slot item){
        return "Нет свежего замера\n"+(item.pollProblem??"Нажми «Обновить», чтобы повторить");
    }
    static string PollLabel(Slot item){
        var reason=item.pollCode;
        if(reason=="reauth")return "Войди заново";
        if(reason=="login")return "Проверь вход";
        if(reason=="timeout")return "Нет ответа";
        if(reason=="network")return "Нет связи";
        if(reason=="cache")return "Ошибка кеша";
        if(reason=="period")return "Нет лимита";
        if(reason=="launch" || reason=="missing")return "Сбой запуска";
        return "Сбой обновления";
    }
    UIElement CardContent(Slot item){
        var head=Columns(-1,0);
        var title=Put(head,Txt(item.email??"Нет адреса",14,null,600));
        OnlyWhenCut(title,title,item.email??"Нет адреса");
        var badge=Txt("",11.5,art.tone,500);badges[item.id]=badge;
        var bin=Space(art.Icon("trash",13,Danger),0,0,4);bins[item.id]=bin;
        var tag=Put(head,Space(new Border{CornerRadius=new CornerRadius(9),Child=Line(bin,badge),Height=21},5),1);
        tags[item.id]=tag;
        var bottom=Columns(-1,0);
        string caption=item.DisplayPlan??"Тариф неизвестен";
        if(item.conflict)caption=item.Badge;
        else if(item.subscription!=null)caption=(item.DisplayPlan??"Подписка")+" до "+item.subscription;
        if(item.invalid)caption=item.removable?"Переподключи профиль":"Проверь файл входа";
        var tariff=Put(bottom,Txt(caption,11.5,art.tone));
        Hint(tariff,"По данным последнего входа  "+caption);
        bool failed=item.pollFailed && !item.invalid;
        var detail=Put(bottom,Txt(failed?PollLabel(item):item.waiting?"Ждем замер":"Сбросов: "+(item.credits.HasValue?item.credits.ToString():"—"),11.5,failed?Danger:art.tone),1);
        if(failed)Hint(detail,PollHint(item));
        FrameworkElement five=item.SingleWindow?
            (FrameworkElement)Space(Txt(item.Monthly?"Месячный лимит":"Недельный лимит",11.5,art.tone,500),0,4,0,4):UsageLine("5 ч",item.five,item.fiveReset);
        var week=UsageLine(item.Monthly?"Мес":"7 д",item.LongValue,item.LongReset);
        if(layout.positions[item.id].stride==AccountLayout.LineHeight){
            var row=Columns(-1,18,-1);
            Put(row,Stack(Space(head,0,0,0,5),bottom));
            Put(row,Stack(five,week),2);
            return Space(row,14,0,14);
        }
        return Space(Stack(Space(head,0,0,0,3),five,week,Space(bottom,0,3)),13,0,13);
    }
    void UpdateActions(){
        if(accountScroll==null || sortLayoutPending)return;
        bool allowed=state.working==Operation.None && state.identity.Connected;
        controls["manage"].IsEnabled=allowed;
        bool full=state.profiles.slots.Length>=Profiles.Capacity;
        controls["sync"].IsEnabled=allowed && !state.manage;
        controls["add"].IsEnabled=allowed && !state.manage && !full;
        Hint(controls["add"],full?"Уже есть 100 профилей\nСначала освободи место":"Добавить профиль");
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
        SetText(controls["sync"],state.QuotasPending?"Обновляю":"Обновить");
        var now=DateTime.UtcNow;
        foreach(var slot in state.profiles.slots){
            Button b;if(!cards.TryGetValue(slot.id,out b))continue;
            if(b.IsKeyboardFocused && !allowed)focusedSlot=slot.id;
            b.IsEnabled=allowed&&!slot.active && (state.manage || !slot.NeedsLogin) &&
                (!slot.invalid || state.manage && slot.removable) && Profiles.DistinctWorkspace(state.profiles.slots,slot);
            bool deleting=state.manage && !slot.active && b.IsEnabled;
            b.Background=slot.active?art.active:art.glass;
            b.Opacity=state.manage && slot.active?.62:1;
            b.BorderBrush=deleting?art.B(art.light?"9FC43752":"8AFF8C9C"):art.outline;
            var tag=tags[slot.id];
            tag.Background=deleting?art.B(art.light?"FFE1E7":"992F0414"):slot.active?art.B(art.light?"B5FFFFFF":"29FFFFFF"):Brushes.Transparent;
            tag.Padding=new Thickness(deleting || slot.active?7:0,0,deleting || slot.active?7:0,0);
            bins[slot.id].Visibility=deleting?Visibility.Visible:Visibility.Collapsed;
            bool saved=slot.stale || slot.measured.HasValue && (slot.measured<state.refreshFloor || !QuotaAdvice.Fresh(slot.measured,now));
            string label=slot.active?"Текущий":deleting?"Удалить":slot.invalid?"Проверь вход":(saved?"≈ ":"")+slot.age;
            badges[slot.id].Text=label;
            badges[slot.id].Foreground=art.B(deleting?Danger:slot.active?art.ink:art.tone);
            string info=slot.Label+"  "+label+(slot.pollFailed?"\n"+PollHint(slot):saved?"  Сохраненный замер":"");
            string details=info;
            if(slot.fiveReset.HasValue)details+="\n5 ч — "+Art.ExactReset(slot.fiveReset);
            if(slot.LongReset.HasValue)details+=(slot.Monthly?"\nМесяц — ":"\n7 д — ")+Art.ExactReset(slot.LongReset);
            AutomationProperties.SetName(b,info);AutomationProperties.SetHelpText(b,details);
        }
        UpdateRange();
        if(allowed && accountScroll.IsLoaded)RestoreCardFocus();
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
    static readonly string[] SortLabels={"Сортировка","По остатку","По сбросу","По адресу"};
    static readonly string[] SortTitles={"Исходный порядок","Сначала больший остаток","Сначала ближайший сброс","Адрес от А до Я"};
    void ChangeOrder(string focus){
        // A new order starts at its first result. Keep the same row for view-only changes.
        anchor=focusedSlot=Guid.Empty;rowOffset=0;accountScroll=null;
        Draw(focus);SaveSoon();
    }
    void SortMenu(){
        var options=Stack();
        for(int i=0;i<SortTitles.Length;i++){
            int key=i;
            var line=Columns(-1,20);
            Put(line,Txt(SortTitles[i],13.5,null,settings.Order==i?600:400));
            if(settings.Order==i)Put(line,art.Icon("check",16,art.accent),1);
            var b=Btn("pick:sort"+i,SortTitles[i],Space(line,10,0,4),()=>{
                if(settings.Order==key){DismissPicker(true);return;}
                settings.accountOrder=key;ChangeOrder("sort");
            },35,10,false);
            if(settings.Order==i)b.Background=art.active;
            b.PreviewKeyDown+=(o,e)=>{
                if(e.Key!=Key.Up && e.Key!=Key.Down)return;
                e.Handled=true;controls["pick:sort"+((key+(e.Key==Key.Up?3:1))%4)].Focus();
            };
            options.Children.Add(b);
        }
        options.Children.Add(Space(Txt("При сортировке по остатку сравниваем меньший из доступных процентов",11.5,art.tone,400,true),10,5,10,6));
        ShowPicker("sort",options,236,controls["pick:sort"+settings.Order],false);
    }
    FrameworkElement AccountTools(Button add,Button manage){
        bool wide=panelWidth>570;
        var group=ActionButton("plans","По тарифам",()=>{
            settings.groupPlans=!settings.groupPlans;ChangeOrder("plans");
        },settings.groupPlans?"check":"layers",false,36);
        group.Background=settings.groupPlans?art.active:art.glass;
        AutomationProperties.SetItemStatus(group,settings.groupPlans?"Включено":"Выключено");
        var sort=Btn("sort","Сортировка — "+SortTitles[settings.Order],
            Center(Line(Txt(SortLabels[settings.Order],13,null,500),Space(art.Icon("down",15,art.tone),6))),SortMenu,36);
        Hint(sort,SortTitles[settings.Order]);
        var tools=Pair(group,sort);
        if(!wide)return Stack(tools,Space(Pair(add,manage),0,7));
        var mode=ChoiceRow("view:",new[]{"Список","Сетка"},columnCount-1,index=>{
            if(settings.accountGrid==(index==1))return;
            settings.accountGrid=index==1;Draw("view:"+index);SaveSoon();
        });
        if(panelWidth<680){
            var top=Columns(170,10,-1);
            Put(top,mode);Put(top,tools,2);
            return Stack(top,Space(Pair(add,manage),0,7));
        }
        var row=Columns(150,8,-1,16,228);
        Put(row,mode);Put(row,tools,2);Put(row,Pair(add,manage),4);
        return row;
    }
    FrameworkElement AccountList(){
        cards.Clear();badges.Clear();
        layout=LayoutFor(state.profiles);columnCount=layout.columns;
        listMinute=DateTime.UtcNow.Ticks/TimeSpan.TicksPerMinute;
        var add=ActionButton("add","Добавить",()=>{
            if(state.Current==null || state.working!=Operation.None || state.profiles.slots.Length>=Profiles.Capacity)return;
            copyLogin=false;
            state.fromHome=false;state.suggestedReset=null;state.source=state.Current.id;state.target=null;state.pending=Operation.Add;state.page=Screen.Confirm;state.notice=null;Draw("cancel");
        },"plus");
        var manage=ActionButton("manage","Удаление",ToggleManage,"trash");
        add.Height=manage.Height=36;
        var tools=AccountTools(add,manage);
        var list=columnCount==1?Columns(-1):Columns(-1,7,-1);
        int pitch=layout.pitch;
        foreach(var cell in layout.cells){
            Slot item=cell.slot;
            if(cell.heading!=null){
                list.RowDefinitions.Add(new RowDefinition{Height=new GridLength(AccountLayout.Header)});
                var label=Columns(0,0,-1);
                Put(label,Txt(cell.heading,13.5,null,600));
                Put(label,Space(Txt(ProfileCount(cell.size),12,art.tone),9),1);
                Put(label,Space(new Border{Height=1,Background=art.B(art.edge)},12,0,4),2);
                Grid.SetColumnSpan(Put(list,Space(label,5,0,0,4),0,list.RowDefinitions.Count-1),list.ColumnDefinitions.Count);
            }
            if(cell.column==0)list.RowDefinitions.Add(new RowDefinition{Height=new GridLength(cell.stride)});
            var card=Btn("slot:"+item.id,item.email??"Профиль",CardContent(item),()=>Pick(item.id),cell.stride-7,17);
            if(cell.stride==AccountLayout.LineHeight)Grid.SetColumnSpan(card,list.ColumnDefinitions.Count);
            card.VerticalAlignment=VerticalAlignment.Top;cards[item.id]=card;
            card.GotKeyboardFocus+=(o,e)=>focusedSlot=item.id;
            Put(list,card,cell.column*2,cell.row);
        }
        accountScroll=Scroller();accountScroll.Content=list;accountScroll.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        double limit=heightLimit-(panelWidth>=680?179:compact?244:221);
        accountScroll.Height=layout.ViewHeight(limit,settings.groupPlans);
        accountScroll.ScrollChanged+=(o,e)=>{
            if(o!=accountScroll)return;
            if(!restoringList && e.VerticalChange!=0 && !cards.Values.Any(c=>c.IsKeyboardFocused))focusedSlot=Guid.Empty;
            UpdateRange();
        };
        accountScroll.PreviewMouseWheel+=(o,e)=>{
            if(accountScroll.ScrollableHeight<=0)return;
            accountScroll.ScrollToVerticalOffset(accountScroll.VerticalOffset-Math.Sign(e.Delta)*pitch);e.Handled=true;
        };
        var footer=Columns(0,-1,0,0);
        if(panelWidth>570){
            var jump=Put(footer,ActionButton("current","Текущий",()=>{
                AccountLayout.Cell cell;
                if(layout.positions.TryGetValue(state.identity.active,out cell))
                    accountScroll.ScrollToVerticalOffset(Math.Max(0,cell.y-(settings.groupPlans?AccountLayout.Header:0)));
            },null,false,35),2);
            jump.Margin=new Thickness(0,0,8,0);jump.Padding=new Thickness(10,0,10,0);
            Hint(jump,"Показать текущий аккаунт");
        }
        var more=Put(footer,ActionButton("more","Еще",NextProfiles,null,false,35));more.Padding=new Thickness(9,0,9,0);
        listNote=Txt("",12,art.tone,400,true);listNote.TextAlignment=TextAlignment.Left;listNote.MaxHeight=38;
        var sync=Put(footer,ActionButton("sync","Обновить",()=>Begin(Operation.Refresh),"refresh",false,35),3);
        sync.Padding=new Thickness(12,0,12,0);
        if(compact)foot.Child=Space(Stack(footer,Space(listNote,2,5,0,0)),0,5);
        else {Put(footer,Space(listNote,9,0,5),1);foot.Child=Space(footer,0,6);}
        var support=Support("Снова ошибка");
        pollNote=Para("",12.5,art.tone);
        var content=foot.Child;foot.Child=null;
        foot.Child=Stack(content,Space(pollNote,0,11,0,2),Space(support,0,2));
        UpdateActions();
        return Stack(Space(tools,0,0,0,10),accountScroll);
    }
    void RefreshCards(Profiles next,bool force=false){
        var updated=LayoutFor(next);
        if(pickerOrigin=="sort" && (sortLayoutPending || !layout.Matches(updated))){
            // Keep the overlay and its focus. The next draw uses the latest profiles.
            state.profiles=next;sortLayoutPending=true;return;
        }
        if(!layout.Matches(updated)){
            RememberList();
            if(anchor!=Guid.Empty && !updated.positions.ContainsKey(anchor)){
                int old=layout.cells.FindIndex(x=>x.slot.id==anchor);
                anchor=updated.cells.Count>0?updated.cells[Math.Max(0,Math.Min(old,updated.cells.Count-1))].slot.id:Guid.Empty;
            }
            accountScroll=null;state.profiles=next;Draw();return;
        }
        layout=updated;
        long minute=DateTime.UtcNow.Ticks/TimeSpan.TicksPerMinute;
        var previous=state.profiles;state.profiles=next;
        foreach(var slot in next.slots){
            var old=previous.slots.First(x=>x.id==slot.id);
            if(slot.month!=old.month || slot.monthReset!=old.monthReset || slot.monthDays!=old.monthDays || slot.waiting!=old.waiting || slot.pollFailed!=old.pollFailed || slot.pollCode!=old.pollCode || slot.workspace!=old.workspace || slot.removable!=old.removable || slot.invalid!=old.invalid || slot.conflict!=old.conflict || slot.plan!=old.plan || slot.email!=old.email || slot.five!=old.five || slot.week!=old.week || slot.subscription!=old.subscription ||
               slot.fiveReset!=old.fiveReset || slot.weekReset!=old.weekReset || slot.credits!=old.credits ||
               force || minute!=listMinute)
                cards[slot.id].Content=CardContent(slot);
        }
        listMinute=minute;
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
            body.Children.Add(Para("Выходить из Codex не нужно",15,null,600));
            var guide=Stack(Txt("1   Войди в нужный аккаунт в браузере",13,art.tone,500,true),
                Space(Txt("2   Дождись отметки «Профиль сохранен»",13,art.tone,500,true),0,7),
                Space(Txt("3   Для смены выбери профиль в списке",13,art.tone,500,true),0,7));
            body.Children.Add(Space(Glass(guide,14,12),0,13,0,10));
            body.Children.Add(Para(demo && !snapshotMode?"В демо браузер не откроется":
                "Открывай ссылку только на этом ПК\nНикому ее не отправляй",12.5,art.tone));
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
            string message=remove?(demo?"Профиль исчезнет из списка демо":"Сохраненный вход удалится с этого компьютера"+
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
                            History(false);Stage("Профили изменились — проверь вход");return;
                        }
                        state.profiles=fresh;
                        state.data.UseActiveQuota(fresh,DateTime.UtcNow);
                    }
                    var suggestion=QuotaAdvice.Find(state,settings,DateTime.UtcNow,true);
                    if(suggestion==null || suggestion.profile.id!=state.target.id || suggestion.reset!=state.suggestedReset ||
                       suggestion.profile.workspace!=state.target.workspace || suggestion.profile.email!=state.target.email){
                        History(false);Stage("Подсказка устарела — обнови лимиты");return;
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
