using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HarnessPanel {
partial class Pulse {
    // Fixed template contains no profile or user-provided markup.
    bool keyboardMode;
    static readonly ControlTemplate template=(ControlTemplate)XamlReader.Parse(@"
      <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>
        <Grid>
          <Border CornerRadius='{TemplateBinding Tag}' Background='{TemplateBinding Background}'
              BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
          <Border x:Name='hover' CornerRadius='{TemplateBinding Tag}' Background='Transparent'/>
          <ContentPresenter Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='Stretch'/>
          <Border x:Name='focus' CornerRadius='{TemplateBinding Tag}' BorderThickness='1.5' Opacity='0.78' IsHitTestVisible='False'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Background' Value='#1CFFFFFF'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='hover' Property='Background' Value='#33000000'/></Trigger>

          <Trigger Property='IsEnabled' Value='False'><Setter Property='Cursor' Value='Arrow'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>");
    // Text actions retain keyboard focus without painting a second pill over a section.
    static readonly ControlTemplate textAction=(ControlTemplate)XamlReader.Parse(@"
      <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>
        <Grid Background='Transparent'>
          <ContentPresenter x:Name='label' Margin='{TemplateBinding Padding}' VerticalAlignment='Center' Opacity='0.9'/>
          <Border x:Name='focus' CornerRadius='5' BorderThickness='1' IsHitTestVisible='False'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='label' Property='Opacity' Value='1'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='label' Property='Opacity' Value='0.65'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>");
    readonly Grid root=new Grid(),stage=new Grid();
    readonly Grid middle=new Grid();
    readonly Dictionary<string,Button> controls=new Dictionary<string,Button>();
    readonly Border header=new Border(),foot=new Border();
    readonly ScrollViewer viewport=Scroller();
    readonly TextBlock feedback=new TextBlock();
    Art art;
    Illustration backdrop;
    double widthLimit=714,heightLimit=900;
    internal double previewWidth,previewHeight;
    bool compact {get{return panelWidth<=375;}}
    double panelWidth;
    bool Motion {get{return !inTray && !snapshotMode && SystemParameters.ClientAreaAnimation && WindowState==WindowState.Normal;}}
    static ScrollViewer Scroller(){
        return new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
            CanContentScroll=false,Focusable=false,PanningMode=PanningMode.VerticalOnly};
    }
    static Grid Columns(params double[] sizes){
        var grid=new Grid();
        foreach(double size in sizes)grid.ColumnDefinitions.Add(new ColumnDefinition{
            Width=size==0?GridLength.Auto:size<0?new GridLength(-size,GridUnitType.Star):new GridLength(size)});
        return grid;
    }
    static T Put<T>(Grid grid,T child,int col=0,int row=0) where T:UIElement{
        Grid.SetColumn(child,col);Grid.SetRow(child,row);grid.Children.Add(child);return child;
    }
    static StackPanel Stack(params UIElement[] elements){
        var s=new StackPanel();
        foreach(var el in elements)if(el!=null)s.Children.Add(el);
        return s;
    }
    static StackPanel Line(params UIElement[] elements){
        var s=Stack(elements);s.Orientation=Orientation.Horizontal;s.VerticalAlignment=VerticalAlignment.Center;
        return s;
    }
    static T Space<T>(T el,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement{
        el.Margin=new Thickness(left,top,right,bottom);return el;
    }
    static T Center<T>(T el) where T:FrameworkElement{el.HorizontalAlignment=HorizontalAlignment.Center;return el;}
    TextBlock Txt(string text,double size=14,string color=null,int weight=400,bool wrap=false){
        return new TextBlock{Text=text??"",FontSize=size,Foreground=art.B(color??art.ink),FontWeight=FontWeight.FromOpenTypeWeight(weight),
            VerticalAlignment=VerticalAlignment.Center,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,
            TextTrimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis};
    }
    TextBlock Para(string text,double size=14,string color=null,int weight=400){
        var t=Txt(text,size,color,weight,true);t.TextAlignment=TextAlignment.Center;return t;
    }
    Border Glass(UIElement content,double radius=18,double padding=0,bool active=false){
        return new Border{CornerRadius=new CornerRadius(radius),BorderThickness=new Thickness(1),BorderBrush=art.outline,
            Background=active?art.active:art.glass,Padding=new Thickness(padding),Child=content};
    }
    Button Btn(string id,string label,UIElement child,Action action,double height=40,double radius=14,bool glass=true){
        var b=new Button{Content=child,Template=template,Foreground=art.B(art.ink),Cursor=Cursors.Hand,
            Background=glass?art.glass:Brushes.Transparent,BorderBrush=glass?art.outline:Brushes.Transparent,
            BorderThickness=new Thickness(glass?1:0),Tag=new CornerRadius(radius),FocusVisualStyle=null};
        if(height>0)b.Height=height;
        AutomationProperties.SetName(b,label);AutomationProperties.SetAutomationId(b,id);
        b.Click+=(o,e)=>{e.Handled=true;action();};
        b.IsKeyboardFocusedChanged+=(o,e)=>PaintFocus(b);
        controls[id]=b;return b;
    }
    Button ActionButton(string id,string label,Action click,string icon=null,bool primary=false,double height=40){
        var text=Txt(label,compact?13:14,primary?"FFFFFF":art.ink,500);
        var group=icon==null?Center(Line(text)):Center(Line(Space(art.Icon(icon,17,primary?"FFFFFF":art.ink),0,0,7),text));
        var b=Btn(id,label,group,click,height,Math.Min(height/2,16));
        if(primary)b.Background=Art.Gradient(80,Art.Blend(art.main,"290211",.87),Art.Blend(art.main,"220311",.64));
        return b;
    }
    void SetText(Button b,string label){
        var group=b.Content as StackPanel;
        if(group!=null)group.Children.OfType<TextBlock>().Last().Text=label;
        AutomationProperties.SetName(b,label);
    }
    void PaintFocus(Button button){
        if(button==null || (button.Template!=template && button.Template!=textAction) || !button.IsLoaded)return;
        var edge=button.Template.FindName("focus",button) as Border;
        if(edge!=null)edge.BorderBrush=keyboardMode && button.IsKeyboardFocused?art.B(art.accent):null;
    }
    void InputMode(bool keyboard){
        if(keyboardMode==keyboard)return;
        keyboardMode=keyboard;
        PaintFocus(Keyboard.FocusedElement as Button);
    }
    void Hint(FrameworkElement element,string value){
        if(String.IsNullOrWhiteSpace(value)){element.ToolTip=null;return;}
        var existing=element.ToolTip as ToolTip;
        if(existing!=null && existing.Content as string==value)return;
        var tip=new ToolTip{Content=value,FontFamily=art.font,Foreground=art.B(art.ink),
            Background=art.B(art.light?"FFF9FB":"241C27"),BorderBrush=art.B(art.edge),
            FontSize=12.5,HasDropShadow=false,MaxWidth=295,Placement=System.Windows.Controls.Primitives.PlacementMode.Mouse,
            VerticalOffset=5,Template=tipTemplate};
        element.ToolTip=tip;
        ToolTipService.SetInitialShowDelay(element,680);
        ToolTipService.SetShowOnDisabled(element,true);
    }
    static readonly ControlTemplate tipTemplate=(ControlTemplate)XamlReader.Parse(@"
      <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ToolTip}'>
        <Border CornerRadius='10' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                BorderThickness='1' Padding='10,6'>
            <TextBlock Text='{TemplateBinding Content}' TextWrapping='Wrap' Foreground='{TemplateBinding Foreground}'/>
        </Border>
      </ControlTemplate>");
    void OnlyWhenCut(FrameworkElement owner,TextBlock text,string full){
        owner.ToolTipOpening+=(o,e)=>{
            var probe=Txt(text.Text,text.FontSize,null,text.FontWeight.ToOpenTypeWeight());
            probe.FontFamily=text.FontFamily;probe.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            if(probe.DesiredSize.Width<=text.ActualWidth+1)e.Handled=true;
        };
        Hint(owner,full);
    }
    static Grid Pair(FrameworkElement a,FrameworkElement b,double gap=8){
        var row=Columns(-1,gap,-1);Put(row,a);Put(row,b,2);return row;
    }
    internal static bool DragSurface(DependencyObject element){
        if(element==null)return false;
        while(element is Visual){
            if(element is System.Windows.Controls.Primitives.ButtonBase ||
               element is System.Windows.Controls.Primitives.ScrollBar ||
               element is System.Windows.Controls.Primitives.Thumb ||
               element is System.Windows.Controls.Primitives.TextBoxBase ||
               element is Slider || element is ComboBox || element is PasswordBox)return false;
            element=VisualTreeHelper.GetParent(element);
        }
        return element==null;
    }
    Button Support(string lead="Нужна помощь",string id="support"){
        const string address="https://t.me/Tylerye";
        bool settingsLink=id=="settingsContact";
        var intro=Txt(lead+(settingsLink?"":" —"),13,art.tone);
        var contact=Txt(settingsLink?"Напиши в Telegram":"напиши мне в Telegram",13,art.accent,600);
        var caption=Line(intro,Space(contact,5));
        caption.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        bool wrap=caption.DesiredSize.Width>panelWidth-44;
        if(wrap){
            caption.Orientation=Orientation.Vertical;
            Center(intro);Center(Space(contact,0,2));
        }
        var link=Btn(id,intro.Text+" "+contact.Text,caption,()=>{
            if(snapshotMode)return;
            try{using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address){UseShellExecute=true})){}}
            catch{MessageBox.Show("Напиши в Telegram\n@Tylerye","Codex Desk");}
        },wrap?46:30,0,false);
        link.Template=textAction;
        if(settingsLink)Hint(link,"@Tylerye");
        return Center(link);
    }
    void FitSurface(Size size){
        var bounds=new Rect(size);
        if(root.Clip==null || root.Clip.Bounds!=bounds)root.Clip=new RectangleGeometry(bounds,30,30);
    }
    void InitLayout(){
        Content=root;
        root.Background=Brushes.Transparent;
        root.MouseLeftButtonDown+=(o,e)=>{
            if(snapshotMode || installing || picker!=null || e.Handled || Mouse.Captured!=null ||
               e.ButtonState!=MouseButtonState.Pressed || !DragSurface(e.OriginalSource as DependencyObject))return;
            try{DragMove();}catch(InvalidOperationException){}
        };
        root.UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Ideal);
        stage.Margin=new Thickness(15,14,15,15);
        foreach(var h in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})
            stage.RowDefinitions.Add(new RowDefinition{Height=h});

        header.Focusable=foot.Focusable=false;
        Put(stage,header);Put(stage,viewport,0,1);Put(stage,feedback,0,2);Put(stage,foot,0,3);
        viewport.Content=middle;viewport.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        feedback.TextWrapping=TextWrapping.Wrap;feedback.TextAlignment=TextAlignment.Center;feedback.FontSize=12;
        feedback.Margin=new Thickness(6,7,6,1);feedback.MaxHeight=44;
        root.SizeChanged+=(o,e)=>FitSurface(root.RenderSize);
        ApplyArt();
    }
    void ApplyArt(){
        art=new Art(settings.theme);FontFamily=art.font;System.Windows.Documents.TextElement.SetFontFamily(root,art.font);feedback.Foreground=art.B(art.tone);
        if(backdrop!=null)root.Children.Remove(backdrop);
        backdrop=new Illustration((dc,w,h)=>(previewArt??art).Shell(dc,w,h));
        root.Children.Insert(0,backdrop);
        if(!root.Children.Contains(stage))root.Children.Add(stage);
        UpdateTaskbar();
    }
    void UpdatePin(){
        var b=controls["pin"];
        var icon=art.Icon(Topmost?"check":"pin",16);
        var label=Topmost?"Поверх окон":"Закрепить";
        b.Content=compact?(UIElement)Center(icon):Center(Line(Space(icon,0,0,5),Txt(label,12.3,null,500)));
        b.Background=Topmost?art.active:art.glass;
        Hint(b,compact?(Topmost?"Открепить окно":"Поверх окон"):null);
        AutomationProperties.SetName(b,label);
    }
    FrameworkElement Header(){
        bool home=state.page==Screen.Home||state.page==Screen.Welcome;
        string title=home?(demo && !snapshotMode?"Desk Демо":"Codex Desk"):state.page==Screen.Settings||state.page==Screen.Shortcut?"Настройки":
            state.page==Screen.Icons?"Значки":"Аккаунты";
        bool shortBack=!home && panelWidth<410;
        double first=home?32:shortBack?36:73;
        var row=Columns(first,-1,compact?35:113,compact?5:8,75);
        row.Height=36;row.Background=Brushes.Transparent;row.Margin=new Thickness(0,0,0,14);
        if(home){
            var logo=Put(row,Btn("logo","Настроить значки",Center(art.Logo(settings.marks[0],28)),OpenIcons,34,10,false));
            Hint(logo,"Значки");
        }else{
            var back=Put(row,Btn("back","Назад",shortBack?(UIElement)Center(art.Icon("back")):
                Center(Line(art.Icon("back",15),Txt("Назад",13,null,500))),()=>History(false),35,18));
            back.IsEnabled=!state.Locked || state.working==Operation.Add;
        }
        var heading=Put(row,Space(Txt(title,compact?16:home?18:16.5,null,600),home?8:7,0,3),1);
        heading.Name="PageHeading";
        heading.IsHitTestVisible=false;
        Put(row,Btn("pin","Закрепить",null,()=>{
            Topmost=!Topmost;settings.pin=Topmost;UpdatePin();SaveSoon();
        },35,18),2);UpdatePin();
        var actions=Columns(-1,-1);
        Hint(Put(actions,Btn("min","Свернуть",Center(art.Icon("min",17)),()=>{
            if(ShouldHide(tray!=null,exitRequested,installing,settings.minimizeToTaskbar))HideDesk();
            else WindowState=WindowState.Minimized;
        },32,16,false)),"Свернуть");
        string closeLabel=(!snapshotMode && !settings.exitOnClose)?"Скрыть в трей":"Выйти";
        Hint(Put(actions,Btn("exit",closeLabel,Center(art.Icon("close",17)),Close,32,16,false),1),closeLabel);
        Put(row,Glass(actions,18),4);return row;
    }
    internal void Draw(string focus=null){
        if(closed)return;
        UpdateTray();
        if(inTray)return;
        sortLayoutPending=false;
        DismissPicker(false);
        if(voiceTimer!=null)voiceTimer.Stop();
        if(downloading && !installing && state.page!=Screen.Settings && updateRequest!=null)updateRequest.Cancel();
        if(accountScroll!=null){
            if(focus==null && state.page==Screen.Accounts && keyboardMode)
                focus=controls.Where(p=>p.Value.IsKeyboardFocused).Select(p=>p.Key).FirstOrDefault();
            RememberList();
        }
        if(projectScroll!=null)homeOffset=projectScroll.VerticalOffset;
        StopMotion();controls.Clear();accountScroll=null;layout=null;projectScroll=null;readout=null;quotaHost=null;adviceHost=null;adviceStamp=null;
        // Do not retain a disconnected visual tree through a row, tooltip, or shortcut label.
        if(projects!=null)projects.SizeChanged-=AlignAfterLayout;
        projects=null;lens=null;rows.Clear();cards.Clear();badges.Clear();tags.Clear();bins.Clear();listNote=null;
        foldedRelease=releaseNote=null;
        setSwitch[0]=setSwitch[1]=null;voiceLabels[0]=voiceLabels[1]=null;
        markCards[0]=markCards[1]=null;captured=captureHint=null;
        middle.Children.Clear();foot.Child=null;viewport.ScrollToHome();
        widthLimit=previewWidth>0?previewWidth:placement==null?714:placement.AvailableWidth;
        heightLimit=previewHeight>0?previewHeight:placement==null?900:placement.AvailableHeight;
        panelWidth=Math.Min(widthLimit,state.page==Screen.Accounts && state.profiles.slots.Length>=2?714:414);
        root.Width=panelWidth;
        header.Child=Header();
        UIElement body;
        switch(state.page){
            case Screen.Welcome:body=Welcome();break;
            case Screen.Settings:body=Preferences();break;
            case Screen.Icons:body=IconsView();break;
            case Screen.Shortcut:body=ShortcutView();break;
            case Screen.Accounts:body=AccountList();break;
            case Screen.Confirm:case Screen.Error:body=Dialog();break;
            default:body=Home();break;
        }
        middle.Children.Add(body);
        ResumeVoiceStatus();
        ShowNotice();
        ResizePanel(accountScroll!=null);
        if(accountScroll!=null && focus==null)RestoreCardFocus();
        if(projectScroll!=null){projectScroll.ScrollToVerticalOffset(homeOffset);AlignLens(false);}
        Button dest;
        if(focus!=null && (keyboardMode || focus=="record") && controls.TryGetValue(focus,out dest) && dest.IsEnabled && !snapshotMode)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>{
                if(!closed && dest.IsVisible && dest.IsEnabled && IsActive)dest.Focus();
            }));
    }
    void ShowNotice(){
        feedback.Text=state.notice??"";
        feedback.Visibility=String.IsNullOrWhiteSpace(state.notice) || state.page==Screen.Accounts?Visibility.Collapsed:Visibility.Visible;
        if(feedback.Visibility==Visibility.Visible)Hint(feedback,feedback.Text);
    }
    void ResizePanel(bool restoreList=false){
        if(closed || inTray || WindowState==WindowState.Minimized)return;
        // A reused ScrollViewer can report the previous page until the next layout pass.
        // Measure the new content directly, even when the outer width has not changed.
        var contentSize=new Size(Math.Max(1,panelWidth-30),Double.PositiveInfinity);
        if(projectScroll!=null){
            // The ScrollViewer holds its last measured extent until the next dispatcher pass.
            // Measure the new rows themselves, so opening a branch can never shrink the window.
            var list=(StackPanel)projects.Children[1];
            list.Measure(contentSize);
            projectScroll.Height=Math.Min(350,Math.Ceiling(list.DesiredSize.Height));
            projectScroll.InvalidateMeasure();
        }
        // A quota refresh replaces a nested child before WPF invalidates the home stack.
        // Measure the stack now so this resize includes every new tariff card.
        if((projectScroll!=null || quotaHost!=null) && middle.Children.Count>0)middle.Children[0].InvalidateMeasure();
        header.InvalidateMeasure();middle.InvalidateMeasure();foot.InvalidateMeasure();
        header.Measure(contentSize);middle.Measure(contentSize);foot.Measure(contentSize);feedback.Measure(contentSize);
        double fixedHeight=29+header.DesiredSize.Height+foot.DesiredSize.Height+feedback.DesiredSize.Height;
        double desired=Math.Ceiling(fixedHeight+middle.DesiredSize.Height)+1;
        if(projectScroll!=null && desired>heightLimit){
            projectScroll.Height=Math.Min(projectScroll.Height,Math.Max(34,projectScroll.Height-(desired-heightLimit)-2));
            middle.Children[0].InvalidateMeasure();middle.InvalidateMeasure();middle.Measure(contentSize);
            desired=Math.Ceiling(fixedHeight+middle.DesiredSize.Height)+1;
        }
        double h=Math.Min(heightLimit,desired);
        // Updating Window.Width and Window.Height separately makes WPF resize the
        // transparent HWND twice at the old origin. Commit the final bounds in one call.
        var size=new Size(panelWidth,h);
        // SizeChanged runs after layout. Never expose the old narrow clip to the
        // layered window while committing the wider page (or vice versa).
        FitSurface(size);
        if(placement!=null){
            // Prepare the new page at its final size before the HWND changes.
            root.Measure(size);
            root.Arrange(new Rect(size));
            if(restoreList)RestoreList();
            placement.Place(panelWidth,h,state.page);
        }else{Width=panelWidth;Height=h;}
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        if(restoreList && placement==null)RestoreList();
    }
    internal Button Control(string key){return controls[key];}
    internal void Click(string key){
        var b=Control(key);
        if(b.IsEnabled)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
    }
}
}
