using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;

namespace HarnessPanel {
partial class Pulse {
    int module;
    string candidate;
    TextBlock captured,captureHint;
    Key heldModifier;
    void OpenSettings(){
        state.settingsFrom=state.page;state.page=Screen.Settings;state.notice=null;Draw();
    }
    void OpenIcons(){
        state.iconFrom=state.page;state.page=Screen.Icons;state.notice=null;Draw();
    }
    FrameworkElement Section(string title,string command,Action click){
        var row=Columns(-1,0);
        Put(row,Txt(title,compact?15:17,null,600));
        if(click!=null){
            var b=Put(row,Btn("reset",command,Txt(command,compact?11.5:12.5,art.accent,500),click,31,10,false),1);
            b.Template=textAction;b.Padding=new Thickness(6,0,6,0);
        }
        return Space(row,5,0,5,5);
    }
    FrameworkElement Option(string name,UIElement value,double height=43){
        var line=Columns(-1,0);line.MinHeight=height;
        Put(line,Txt(name,compact?13:14,null,500));Put(line,value,1);
        return line;
    }
    Button Toggle(string id,string label,bool on,Action<bool> changed){
        var circle=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(8),Background=Brushes.White,
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(3,0,0,0)};
        var pos=new TranslateTransform(on?18:0,0);circle.RenderTransform=pos;
        Button b=null;
        Action update=()=>{
            b.Background=on?art.band:art.B(art.light?"66373545":"49FFFFFF");
            AutomationProperties.SetName(b,label+(on?", включено":", выключено"));
        };
        b=Btn(id,label,circle,()=>{
            on=!on;update();
            double old=pos.X;
            pos.BeginAnimation(TranslateTransform.XProperty,null);pos.X=on?18:0;
            if(Motion)pos.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(old,pos.X,TimeSpan.FromMilliseconds(150)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            changed(on);
        },24,12);
        if(id=="voice:0" || id=="voice:1"){
            int index=id=="voice:0"?0:1;
            setSwitch[index]=v=>{
                if(v==on)return;
                on=v;pos.BeginAnimation(TranslateTransform.XProperty,null);pos.X=on?18:0;update();
            };
        }
        b.Width=42;update();return b;
    }
    void SaveTheme(string focus=null){
        if(focus!="font")settings.MatchPalette();
        ApplyArt();Draw(focus);SaveSoon();
    }
    void SaveMark(int index){
        if(index==1)UpdateTaskbar();
        // Only this card changes. Keep the other preview and its controls alive.
        if(markCards[index]!=null){
            markCards[index].Child=MarkBody(index);
            middle.Children[0].InvalidateMeasure();
            ResizePanel();
        }
        SaveSoon();
    }
    Button Swatch(string id,string name,Brush color,bool selected,Action action,double size){
        FrameworkElement tick=selected?Center(art.Icon("check",14,"FFFFFF")):null;
        var b=Btn(id,name,tick,action,size,size/2);
        b.Background=color;b.Width=size;b.BorderBrush=selected?art.B(art.ink):art.outline;b.BorderThickness=new Thickness(1.4);
        Hint(b,name);return b;
    }
    Button Ink(string id,string title,string color,Action<string> changed){
        var chip=new Border{Width=16,Height=16,Background=art.B(color),BorderBrush=art.outline,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5)};
        var b=Btn(id,title,Center(Line(chip,Space(Txt(title,compact?11.5:12.5),5))),
            ()=>ShowColor(id,title,color,changed),31,10);
        b.Padding=new Thickness(compact?6:8,0,compact?6:8,0);return b;
    }
    UIElement Preferences(){
        return Stack(
            settings.Unreadable?Space(Para("Не удалось прочитать настройки\nИзменения временные — перезапусти Desk",13,art.tone),0,4,0,10):null,
            SettingsGroup(SettingsSection.Appearance,"Оформление",AppearanceOptions),
            SettingsGroup(SettingsSection.Voice,"Диктовка",VoiceOptions),
            SettingsGroup(SettingsSection.Startup,"Запуск и обновления",SystemOptions),
            SettingsGroup(SettingsSection.Suggestions,"Подсказки и уведомления",AdviceSettings),
            Space(Support("Есть вопросы?","settingsContact"),0,10,0,2));
    }
    FrameworkElement SettingsGroup(SettingsSection key,string title,Func<UIElement> content){
        bool open=settings.IsOpen(key);
        string id="section:"+key;
        var row=Columns(-1,0);
        var head=Columns(22,-1,0);
        var arrow=Put(head,art.Icon("right",15,art.tone));
        arrow.RenderTransformOrigin=new Point(.5,.5);
        if(open)arrow.RenderTransform=new RotateTransform(90);
        Put(head,Txt(title,compact?14:15.5,null,600),1);
        if(!open && key==SettingsSection.Suggestions && (settings.suggestProfile || settings.notifyLimit))
            Put(head,Txt(settings.Warning+"%",12,art.accent,600),2);
        if(!open && key==SettingsSection.Startup){
            foldedRelease=Put(head,Txt("",12,art.accent,600),2);
            UpdateStatus();
        }
        var block=Stack(row);
        var toggle=Put(row,Btn(id,title,Space(head,4,0,8),()=>{
            if(changingKeys || installing)return;
            double scroll=viewport.VerticalOffset;
            int sectionIndex=((StackPanel)block.Parent).Children.IndexOf(block);
            settings.Expanded^=key;
            Draw(id);SaveSoon();
            if(!open && viewport.ScrollableHeight>0){
                var expanded=(FrameworkElement)((StackPanel)middle.Children[0]).Children[sectionIndex];
                double top=expanded.TranslatePoint(new Point(),middle).Y;
                scroll=Math.Min(top,Math.Max(scroll,top+expanded.ActualHeight-viewport.ViewportHeight));
            }
            viewport.ScrollToVerticalOffset(scroll);
        },open?38:42,10,false));
        toggle.Template=textAction;
        AutomationProperties.SetItemStatus(toggle,open?"Развернуто":"Свернуто");
        if(open && key==SettingsSection.Appearance){
            var reset=Put(row,Btn("reset","Сбросить тему",Txt("Сбросить тему",compact?12:13,art.accent,500),
                ()=>ConfirmReset(false),31,10,false),1);
            reset.Template=textAction;
            reset.Padding=new Thickness(6,0,6,0);
        }
        if(open)block.Children.Add(content());
        else block.Children.Add(new Border{Background=art.B(art.edge),Height=1,Margin=new Thickness(5,0,5,0)});
        return Space(block,0,key==SettingsSection.Appearance?0:4);
    }
    ThemeLibrary savedThemes;
    FrameworkElement ThemeSlots(){
        if(savedThemes==null)savedThemes=ThemeLibrary.Load(demo?null:settingsPath);
        if(savedThemes.unreadable)return Para("Не удалось открыть сохраненные темы",12,art.tone);
        var row=Line();
        for(int i=0;i<5;i++){
            int index=i;
            string key="theme:"+i;
            var saved=savedThemes.slots[i];
            string label=saved==null?"Сохранить текущую тему в ячейке "+(i+1):"Тема "+(i+1);
            var face=new Border{Height=28,CornerRadius=new CornerRadius(9),BorderBrush=art.outline,BorderThickness=new Thickness(1)};
            if(saved==null){
                face.Background=art.glass;face.Child=Center(art.Icon("plus",15,art.tone));
            }else{
                var t=saved.appearance;
                var preview=new Art(t);
                face.Background=Art.Gradient(56,preview.main,preview.shine);
                face.Child=Center(new Border{Background=art.B("9A11131A"),CornerRadius=new CornerRadius(8),
                    Width=16,Height=16,Child=Center(Txt((i+1).ToString(),11,"FFFFFF",600))});
                label+="  "+DeskSettings.Names[t.palette]+"  "+DeskSettings.Faces[t.font];
            }
            var b=Btn(key,label,face,()=>ChooseTheme(index,key),30,8,false);
            b.Width=compact?29:34;b.Padding=new Thickness(0);
            Hint(b,label);row.Children.Add(Space(b,index==0?0:5));
        }
        return Option("Мои темы",row);
    }
    void ChooseTheme(int index,string key){
        var saved=savedThemes.slots[index];
        Action store=()=>{
            DismissPicker(true);
            if(!savedThemes.Store(index,settings)){Stage("Не удалось сохранить тему");return;}
            state.notice=demo?"Тема сохранена до выхода из демо":"Тема сохранена";
            Draw(key);
        };
        if(saved==null){store();return;}
        var t=saved.appearance;
        var apply=ActionButton("pick:use","Применить",()=>{
            DismissPicker(true);saved.Apply(settings);state.notice=null;
            ApplyArt();Draw(key);SaveSoon();
        },null,true,36);
        var replace=ActionButton("pick:replace","Заменить текущей",()=>{
            DismissPicker(false);
            var yes=ActionButton("pick:yes","Заменить",store,null,true,36);
            var no=ActionButton("pick:no","Отмена",()=>DismissPicker(true),null,false,36);
            ShowPicker(key,Stack(Para("Заменить тему "+(index+1)+"?",15,null,600),Space(Pair(no,yes),0,12)),274,no,true);
        },null,false,36);
        var preview=new Art(t);
        var strip=new Border{Height=22,CornerRadius=new CornerRadius(8),Background=Art.Gradient(56,preview.main,preview.shine)};
        ShowPicker(key,Stack(strip,Space(Para("Тема "+(index+1)+" — "+DeskSettings.Names[t.palette],15,null,600),0,10),
            Space(Para(DeskSettings.Faces[t.font]+(t.light?"   Светлая":"   Темная"),12,art.tone),0,3,0,12),
            apply,Space(replace,0,7)),272,apply,true);
    }
    UIElement AppearanceOptions(){
        var theme=settings.theme;
        var tones=Line();
        foreach(int i in new[]{0,1,2,7,3,6,5,4}){
            int key=i;
            bool custom=key==4,chosen=theme.palette==key;
            Brush fill=custom?(chosen?Art.Gradient(56,theme.primary,theme.shine):art.glass):Art.Gradient(56,Art.Colors[i,0],Art.Colors[i,1]);
            var c=Swatch("tone:"+key,DeskSettings.Names[i],fill,chosen,()=>{
                if(theme.palette==key && !settings.marks.Any(x=>x.own))return;
                theme.palette=key;SaveTheme("tone:"+key);
            },compact?20:panelWidth<400?23:25);
            if(custom){
                c.Content=Center(art.Icon("pipette",compact?15:17,chosen?(Art.Light(theme.primary)>166?"211720":"FFFFFF"):art.ink));
                Hint(c,"Свой градиент");
            }
            AutomationProperties.SetItemStatus(c,chosen?"Выбрано":"");
            tones.Children.Add(Space(c,compact?3:panelWidth<400?5:6));
        }
        UIElement inks=null;
        if(theme.palette==4){
            var pair=Line(Ink("primary","Основной",theme.primary,v=>{theme.primary=v;SaveTheme();}),
                Space(Ink("shine","Блики",theme.shine,v=>{theme.shine=v;SaveTheme();}),compact?5:8));
            inks=Option("Градиент",pair);
        }
        var choice=Columns(-1,17);
        Put(choice,Txt(DeskSettings.Faces[theme.font],13,null,500));
        var arrow=Put(choice,art.Icon("right",14,art.tone),1);
        arrow.RenderTransformOrigin=new Point(.5,.5);arrow.RenderTransform=new RotateTransform(90);
        var face=Btn("font","Шрифт  "+DeskSettings.Faces[theme.font],Space(choice,12,0,8),ShowFonts,33,11);
        face.Width=compact?144:155;
        var preview=Line(art.Logo(settings.marks[0],21),Space(art.Logo(settings.marks[1],21),7,0,8),art.Icon("right",14));
        var change=Btn("icons","Значки",Option("Значки",preview,36),OpenIcons,41,10,false);
        change.Template=textAction;
        var options=Stack(Option("Светлая тема",Toggle("light","Светлая тема",theme.light,v=>{theme.light=v;SaveTheme("light");})),
            Option("Палитра",tones),inks,Option("Шрифт",face),change,ThemeSlots());
        return SettingsBody(options);
    }
    Border SettingsBody(FrameworkElement body){
        var panel=Glass(Space(body,compact?11:15,6,compact?11:15,6),16);
        panel.BorderBrush=art.B(art.edge);
        panel.Background=art.B(art.light?"C4FFFFFF":art.north?"C01B2940":"951D1C26");
        return panel;
    }
    UIElement VoiceOptions(){return VoiceOptions(false);}
    FrameworkElement VoiceOptions(bool welcome){
        var voice=Stack();
        for(int i=0;i<2;i++){
            int key=i;
            string name=DeskSettings.Modules[i];
            var label=Shortcuts.Label(settings.keys[i]);
            var control=Columns(-1,18);
            Put(control,Space(Txt(label,12.5,null,500),7,0,2));Put(control,art.Icon("keyboard",15),1);
            FrameworkElement bind=welcome?(FrameworkElement)Txt(label,12.5,art.tone,500):
                Btn("bind:"+i,"Клавиша "+name,control,()=>OpenCapture(key),32,10);
            bind.Width=welcome?(compact?94:114):(compact?118:131);Hint(bind,label);
            var on=demo?settings.enabled[i]:voiceManager.Active(i);
            var toggle=Toggle("voice:"+i,"Диктовка "+name,on,v=>VoiceChange(key,v));
            var row=Columns(-1,0);
            var status=Txt(demo?(on?"Включено":"Выключено"):voiceManager.Status(i),compact?10.5:11.5,art.dim);
            voiceLabels[i]=status;
            var caption=Stack(Txt(name,compact?13:14,null,500),Space(status,0,1));
            caption.VerticalAlignment=VerticalAlignment.Center;
            Put(row,caption);
            Put(row,Line(bind,Space(toggle,8)),1);
            row.Height=welcome?45:53;
            voice.Children.Add(row);
        }
        var allow=Btn("skyAllow","Разрешить доступ к Skydive",Center(Line(art.Icon("shield",16),
            Space(Txt("Разрешить доступ к Skydive",12.5,null,500),7))),GrantSkyAccess,33,12);
        allow.Visibility=Visibility.Collapsed;
        Hint(allow,"Windows запросит разрешение только для Skydive.Voice до выхода из Desk");
        voice.Children.Add(allow);
        skyHint=null;
        if(!welcome){
            skyHint=Txt("",12,art.tone,400,true);
            voice.Children.Add(Space(skyHint,0,4,0,6));
            if(demo)SetSkyHint(settings.enabled[1]?"Ждет панель":"Выключено");
        }
        RefreshVoiceView();
        if(welcome)return Glass(Space(Stack(Txt("Диктовка",14,null,600),
            Space(Txt("По умолчанию выключена",12,art.tone,400,true),0,2,0,4),
            voice),12,10,12,5),18);
        return SettingsBody(voice);
    }
    void ConfirmReset(bool symbols){
        var cancel=ActionButton("pick:cancel","Отмена",()=>DismissPicker(true),null,false,37);
        var confirm=ActionButton("pick:reset","Сбросить",()=>{
            DismissPicker(false);
            if(symbols)settings.marks=new[]{new Mark(),new Mark()};
            else{settings.theme=new Appearance();settings.MatchPalette();}
            ApplyArt();Draw("reset");SaveSoon();
        },null,true,37);
        confirm.PreviewMouseLeftButtonDown+=(o,e)=>{if(e.ClickCount>1)e.Handled=true;};
        var content=Stack(Para(symbols?"Сбросить значки?":"Сбросить тему?",19,null,600),
            Space(Para(symbols?"Оба значка вернутся к терминалу":"Вернутся темный «Рубин» и шрифт Onest",13,art.tone),3,7,3,16),
            Pair(cancel,confirm));
        ShowPicker("reset",content,302,cancel,true);
    }
    readonly Border[] markCards=new Border[2];
    UIElement IconsView(){
        var top=Section("Вид значков","Сбросить значки",()=>ConfirmReset(true));
        var body=Stack(top);
        for(int i=0;i<2;i++){
            markCards[i]=Glass(MarkBody(i),18,compact?10:13);body.Children.Add(Space(markCards[i],0,0,0,9));
        }
        return body;
    }
    UIElement MarkBody(int i){
        var m=settings.marks[i];string id="mark:"+i+":";
        var symbols=Line();
        for(int j=0;j<3;j++){
            int shape=j;Mark sample=m.Copy();sample.shape=j;
            var line=Stack(Center(art.Logo(sample,26)),Space(Center(new Border{Height=2,Width=19,
                Background=shape==m.shape?art.B(art.accent):Brushes.Transparent}),0,4));
            var btn=Btn(id+j,DeskSettings.Shapes[j],line,()=>{m.shape=shape;SaveMark(i);},40,11,false);
            btn.Width=43;Hint(btn,DeskSettings.Shapes[j]);symbols.Children.Add(btn);
        }
        var head=Columns(-1,0);
        Put(head,Txt(i==0?"В окне":"На панели задач",16,null,600));Put(head,art.Logo(m,41),1);
        var section=Stack(head,Option("Символ",symbols,49),
            Option("Заливка",Toggle(id+"fill","Заливка",m.fill,v=>{m.fill=v;SaveMark(i);})));
        if(!m.fill){
            controls.Remove(id+"theme");controls.Remove(id+"color");
            return section;
        }
        // Inactive custom colors are remembered but never drawn as the current color.
        var source=Columns(-1,3,-1);source.Width=compact?174:191;
        for(int mode=0;mode<2;mode++){
            bool custom=mode==1,selected=m.own==custom;
            string label=custom?"Свой":"Из темы";
            FrameworkElement symbol=selected?(FrameworkElement)new Border{Width=14,Height=14,CornerRadius=new CornerRadius(5),
                Background=art.MarkPaint(m),BorderBrush=art.B(art.edge),BorderThickness=new Thickness(1)}:
                custom?art.Icon("pipette",15,art.tone):art.Icon("layers",15,art.tone);
            var content=Center(Line(Space(symbol,0,0,5),Txt(label,12,selected?art.ink:art.tone,selected?600:400)));
            var button=Btn(id+(custom?"color":"theme"),label,content,()=>{
                if(custom){
                    ShowColor(id+"color","Свой",m.color,v=>{m.color=v;m.own=true;SaveMark(i);});
                }else if(m.own){m.own=false;SaveMark(i);}
            },30,9,false);
            button.Background=selected?art.glass:Brushes.Transparent;
            button.BorderBrush=selected?art.outline:Brushes.Transparent;
            button.BorderThickness=new Thickness(1);
            AutomationProperties.SetItemStatus(button,selected?"Выбрано":"");
            if(custom)Hint(button,"Свой цвет до следующей смены темы");
            Put(source,button,mode*2);
        }
        var frame=new Border{CornerRadius=new CornerRadius(12),Padding=new Thickness(3),
            Background=art.B(art.light?"10000000":"41100C15"),Child=source};
        section.Children.Add(Option("Цвет",frame,42));
        return section;
    }
    async void OpenCapture(int i){
        if(changingKeys)return;
        if(!demo){
            changingKeys=true;RefreshVoiceView();
            bool ok=await voiceManager.Suspend(true);
            changingKeys=false;
            if(!ok || closed || state.page!=Screen.Settings){
                if(!closed){await voiceManager.Suspend(false);RefreshVoiceView();}
                return;
            }
        }
        module=i;candidate=null;heldModifier=Key.None;state.page=Screen.Shortcut;state.notice=null;Draw("record");
    }
    void PickKey(string key){
        string reason=Shortcuts.Problem(key,settings.keys[1-module]);
        candidate=reason==null?key:null;
        captured.Text=Shortcuts.Label(key);
        captureHint.Text=reason??(key==settings.keys[module]?"Уже используется здесь":Shortcuts.Printable(key)?
            "Сработает и при обычном вводе\nЛучше добавь Ctrl или Alt":"Нажми другое сочетание или сохрани это");
        controls["saveKey"].IsEnabled=candidate!=null && candidate!=settings.keys[module];
    }
    async void EndCapture(bool commit){
        if(changingKeys)return;
        changingKeys=true;
        string old=settings.keys[module];
        if(commit && Shortcuts.Problem(candidate,settings.keys[1-module])!=null){changingKeys=false;return;}
        if(commit && candidate!=null)settings.keys[module]=candidate;
        bool ok=demo || await voiceManager.Suspend(false);
        if(closed)return;
        if(commit && ok)ok=settings.Save(settingsPath);
        if(!ok){
            settings.keys[module]=old;
            if(!demo)await voiceManager.Suspend(false);
            state.notice="Сочетание не изменилось\nПроверь модуль";
        }
        changingKeys=false;
        heldModifier=Key.None;candidate=null;state.page=Screen.Settings;Draw("bind:"+module);
    }
    UIElement ShortcutView(){
        captured=Para(candidate==null?"Жду нажатия":Shortcuts.Label(candidate),17,null,500);
        captureHint=Para("Сейчас  "+Shortcuts.Label(settings.keys[module]),13,art.tone);
        var record=Btn("record","Задать сочетание",captured,()=>controls["record"].Focus(),60,16);
        record.PreviewKeyDown+=(o,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.Tab || key==Key.Escape)return;
            e.Handled=true;if(e.IsRepeat)return;
            if(Shortcuts.Modifier(key)){
                heldModifier=key;candidate=null;controls["saveKey"].IsEnabled=false;
                captured.Text=Shortcuts.Label(key.ToString());captureHint.Text="Отпусти или добавь другую клавишу";
            }else{heldModifier=Key.None;PickKey(Shortcuts.Compose(key,Keyboard.Modifiers));}
        };
        record.PreviewKeyUp+=(o,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.Tab || key==Key.Escape)return;
            e.Handled=true;
            if(heldModifier==key){heldModifier=Key.None;PickKey(Shortcuts.Compose(key,Keyboard.Modifiers));}
        };
        record.LostKeyboardFocus+=(o,e)=>{heldModifier=Key.None;};
        var apply=ActionButton("saveKey","Сохранить",()=>EndCapture(true),null,true);apply.IsEnabled=false;
        var reset=ActionButton("defaultKey","Вернуть "+Shortcuts.Label(DeskSettings.DefaultKey(module)),()=>{
            PickKey(DeskSettings.DefaultKey(module));record.Focus();
        },null,false,35);
        if(candidate!=null)PickKey(candidate);
        return Space(Stack(Para("Диктовка в "+DeskSettings.Modules[module],22,null,600),
            Space(Para("Нажми клавишу или сочетание\nEsc отменит выбор",14,art.tone),0,9,0,15),
            record,Space(captureHint,0,10,0,15),Pair(ActionButton("cancel","Отмена",()=>EndCapture(false)),apply),
            Space(reset,0,9)),4,10,4,8);
    }
}
}
