using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace HarnessPanel {
partial class Pulse {
    Grid picker;
    Art previewArt;
    TextBox colorInput;
    void PreviewTheme(string origin,string value){
        if(origin!="primary" && origin!="shine")return;
        var draft=settings.theme.Copy();
        if(origin=="primary")draft.primary=value;else draft.shine=value;
        previewArt=new Art(draft);
        backdrop.InvalidateVisual();
    }
    string pickerOrigin;
    void DismissPicker(bool focus){
        if(picker==null)return;
        colorInput=null;
        if(previewArt!=null){previewArt=null;backdrop.InvalidateVisual();}
        root.Children.Remove(picker);picker=null;
        stage.IsEnabled=true;
        foreach(string id in controls.Keys.Where(k=>k.StartsWith("pick:")).ToList())controls.Remove(id);
        Button origin;
        if(focus && keyboardMode && controls.TryGetValue(pickerOrigin,out origin) && IsActive)origin.Focus();
        pickerOrigin=null;
        if(sortLayoutPending){
            sortLayoutPending=false;
            if(!closed && !inTray && state.page==Screen.Accounts && state.identity.Connected)
                Draw(focus?"sort":null);
        }
    }
    void ShowPicker(string origin,FrameworkElement content,double width,FrameworkElement initial,bool centered){
        DismissPicker(false);
        var anchor=controls[origin];pickerOrigin=origin;
        var p=anchor.TranslatePoint(new Point(0,0),root);
        picker=new Grid{Background=art.B(centered?"65060710":"19050711")};
        var box=Glass(content,17,centered?14:6);
        box.Width=Math.Min(width,Math.Max(1,Width-26));
        box.Background=art.light?Art.Gradient(72,"FFFBFC","F8F1F4"):Art.Gradient(68,
            Art.Blend(art.main,"241D28",.045),"18151F","211C26");
        box.BorderBrush=art.B(art.light?"48261A27":"54FFFFFE");
        box.HorizontalAlignment=HorizontalAlignment.Left;box.VerticalAlignment=VerticalAlignment.Top;
        box.Measure(new Size(box.Width,Double.PositiveInfinity));
        double h=box.DesiredSize.Height;
        double x=centered?(Width-box.Width)/2:Math.Max(12,Math.Min(Width-box.Width-12,p.X+anchor.ActualWidth-box.Width));
        double y=centered?(Height-h)/2:p.Y+anchor.ActualHeight+5;
        if(!centered && y+h>Height-12)y=p.Y-h-5;
        box.Margin=new Thickness(Math.Round(x),Math.Round(Math.Max(10,Math.Min(Height-h-10,y))),0,0);
        if(h>Height-20){
            var inner=Scroller();box.Child=null;inner.Content=content;box.Child=inner;box.MaxHeight=Height-20;
        }
        Put(picker,box);
        picker.PreviewMouseDown+=(o,e)=>{
            if(!box.IsMouseOver){e.Handled=true;DismissPicker(true);}
        };
        KeyboardNavigation.SetTabNavigation(picker,KeyboardNavigationMode.Cycle);
        stage.IsEnabled=false;root.Children.Add(picker);root.UpdateLayout();
        if(IsActive && !snapshotMode)initial.Focus();
    }
    void ShowFonts(){
        var choices=Stack();
        int selected=settings.theme.font;
        for(int i=0;i<DeskSettings.Faces.Length;i++){
            int index=i;
            var line=Columns(-1,24);
            var label=Put(line,Txt(DeskSettings.Faces[i],14.5,null,i==selected?600:400));
            label.FontFamily=Art.Family(i);
            if(i==selected)Put(line,art.Icon("check",17,art.accent),1);
            var button=Btn("pick:"+i,DeskSettings.Faces[i],Space(line,12,0,5),()=>{
                DismissPicker(true);
                if(settings.theme.font==index)return;
                settings.theme.font=index;SaveTheme("font");
            },36,11,false);
            if(i==selected)button.Background=art.active;
            button.PreviewKeyDown+=(o,e)=>{
                int to=index;
                if(e.Key==Key.Down)to=(index+1)%4;
                else if(e.Key==Key.Up)to=(index+3)%4;
                else if(e.Key==Key.Home)to=0;
                else if(e.Key==Key.End)to=3;else return;
                e.Handled=true;controls["pick:"+to].Focus();
            };
            choices.Children.Add(button);
        }
        ShowPicker("font",choices,192,controls["pick:"+selected],false);
    }
    void ShowColor(string origin,string title,string initial,Action<string> changed){
        string value=initial;
        var preview=new Border{Background=art.B(initial),BorderBrush=art.outline,BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(10),Width=38,Height=34};
        var hex=new TextBox{Text=initial,MaxLength=7,FontSize=14,Foreground=art.B(art.ink),Background=Brushes.Transparent,
            BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,CaretBrush=art.B(art.ink)};
        AutomationProperties.SetName(hex,"Цвет HEX");
        var digits=Columns(17,-1);Put(digits,Txt("#",15,art.dim));Put(digits,hex,1);
        var fields=Columns(38,9,-1);Put(fields,preview);Put(fields,Glass(Space(digits,11,0,8),10),2);
        var apply=ActionButton("pick:apply","Готово",()=>{
            if(!DeskSettings.Hex(value))return;
            DismissPicker(true);changed(value);
        },null,true,36);
        var cancel=ActionButton("pick:cancel","Отмена",()=>DismissPicker(true),null,false,36);
        bool theme=origin=="primary" || origin=="shine";
        var strip=theme?new Border{Height=10,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,0,10)}:null;
        var plane=new Grid{Height=126,Cursor=Cursors.Cross};
        var hue=new Grid{Height=16,Cursor=Cursors.Hand};
        var marker=new Border{BorderBrush=Brushes.White,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(7),
            Width=14,Height=14,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Child=new Border{CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=art.B("80000000")}};
        var handle=new Border{Width=7,Height=16,BorderBrush=Brushes.White,BorderThickness=new Thickness(2),
            CornerRadius=new CornerRadius(4),HorizontalAlignment=HorizontalAlignment.Left};
        var tint=Put(plane,new Border{CornerRadius=new CornerRadius(11)});
        Put(plane,new Border{CornerRadius=new CornerRadius(11),Background=Art.Gradient(90,"00000000","FF000000")});
        Put(plane,marker);
        Put(hue,new Border{CornerRadius=new CornerRadius(7),Background=Art.Gradient(0,"FF0000","FFFF00","00FF00","00FFFF","0000FF","FF00FF","FF0000")});
        Put(hue,handle);
        double angle=0,sat=0,brightness=0;
        bool editing=false;
        Action render=()=>{
            tint.Background=Art.Gradient(0,"FFFFFF",Hsv(angle,1,1));
            marker.RenderTransform=new TranslateTransform(Math.Max(0,plane.ActualWidth-14)*sat,(1-brightness)*112);
            handle.RenderTransform=new TranslateTransform(Math.Max(0,hue.ActualWidth-7)*angle/360,0);
            if(DeskSettings.Hex(value)){
                preview.Background=new SolidColorBrush(Art.ColorOf(value));
                if(theme && colorInput==hex){
                    PreviewTheme(origin,value);
                    strip.Background=Art.Gradient(0,previewArt.main,previewArt.shine);
                    apply.Background=Art.Gradient(60,Art.Blend(previewArt.main,"101326",.65),Art.Blend(previewArt.shine,"101326",.45));
                }
            }
            apply.IsEnabled=DeskSettings.Hex(value);
            apply.Opacity=apply.IsEnabled?1:.48;
        };
        Action fromText=()=>{
            value=hex.Text.Trim().TrimStart('#').ToUpperInvariant();
            if(DeskSettings.Hex(value)){
                var rgb=Art.ColorOf(value);
                int max=Math.Max(rgb.R,Math.Max(rgb.G,rgb.B)),min=Math.Min(rgb.R,Math.Min(rgb.G,rgb.B));
                if(max!=min)angle=System.Drawing.Color.FromArgb(rgb.R,rgb.G,rgb.B).GetHue();
                sat=max==0?0:(max-min)/(double)max;brightness=max/255.0;
            }
            render();
        };
        hex.TextChanged+=(o,e)=>{if(!editing)fromText();};
        hex.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(apply.IsEnabled)Click("pick:apply");}};
        foreach(var field in new[]{plane,hue}){
            var target=field;
            Action<Point> move=pt=>{
                double x=Math.Max(0,Math.Min(1,pt.X/Math.Max(1,target.ActualWidth)));
                if(target==hue)angle=360*x;
                else{sat=x;brightness=1-Math.Max(0,Math.Min(1,pt.Y/126));}
                editing=true;value=hex.Text=Hsv(angle,sat,brightness);editing=false;render();
            };
            target.MouseLeftButtonDown+=(o,e)=>{target.CaptureMouse();move(e.GetPosition(target));e.Handled=true;};
            target.MouseMove+=(o,e)=>{if(target.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed)move(e.GetPosition(target));};
            target.MouseLeftButtonUp+=(o,e)=>{target.ReleaseMouseCapture();e.Handled=true;};
        }
        ShowPicker(origin,Stack(Space(Txt(title=="Свой"?"Цвет значка":title,16,null,600),1,0,0,11),
            strip,plane,Space(hue,0,11,0,12),fields,Space(Pair(cancel,apply),0,12)),300,hex,true);
        colorInput=hex;
        if(theme)picker.Background=art.B("26040A17");
        fromText();hex.SelectAll();
    }
    internal static string Hsv(double hue,double s,double v){
        double h=(hue%360)/60,c=v*s,x=c*(1-Math.Abs(h%2-1)),m=v-c;
        double r=h<1||h>=5?c:h<2||h>=4?x:0;
        double g=h<1?x:h<3?c:h<4?x:0;
        double b=h<2?0:h<3?x:h<5?c:x;
        return String.Format("{0:X2}{1:X2}{2:X2}",(int)Math.Round((r+m)*255),(int)Math.Round((g+m)*255),(int)Math.Round((b+m)*255));
    }
}
}
