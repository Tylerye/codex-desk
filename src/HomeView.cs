using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using System.Windows.Input;

namespace HarnessPanel {
partial class Pulse {
    ScrollViewer projectScroll;
    readonly List<RotateTransform> spinners=new List<RotateTransform>();
    Border lens;
    Grid projects,readout,quotaHost;
    double homeOffset;
    readonly Dictionary<string,Button> rows=new Dictionary<string,Button>();
    void StopMotion(){
        foreach(var spin in spinners)spin.BeginAnimation(RotateTransform.AngleProperty,null);
        spinners.Clear();
        if(lens!=null)lens.BeginAnimation(Canvas.TopProperty,null);
    }
    void AnimateSpinner(RotateTransform spin){
        if(!Motion)return;
        var animation=new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(1100)){RepeatBehavior=RepeatBehavior.Forever};
        Timeline.SetDesiredFrameRate(animation,24);
        spin.BeginAnimation(RotateTransform.AngleProperty,animation);
    }
    FrameworkElement Status(Row r){
        if(r.finished || r.quiet){
            string status=r.quiet?"Пауза":r.aborted?"Прервано":"Готово";
            return Txt(status,11.5,art.tone);
        }
        var spin=new RotateTransform();
        var el=new Illustration((d,w,h)=>{
            var arc=Geometry.Parse("M7,1 A6,6 0 1 1 1,7");
            d.DrawGeometry(null,new Pen(Art.Gradient(55,"20"+art.tone,art.ink),1.8),arc);
        }){Width=14,Height=14,RenderTransform=spin,RenderTransformOrigin=new Point(.5,.5),VerticalAlignment=VerticalAlignment.Center};
        spinners.Add(spin);AnimateSpinner(spin);return el;
    }
    FrameworkElement Welcome(){
        var id=state.identity;
        if(id.Mismatch && state.Current!=null){
            bool saved=id.existing!=Guid.Empty;
            bool repair=id.existing==state.Current.id;
            var found=state.profiles.slots.FirstOrDefault(x=>x.id==id.existing);
            bool same=String.Equals(state.Current.email,id.label,StringComparison.OrdinalIgnoreCase);
            var expected=state.Current.Label;
            var incoming=found!=null?found.Label:id.label+(same?"  /  Новое пространство":"");
            var card=Stack(Txt("Аккаунт в Desk",12,art.tone),
                Space(Txt(expected,15,null,600,true),0,3,0,13),
                Txt("Сейчас в Codex",12,art.tone),Space(Txt(incoming,15,null,600,true),0,3));
            var body=Stack(Space(Para(id.conflict?"Версии входа различаются":repair?"Восстановить профиль?":"Аккаунты не совпадают",compact?16:18,null,600),0,8,0,15),
                Glass(id.conflict?Stack(Txt("Аккаунт Codex",12,art.tone),Space(Txt(incoming,15,null,600,true),0,3)):card,18,16,true));
            string note=!id.Recoverable?"Войди в Codex под аккаунтом из первой строки":
                saved?"Desk выберет профиль из второй строки":
                    "Остальные профили сохранятся";
            if(id.conflict)note=id.Recoverable?"Проверь вход в Codex Desktop\nЕсли он работает, замени им копию в Desk":"Не удалось подтвердить вход\nПроверь аккаунт в Codex Desktop";
            else if(repair)note=id.Recoverable?"Сохраненная копия недоступна\nВосстанови ее из текущего входа Codex":
                "Копия входа не подтверждена\nПорядок восстановления есть в START.md";
            else if(same)
                note="Адрес совпадает, аккаунты разные\n"+note;
            body.Children.Add(Space(Para(state.error??note,13,art.tone),2,13,2,15));
            if(id.Recoverable){
                var use=ActionButton("connect",state.Locked?"Подключаю":id.conflict?"Сохранить вход из Codex":repair?"Восстановить копию":saved?"Использовать аккаунт из Codex":"Добавить аккаунт из Codex",
                    ()=>Begin(Operation.Connect),null,true,45);
                use.IsEnabled=!state.Locked;
                use.PreviewMouseLeftButtonDown+=(o,e)=>{if(e.ClickCount>1)e.Handled=true;};
                body.Children.Add(Space(use,0,0,0,8));
            }
            var retry=ActionButton("recheck","Проверить вход снова",CheckLogin,"refresh");
            retry.IsEnabled=!state.Locked;
            body.Children.Add(retry);
            body.Children.Add(Space(Support(),0,6));
            return Space(body,5,0,5,0);
        }
        bool ready=id.New,loading=id.code<0;
        var block=Stack(new Illustration((d,w,h)=>art.Hero(d,w,h,settings.marks[0])){Height=ready?96:compact?115:146});
        string title=loading?"Проверяю вход":ready?"Добро пожаловать":id.code==28?"Войди в Codex":"Проверь вход";
        block.Children.Add(Space(Para(title,compact?24:27,null,600),0,3,0,7));
        string intro=ready?"Подключи Codex, чтобы видеть чаты и лимиты":
            loading?"Проверяю вход в Codex Desktop":id.code==28?
            "Открой Codex Desktop и войди в нужный аккаунт\nЗатем вернись сюда и проверь вход":state.error??Profiles.Status(id.code,false);
        block.Children.Add(Space(Para(intro,14,art.tone),10,0,10,17));
        if(ready){
            var row=Columns(36,-1,26);Put(row,art.Icon("people",22));
            Put(row,Stack(Txt("Текущий вход в Codex",12,art.tone),Txt(id.label,15,null,600,true)),1);
            Put(row,art.Icon("check",20),2);
            block.Children.Add(Space(Glass(row,18,12),0,0,0,13));
        }
        bool busy=loading || state.working!=Operation.None;
        var connect=ActionButton("connect",busy?"Проверяю":ready?"Подключить аккаунт":"Проверить вход",()=>{
            if(state.identity.New)Begin(Operation.Connect);else CheckLogin();
        },ready?"right":"refresh",true,48);
        connect.IsEnabled=!busy;block.Children.Add(connect);
        block.Children.Add(Space(Para(ready?"Профиль сохранится на этом компьютере":id.code==28 && !state.profiles.emptyStore?"Сохраненные профили останутся в Desk":"Проверка не меняет вход",12,art.dim),0,11,0,4));
        if(ready)block.Children.Add(Space(VoiceOptions(true),0,10));
        if(!ready && !loading)block.Children.Add(Support("Не получается войти"));
        return Space(block,5,0,5,0);
    }
    FrameworkElement Home(){
        rows.Clear();
        var nav=Columns(-1,9,50);
        var inside=Columns(29,-1,21);
        Put(inside,art.Icon("people",21));Put(inside,Space(Txt("Аккаунты Codex",16,null,500),5),1);Put(inside,art.Icon("right",20),2);
        Put(nav,Btn("accounts","Аккаунты Codex",Space(inside,12,0,12),()=>Navigate(true),50,24));
        Put(nav,Btn("settings","Настройки",null,OpenSettings,50,24),2);
        UpdateSettingsBadge();
        foot.Child=Space(nav,0,12);
        var main=Stack();
        if(state.profiles.slots.Length<2)allLimits=false;
        if(allLimits){
            main.Children.Add(Space(Txt("Остаток по тарифам",compact?16:18,null,600),3,1,0,11));
        }else if(state.data.rows.Count==0){
            var current=state.Current;
            var text=(state.data.status??Source.Waiting).TrimEnd('.');
            var label=current==null?"Codex Desk":current.Label;
            main.Children.Add(Space(Stack(Para(current==null?"Проверяю вход":"Аккаунт Codex",13,art.accent,500),
                Space(Para(label,compact?17:19,null,600),0,10,0,9),Para(text,14,art.tone)),9,20,9,24));
        }else{
            projects=new Grid();projectScroll=Scroller();projectScroll.Content=projects;projectScroll.MaxHeight=350;
            projectScroll.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            main.Children.Add(projectScroll);
            BuildProjects();
            main.Children.Add(Space(new Border{Height=1,Background=art.B(art.edge)},8,12,8,10));
        }
        if(state.profiles.slots.Length>1)
            main.Children.Add(Space(ChoiceRow("limits:",new[]{"Текущий","Все аккаунты"},allLimits?1:0,i=>{
                allLimits=i==1;Draw("limits:"+i);
            }),0,0,0,8));
        quotaHost=new Grid();main.Children.Add(quotaHost);if(!allLimits){adviceHost=new Border();main.Children.Add(adviceHost);}Quotas();
        if(!allLimits && projectScroll!=null){
            readout=new Grid();main.Children.Add(readout);Readout();
        }
        return main;
    }
    void BuildProjects(){
        StopMotion();rows.Clear();projects.Children.Clear();
        foreach(string k in controls.Keys.Where(x=>x.StartsWith("chat:")||x.StartsWith("group:")||x.StartsWith("moreChats:")).ToList())controls.Remove(k);
        var layer=Put(projects,new Canvas{IsHitTestVisible=false});
        lens=Glass(null,10);lens.Height=34;lens.IsHitTestVisible=false;layer.Children.Add(lens);
        lens.Child=new Border{Width=3,Height=17,Background=art.band,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2)};
        var list=Put(projects,Stack());
        foreach(string project in state.order){
            var group=state.data.rows.Where(x=>x.projectKey==project).ToList();
            if(group.Count==0)continue;
            bool folded=state.folded.Contains(project);
            var first=group[0];var selected=group.FirstOrDefault(x=>x.id==state.chosen);
            var header=folded?Columns(29,-1,7,-1,0,24):Columns(29,-1,25);
            Put(header,art.Icon(String.IsNullOrEmpty(project)?"chat":"folder",19,art.tone));
            var heading=Put(header,Txt(first.project,compact?14:15,art.tone,500),1);
            var arrow=art.Icon("right",15,art.tone);
            if(!folded){arrow.RenderTransform=new RotateTransform(90);arrow.RenderTransformOrigin=new Point(.5,.5);}
            Put(header,arrow,folded?5:2);
            if(folded){
                var t=Txt(selected!=null?selected.title:group.Count==1?first.title:"Чатов  "+group.Count,12,art.tone);
                t.TextAlignment=TextAlignment.Right;Put(header,Space(t,0,0,6),3);
                Put(header,Status(group.FirstOrDefault(x=>!x.finished&&!x.quiet)??first),4);
            }
            var parent=Btn("group:"+project,first.project,Space(header,5,0,4),()=>Fold(project),34,10,false);
            OnlyWhenCut(parent,heading,first.project);
            if(list.Children.Count!=0)parent.Margin=new Thickness(0,7,0,0);
            list.Children.Add(parent);
            if(folded){
                if(selected!=null)rows[selected.id]=parent;
                continue;
            }
            bool many=group.Count>3;
            bool full=state.expanded.Contains(project);
            var visible=group;
            if(many && !full){
                visible=group.Take(3).ToList();
                if(selected!=null && !visible.Contains(selected))visible[2]=selected;
            }
            foreach(var r in visible){
                var line=Columns(30,-1);
                bool last=r==visible.Last();
                Put(line,new Illustration((d,w,h)=>{
                    var pen=new Pen(art.B(art.edge),1);
                    d.DrawGeometry(null,pen,Geometry.Parse("M15,0 V11 Q15,17 21,17 H26"));
                    if(!last)d.DrawLine(pen,new Point(15,10),new Point(15,h));
                }));
                var content=Columns(-1,0);
                var title=Put(content,Space(Txt(r.title,14.5,r.id==state.chosen?art.ink:art.tone),11,0,8));
                Put(content,Space(Status(r),0,0,11),1);
                string status=r.quiet?"нет свежих данных":r.aborted?"прервано":r.finished?"готово":"в работе";
                var b=Put(line,Btn("chat:"+r.id,r.title+", "+status,content,()=>ChooseChat(r.id),34,10,false),1);
                OnlyWhenCut(b,title,r.title);rows[r.id]=b;list.Children.Add(Space(line,0,0,0,1));
            }
            if(many){
                string label=full?"Показать только три":"Еще "+(group.Count-3);
                var more=Btn("moreChats:"+project,label,Space(Txt(label,12.5,art.accent,500),11),()=>{
                    if(!state.expanded.Add(project))state.expanded.Remove(project);
                    BuildProjects();ResizePanel();AlignLens(false);
                    if(keyboardMode)controls["moreChats:"+project].Focus();
                },28,9,false);
                list.Children.Add(Space(more,30));
            }
        }
        projects.SizeChanged-=AlignAfterLayout;projects.SizeChanged+=AlignAfterLayout;
        AlignAfterLayout(null,null);
    }
    void AlignAfterLayout(object sender,SizeChangedEventArgs args){AlignLens(false);}
    void AlignLens(bool animate){
        Button b;
        if(projectScroll==null || state.chosen==null || !rows.TryGetValue(state.chosen,out b) || b.ActualWidth<=0)return;
        Point pos=b.TranslatePoint(new Point(),projects);
        double previous=Canvas.GetTop(lens);
        lens.BeginAnimation(Canvas.TopProperty,null);
        lens.Width=b.ActualWidth;Canvas.SetLeft(lens,pos.X);Canvas.SetTop(lens,pos.Y);
        if(animate && Motion && !Double.IsNaN(previous) && Math.Abs(previous-pos.Y)>0)
            lens.BeginAnimation(Canvas.TopProperty,new DoubleAnimation(previous,pos.Y,TimeSpan.FromMilliseconds(Math.Min(195,120+Math.Abs(previous-pos.Y)*.42))){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void Fold(string key){
        var saved=settings.For(state.identity.active);string hash=DeskSettings.Opaque(key);
        if(state.folded.Add(key)){saved.Remember(hash);}
        else{state.folded.Remove(key);saved.folded.Remove(hash);}
        bool focus=controls["group:"+key].IsKeyboardFocused;
        double offset=projectScroll.VerticalOffset;
        BuildProjects();projectScroll.MaxHeight=350;ResizePanel();AlignLens(false);
        projectScroll.ScrollToVerticalOffset(offset);
        if(focus && keyboardMode)controls["group:"+key].Focus();SaveSoon();
    }
    void ChooseChat(string id){
        if(id==state.chosen || !state.data.rows.Any(x=>x.id==id))return;
        state.chosen=id;settings.For(state.identity.active).chosen=DeskSettings.Opaque(id);
        foreach(var pair in rows){
            var box=pair.Value.Content as Grid;
            if(controls.ContainsKey("chat:"+pair.Key) && box!=null)((TextBlock)box.Children[0]).Foreground=art.B(pair.Key==id?art.ink:art.tone);
        }
        AlignLens(true);Readout();ResizePanel();SaveSoon();
        if(!demo && state.Selected!=null && !state.Selected.taskChecked)Poll();
    }
    void Readout(){
        var r=state.Selected;if(readout==null || r==null)return;
        readout.Children.Clear();
        var age=Math.Max(0,(int)(DateTime.UtcNow-r.time).TotalSeconds);
        string time=age<5?"Сейчас":age<60?age+" с назад":age<3600?(age/60)+" мин назад":r.time.ToLocalTime().ToString("HH:mm");
        var meta=Columns(0,21,-1,0);
        var model=Put(meta,Txt(r.model,compact?12:13,art.accent,600));model.MaxWidth=compact?118:172;OnlyWhenCut(model,model,r.model);
        Put(meta,Center(new Border{Width=1,Height=11,Background=art.B(art.edge)}),1);
        var effort=Put(meta,Txt(r.effort,13,art.accent),2);effort.HorizontalAlignment=HorizontalAlignment.Left;Hint(effort,"Рассуждение");
        ToolTipService.SetPlacement(effort,System.Windows.Controls.Primitives.PlacementMode.Top);
        Put(meta,Space(Txt(time,12,art.tone),5),3);
        var content=Stack(Space(meta,10,12,10,3));
        if(!r.input.HasValue){
            var msg=Para(r.aborted?"Задача прервана":r.finished?"Задача завершена без замера":r.quiet?"Нет свежего замера":"Жду первый замер токенов",15,art.tone);
            content.Children.Add(Space(msg,0,35,0,40));
        }else{
            int dialSize=compact?66:78;
            var usage=Columns(-1,compact?13:22,dialSize);
            var count=Line(Txt(Art.Number(r.input),compact?22:25,null,600),Space(Txt("из "+Art.Number(r.window),14,art.tone),6,12));
            var fit=new Viewbox{Child=count,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Height=compact?32:36};
            var text=Stack(Txt("Входные токены",13.5,art.tone),fit,
                Space(art.Meter(r.window>0?r.input/(double)r.window:null),0,4,0,1));
            text.VerticalAlignment=VerticalAlignment.Center;text.MaxWidth=209;text.HorizontalAlignment=HorizontalAlignment.Stretch;
            Hint(text,"Последний вызов модели\n"+r.input.Value.ToString("N0",Art.Ru)+" входных токенов, включая кеш");
            var holder=Put(usage,new Grid());holder.ColumnDefinitions.Add(new ColumnDefinition{MaxWidth=209});Put(holder,text);
            var dial=Put(usage,new Grid{Width=dialSize,Height=dialSize},2);Put(dial,art.Dial(r.Percent));
            var label=Stack(Para(r.Percent.HasValue?r.Percent+"%":"—",compact?16:18,null,600),Para("из кеша",compact?11:12,art.tone));
            label.VerticalAlignment=VerticalAlignment.Center;Put(dial,label);
            content.Children.Add(Space(usage,9,1,10,r.taskTokens.HasValue?0:12));
            if(r.taskTokens.HasValue){
                var summary=Columns(-1,0);
                Put(summary,Txt("За задачу",13,art.tone));
                Put(summary,Txt(r.taskTokens.Value.ToString("N0",Art.Ru)+" токенов",compact?13:14,art.ink,600),1);
                Hint(summary,"Все вызовы в этой задаче, включая кеш и ответы\nРасход подписки по ним не определить");
                content.Children.Add(Space(summary,10,1,10,13));
            }
        }
        Put(readout,content);
    }
    TextBlock ResetText(DateTime? reset,double size,bool brief=false){
        var t=Txt(Art.Until(reset,DateTime.UtcNow,brief),size,art.tone);
        string exact=Art.ExactReset(reset);
        Hint(t,exact);
        if(exact!=null)System.Windows.Automation.AutomationProperties.SetHelpText(t,exact);
        return t;
    }
    FrameworkElement Quota(string title,double? value,DateTime? reset){
        var label=Columns(-1,0);
        Put(label,Txt(title,compact?13:14,null,500));
        Put(label,Txt(value.HasValue?value.Value.ToString("0.#",Art.Ru)+"%":"—",compact?21:25,null,600),1);
        var t=ResetText(reset,compact?11:12);
        return Space(Stack(label,Space(art.Meter(value/100),0,7,0,7),t),compact?9:14,0,compact?9:14);
    }
    void Quotas(){
        if(quotaHost==null)return;
        if(allLimits){
            RefreshAdvice();quotaHost.Children.Clear();Put(quotaHost,Totals());return;
        }
        var q=state.data.quota??new Row();
        bool outdated=state.Current!=null && state.Current.pollFailed || state.data.Measured(false)<state.refreshFloor && q.five.HasValue ||
            state.data.Measured(true)<state.refreshFloor && q.week.HasValue;
        bool monthly=state.Current!=null && state.Current.Monthly;
        bool pro=state.Current!=null && state.Current.plan=="Pro";
        var windows=new List<FrameworkElement>();
        if(monthly)windows.Add(Quota("Месяц",q.month,q.monthReset));
        else if(pro)windows.Add(Quota("Неделя",q.week,q.weekReset));
        else{
            if(q.five.HasValue || !q.month.HasValue)windows.Add(Quota("5 часов",q.five,q.fiveReset));
            if(q.week.HasValue || !q.month.HasValue)windows.Add(Quota("Неделя",q.week,q.weekReset));
            if(q.month.HasValue)windows.Add(Quota("Месяц",q.month,q.monthReset));
        }
        var grid=windows.Count==1?Columns(-1):Columns(-1,1,-1);
        Put(grid,windows[0]);
        if(windows.Count>1){
            Put(grid,new Border{Background=art.B(art.edge)},1);
            Put(grid,windows[1],2);
        }
        if(windows.Count==3){
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            Grid.SetColumnSpan(Put(grid,Space(windows[2],0,10),0,1),3);
        }
        RefreshAdvice();
        string failed="Не удалось обновить лимиты";
        if(outdated && (q.five.HasValue || q.week.HasValue || q.month.HasValue) && q.time!=default(DateTime))
            failed="Сохраненные данные  "+UpdatedAt(q.time,DateTime.UtcNow).ToLowerInvariant();
        var reason=pollFailure??(state.Current!=null && state.Current.pollFailed?state.Current.pollProblem:null);
        if(state.Current!=null && state.Current.waiting)reason="Ждем замер лимитов";
        var warning=reason!=null || outdated?Space(Para(reason??failed,12,art.tone),0,9):null;
        var card=Glass(Space(Stack(grid,warning),0,12,0,13),20);
        quotaHost.Children.Clear();Put(quotaHost,card);
    }
}
}
