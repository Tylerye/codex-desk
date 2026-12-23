using System;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Markup;

namespace HarnessPanel {
sealed class Illustration:FrameworkElement {
    readonly Action<DrawingContext,double,double> draw;
    public Illustration(Action<DrawingContext,double,double> render){draw=render;IsHitTestVisible=false;}
    protected override void OnRender(DrawingContext context){draw(context,ActualWidth,ActualHeight);}
}
sealed class Art {
    internal static readonly CultureInfo Ru=CultureInfo.GetCultureInfo("ru-RU");
    internal static readonly string[,] Colors={{"FA0736","FF725F"},{"F35C12","FFCC75"},{"009778","83F7C5"},{"697083","E4E1EA"},{"FA0736","FF725F"},{"090909","282828"},{"20212A","4C568A"},{"557AFA","4CDECA"}};
    readonly Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
    static readonly Dictionary<string,Geometry> paths=new Dictionary<string,Geometry>();
    internal readonly string main,shine,ink,tone,dim,accent,edge,wine,film;
    internal readonly bool light,north;
    internal readonly FontFamily font;
    internal readonly Brush glass,outline,active,band;
    static FontFamily Onest(){return new FontFamily(new Uri(AppDomain.CurrentDomain.BaseDirectory),"./Onest/#Onest");}
    internal static FontFamily Family(int index){
        return index==0?Onest():new FontFamily(DeskSettings.Faces[index]+", Segoe UI");
    }
    internal Art(Appearance t){
        main=t.palette==4?t.primary:Colors[t.palette,0];shine=t.palette==4?t.shine:Colors[t.palette,1];
        light=t.light;north=t.palette==7;
        font=Family(t.font);
        ink=light?"231318":"FFFAFB";tone=light?"493638":"E1D3D9";dim=light?"5A4347":"D1BDC7";
        film=light?"A9FFFFFF":"19FFFFFF";edge=light?"56392E3A":"48FFF4FA";
        wine=Blend(main,"13000B",.37);
        accent=light?Blend(main,"210316",.36):Blend(main,"FFFFFF",.21);
        if(north){
            ink=light?"132844":"F1F6FF";tone=light?"405777":"C1CDE3";
            dim=light?"4C607D":"AFBED6";accent=light?"145E78":"83EAD8";
            edge=light?"50304B71":"43CCDFFF";film=light?"BCFFFFFF":"172236";
            wine=light?"235892":"213C74";
        }
        string visible=Light(main)<54 && !light?Blend(main,"FFFFFF",.54):main;
        string end=Light(shine)<54 && !light?Blend(shine,"FFFFFF",.36):shine;
        if(light && Light(main)>202)visible=Blend(main,"220015",.66);
        band=Gradient(4,visible,visible,end);
        if(!light && t.palette==5)band=Gradient(4,"E4E6EC","FAFBFF","CFD5E1");
        glass=light?Gradient(75,"CCFFFFFF","84FFFFFF","57FFF9FB"):Gradient(82,"36FFFFFF","1CFFFFFF","12F0E8EF","2BD7CBDB");
        active=light?Gradient(75,"6C"+shine,"45"+main,"A7FFFFFF"):Gradient(75,"64"+main,"42"+wine,"25"+shine);
        if(north){
            glass=light?Gradient(80,"DCFFFFFF","93F9FCFF"):Gradient(78,"CB1F2E48","B21D2940");
            active=light?Gradient(70,"CBC1E4FC","B9C1EEE9"):Gradient(75,"CF29487A","CF21515B");
        }
        outline=B(light?(north?"65406083":"634B3746"):(north?"62CFDFFF":"61FFF4FA"));
    }
    internal static Color ColorOf(string s){return (Color)ColorConverter.ConvertFromString("#"+s);}
    internal static int Light(string s){var c=ColorOf(s);return (int)(c.R*.2126+c.G*.7152+c.B*.0722);}
    internal static string Blend(string a,string b,double w){
        var x=ColorOf(a);var y=ColorOf(b);
        return Color.FromRgb((byte)(x.R*w+y.R*(1-w)),(byte)(x.G*w+y.G*(1-w)),(byte)(x.B*w+y.B*(1-w))).ToString().Substring(3);
    }
    internal Brush B(string hex){
        Brush b;
        if(!brushes.TryGetValue(hex,out b)){b=new SolidColorBrush(ColorOf(hex));b.Freeze();brushes.Add(hex,b);}
        return b;
    }
    internal static LinearGradientBrush Gradient(double angle,params string[] colors){
        var g=new LinearGradientBrush(ColorOf(colors[0]),ColorOf(colors[colors.Length-1]),angle);
        for(int i=1;i<colors.Length-1;i++)g.GradientStops.Add(new GradientStop(ColorOf(colors[i]),(double)i/(colors.Length-1)));
        g.Freeze();return g;
    }
    static Pen Line(Brush b,double w){return new Pen(b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};}
    static Geometry G(string path){
        Geometry g;
        if(!paths.TryGetValue(path,out g)){g=Geometry.Parse(path);g.Freeze();paths.Add(path,g);}
        return g;
    }
    internal static string Number(long? value){
        if(!value.HasValue)return "—";
        return value<1000?value.ToString():((double)value/1000).ToString("0.#",Ru)+"К";
    }
    internal static string Until(DateTime? reset,DateTime now,bool shortForm=false){
        if(!reset.HasValue)return shortForm?"—":"Нет данных";
        var left=reset.Value.ToUniversalTime()-now.ToUniversalTime();
        if(left<=TimeSpan.Zero)return shortForm?"Ожидаем":"Ждем обновления";
        long m=(long)Math.Ceiling(left.TotalMinutes);
        string text=m<60?m+" мин":m<1440?m/60+" ч"+(m%60==0?"":" "+m%60+" мин"):
            m/1440+" д"+(m/60%24==0?"":" "+m/60%24+" ч");
        return shortForm?text:"Через "+text;
    }
    internal static string ExactReset(DateTime? reset){
        return reset.HasValue?"Сброс "+reset.Value.ToLocalTime().ToString("d MMMM yyyy, HH:mm",Ru):null;
    }
    internal static string ResetLabel(DateTime? reset,DateTime localNow,bool compact=false){
        if(!reset.HasValue)return "Нет данных";
        var t=reset.Value.ToLocalTime();
        if(t<=localNow)return "Ждем обновления";
        string time=t.ToString("HH:mm");
        string day=t.Date==localNow.Date?"сегодня":t.Date==localNow.Date.AddDays(1)?"завтра":t.ToString("d MMM",Ru).TrimEnd('.');
        return compact?(t.Date==localNow.Date?"до":day)+" "+time:"Сброс "+day+" в "+time;
    }
    static void Glow(DrawingContext d,double x,double y,double r,string c,string color){
        var b=new RadialGradientBrush(ColorOf(c+color),ColorOf("00"+color));
        d.DrawEllipse(b,null,new Point(x,y),r,r);
    }
    void NorthernSky(DrawingContext d,double w,double h){
        d.DrawRectangle(light?Gradient(75,"F1F7FF","EBF3FC","F8FAFF"):Gradient(76,"0D172B","0B1221","10182B"),null,new Rect(0,0,w,h));
        Glow(d,w*.84,0,290,light?"36":"7D","3564E8");
        Glow(d,0,h,240,light?"27":"4E","5544EC");
        Glow(d,w,h*.86,260,light?"20":"31","18B8BB");
        Wave(d,w);
    }
    internal void Shell(DrawingContext d,double w,double h){
        if(north)NorthernSky(d,w,h);
        else LegacyShell(d,w,h);
        if(w>2 && h>2)d.DrawRoundedRectangle(null,Line(B(light?"44312640":"62FFFFFF"),1),
            new Rect(.5,.5,w-1,h-1),29.5,29.5);
    }
    void LegacyShell(DrawingContext d,double w,double h){
        var rect=new Rect(0,0,w,h);
        d.DrawRectangle(Gradient(72,light?"FFF9FA":"101016",light?"FFF5F6":"0A0911",light?"FBEFF1":"110B12"),null,rect);
        // A continuous, low-contrast sweep across the account grid instead of isolated corner spots.
        if(w>550){
            string baseColor=light?"FFF7FA":"17151E";
            string warm=Blend(main,baseColor,light?.075:.125);
            string center=Blend(shine,baseColor,light?.057:.09);
            d.DrawRectangle(Gradient(29,warm,baseColor,center,warm,baseColor),null,rect);
            d.PushTransform(new ScaleTransform(w/714.0,h/520.0));
            var sweep=Gradient(46,"00"+main,(light?"16":"28")+main,(light?"20":"39")+shine,"00"+main);
            d.DrawGeometry(sweep,null,G("M-50 416 C167 331 236 390 398 278 S589 12 770 66 L800 170 C646 92 555 273 390 359 S137 410 -50 559Z"));
            d.DrawGeometry(null,Line(Gradient(-17,"00"+main,"2A"+shine,"22"+main,"00"+shine),1.4),
                G("M-50 436 C174 350 248 392 408 278 S598 18 756 74"));
            d.Pop();
        }
        Glow(d,-15,h+20,Math.Min(w>550?360:274,h*.65),light?"40":w>550?"88":"B4",main);
        Glow(d,w+45,h+16,186,light?"2A":"3B",main);
        Wave(d,w);
    }
    void Wave(DrawingContext d,double w){
        d.PushTransform(new TranslateTransform(w-426,-5));
        d.PushOpacity(light?(north?.28:.38):north?(w>550?.34:.47):w>550?.58:.85);
        var mask=new LinearGradientBrush(new GradientStopCollection{
            new GradientStop(ColorOf("63FFFFFF"),0),new GradientStop(System.Windows.Media.Colors.White,.26),
            new GradientStop(ColorOf("E5FFFFFF"),.47),new GradientStop(System.Windows.Media.Colors.Transparent,.82)
        },new Point(0,0),new Point(0,410)){MappingMode=BrushMappingMode.Absolute};
        d.PushOpacityMask(mask);
        Glow(d,363,108,216,north?"7B":"CA",main);Glow(d,367,91,109,north?"65":"C9",shine);
        d.DrawGeometry(Gradient(55,"00"+main,"66"+shine,main,wine),null,G("M155 -27 C282 -6 190 96 343 142 Q416 164 463 250 L468 -35Z"));
        d.DrawGeometry(Gradient(110,"99"+wine,main,"D6"+wine,"00"+main),null,G("M229 -22 C260 108 390 29 457 164 L447 -33Z"));
        d.DrawGeometry(Gradient(-39,"00"+main,"27"+main,"EA"+main,wine,main),null,G("M86 250 C249 215 317 185 354 76 Q380 0 442 -21 L457 320 L120 330Z"));
        d.DrawGeometry(Gradient(-30,"00"+wine,"87"+wine,"E7"+wine),null,G("M-9 277 C222 251 340 185 393 80 Q409 47 455 57 L455 385H-15Z"));
        var rim=Gradient(-35,"00"+main,"22"+main,shine,"FFF1DF",shine);
        var glint=Gradient(0,"00"+wine,"7B"+shine,"DAFFF3F2","23"+shine);
        d.DrawGeometry(null,Line(rim,2.7),G("M91 249 C251 216 317 185 354 76 Q380 0 442 -21"));
        d.DrawGeometry(null,Line(glint,1.25),G("M205 219 C366 159 317 71 440 52"));
        d.DrawGeometry(null,Line(glint,1.1),G("M209 -26 C231 89 360 51 439 179"));
        d.PushOpacity(.5);
        d.DrawGeometry(null,Line(rim,.8),G("M147 236 C295 182 302 139 331 73 Q363 2 410 -22 M157 235 C288 187 314 133 336 74 Q365 1 418 -21 M156 237 C289 192 316 138 342 74 Q371 1 427 -21"));
        d.Pop();d.Pop();d.Pop();d.Pop();
    }
    internal void Hero(DrawingContext d,double w,double h,Mark logo){
        double k=Math.Min(w/344,h/146);
        d.PushTransform(new TranslateTransform((w-344*k)/2,0));d.PushTransform(new ScaleTransform(k,k));
        Glow(d,170,75,93,"61",main);
        d.PushTransform(new RotateTransform(-14,172,70));
        var ring=Gradient(0,"00"+main,shine,"FFFFFF",main,"00"+main);
        d.DrawEllipse(null,Line(ring,1),new Point(172,70),141,37);
        d.PushOpacity(.4);d.DrawEllipse(null,Line(ring,1),new Point(172,70),161,51);d.Pop();d.Pop();
        var tile=Gradient(60,shine,main,wine);
        d.PushTransform(new RotateTransform(10,188,67));
        d.DrawRoundedRectangle(tile,Line(outline,1.2),new Rect(129,21,128,85),17,17);
        d.DrawLine(Line(B("75FFFFFF"),3),new Point(144,35),new Point(215,35));d.Pop();
        d.PushTransform(new RotateTransform(-7,158,72));
        d.DrawRoundedRectangle(Gradient(70,"6A5361","342530","1C151F"),Line(outline,1.45),new Rect(91,29,132,87),17,17);
        d.DrawLine(Line(B("22FFFFFF"),1),new Point(94,52),new Point(221,52));
        for(int i=0;i<3;i++)d.DrawEllipse(B("98FFFFFF"),null,new Point(106+i*8,41),2,2);
        d.DrawEllipse(null,Line(B("29FFFFFF"),4.5),new Point(124,83),17,17);
        d.DrawGeometry(null,Line(tile,4.5),G("M124 66a17 17 0 1 1-15 25"));
        d.DrawGeometry(null,Line(B("DEFFFFFF"),5),G("M155 72H198"));
        d.DrawGeometry(null,Line(B("55FFFFFF"),3.2),G("M155 83H192 M155 94H179"));d.Pop();
        d.PushTransform(new RotateTransform(6,222,97));
        d.PushTransform(new TranslateTransform(196,72));DrawMark(d,logo,53);d.Pop();
        d.Pop();d.Pop();d.Pop();
    }
    internal FrameworkElement Icon(string name,double size=18,string color=null){
        return new Illustration((d,w,h)=>{
            d.PushTransform(new ScaleTransform(w/24,h/24));
            d.DrawGeometry(null,Line(B(color??ink),1.9),G(Icons[name]));d.Pop();
        }){Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
    }
    internal static readonly Dictionary<string,string> Icons=new Dictionary<string,string>{
        {"down","M5 9l7 7 7-7"},
        {"shield","M12 2L21 5V11C21 16 17 20 12 22 7 20 3 16 3 11V5ZM8 12L11 15 16 9"},
        {"trash","M3 6 H21 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17"},
        {"keyboard","M4 5 H20 Q22 5 22 7 V17 Q22 19 20 19 H4 Q2 19 2 17 V7 Q2 5 4 5 M6 9 H6.2 M10 9 H10.2 M14 9 H14.2 M18 9 H18.2 M6 12 H6.2 M10 12 H10.2 M14 12 H14.2 M18 12 H18.2 M9 15 H15"},
        {"layers","M12 3 2 8l10 5 10-5-10-5ZM2 12l10 5 10-5M2 16l10 5 10-5"},
        {"pipette","M12 6l6 6 M14 7l4-4a2 2 0 0 1 3 3l-4 4 M13 8L4 17l-1 4 4-1 9-9"},
        {"edit","M4 16L15 5l4 4L8 20l-5 1 1-5Z M14 6l2-2a2.8 2.8 0 0 1 4 4l-2 2"},
        {"pin","m14 3 7 7-3 1-4 4-1 5-9-9 5-1 4-4 1-3ZM3 21l5-5"},
        {"check","m4 12 5 5L20 6"},
        {"back","m15 5-7 7 7 7"},
        {"right","m9 5 7 7-7 7"},
        {"min","M4 12h16"},
        {"close","M5 5l14 14M19 5 5 19"},
        {"gear","M12 2h1.2c.8 0 1.3.5 1.5 1.3l.3 1.3 2 1.1 1.3-.4c.8-.3 1.5 0 1.9.7l1.2 2.1c.4.7.3 1.4-.3 2l-1 .9v2l1 .9c.6.6.7 1.3.3 2L20.2 18c-.4.7-1.1 1-1.9.7l-1.3-.4-2 1.1-.3 1.3c-.2.8-.7 1.3-1.5 1.3h-2.4c-.8 0-1.3-.5-1.5-1.3L9 19.4l-2-1.1-1.3.4c-.8.3-1.5 0-1.9-.7l-1.2-2.1c-.4-.7-.3-1.4.3-2l1-.9v-2l-1-.9c-.6-.6-.7-1.3-.3-2L3.8 6c.4-.7 1.1-1 1.9-.7l1.3.4 2-1.1.3-1.3c.2-.8.7-1.3 1.5-1.3ZM15.6 12a3.6 3.6 0 1 1-7.2 0 3.6 3.6 0 1 1 7.2 0"},
        {"folder","M3 6a2 2 0 0 1 2-2h5l2 3h7a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6ZM3 10h18"},
        {"chat","M21 14a4 4 0 0 1-4 4H9l-6 4V7a4 4 0 0 1 4-4h10a4 4 0 0 1 4 4Z"},
        {"people","M16 7.5a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM4 20c0-4 4-6 8-6s8 2 8 6q0 1-8 1t-8-1Z"},
        {"plus","M12 4v16M4 12h16"},
        {"refresh","M20 10A8 8 0 1 0 19 17M20 4v6h-6"},
        {"adjust","M4 7h6m4 0h6M4 17h10m4 0h2M14 7a2 2 0 1 1-4 0 2 2 0 1 1 4 0ZM18 17a2 2 0 1 1-4 0 2 2 0 1 1 4 0Z"}
    };
    const string CodexMark="M16.0005 13.5992C16.4972 13.5995 16.9007 14.0029 16.9009 14.4996C16.9009 14.9965 16.4974 15.3997 16.0005 15.4H13.0005C12.5035 15.4 12.1002 14.9967 12.1002 14.4996C12.1004 14.0027 12.5036 13.5992 13.0005 13.5992H16.0005Z M8.03765 8.72811C8.46377 8.47284 9.01638 8.61074 9.27203 9.03671L10.6177 11.2789C10.8836 11.7221 10.8834 12.277 10.6177 12.7203L9.27203 14.9625C9.01633 15.3887 8.46385 15.5267 8.03765 15.2711C7.61143 15.0153 7.47333 14.4629 7.72906 14.0367L8.95074 11.9996L7.72906 9.96249C7.47341 9.53628 7.61146 8.98382 8.03765 8.72811Z M9.3316 2.03768C11.1644 1.54688 13.0268 2.04668 14.356 3.20174C16.0859 2.86512 17.9511 3.36418 19.2935 4.70663C20.6356 6.04882 21.1326 7.91288 20.7964 9.64217C21.9527 10.9716 22.4534 12.8349 21.9625 14.6685C21.4711 16.5025 20.1051 17.8657 18.439 18.439C17.8658 20.1047 16.503 21.47 14.6695 21.9615C12.8356 22.4528 10.9727 21.9519 9.64312 20.7955C7.91371 21.1319 6.04993 20.635 4.70757 19.2926C3.36558 17.9505 2.86659 16.0866 3.20269 14.357C2.04693 13.0273 1.54757 11.1638 2.03863 9.33065C2.52997 7.49759 3.89436 6.13282 5.56011 5.55917C6.13382 3.8935 7.49837 2.52891 9.3316 2.03768ZM13.2623 4.63534C12.3606 3.80149 11.067 3.4361 9.79742 3.77596C8.52745 4.11626 7.58924 5.0796 7.22515 6.25253C7.08145 6.71575 6.71753 7.07928 6.25445 7.22323C5.08133 7.58702 4.11844 8.52622 3.77789 9.79647C3.43759 11.0667 3.80148 12.3606 4.63531 13.2623C4.96467 13.6184 5.09776 14.1154 4.99078 14.5885C4.71939 15.7864 5.05109 17.0891 5.98101 18.0191C6.91085 18.949 8.21345 19.2801 9.41168 19.0084L9.58941 18.9791C9.94695 18.9432 10.3065 19.0397 10.5982 19.2496L10.7378 19.3639L10.9117 19.5142C11.8015 20.2407 13.0127 20.5413 14.2037 20.2223C15.4733 19.8818 16.4111 18.9191 16.775 17.7457C16.9189 17.2824 17.2832 16.9186 17.7466 16.775L17.9634 16.6998C19.0376 16.2923 19.9051 15.3936 20.2242 14.2027C20.5641 12.9328 20.1989 11.6385 19.3648 10.7369C19.0353 10.3806 18.9021 9.88399 19.0093 9.41073L19.0533 9.18514C19.2372 8.0514 18.8917 6.85176 18.0201 5.98006C17.0901 5.05003 15.7865 4.71826 14.5884 4.98983C14.1153 5.09712 13.6186 4.96467 13.2623 4.63534Z";
    internal Brush MarkPaint(Mark m){
        if(!m.fill)return B(ink);
        var color=m.own?m.color:main;
        var tint=m.own?Blend(color,"FFFFFF",.67):shine;
        if(!m.own && light){
            color=Blend(color,"FFFFFF",.86);tint=Blend(tint,"FFFFFF",.80);
        }
        return !m.own && !light && main=="FA0736" && shine=="FF725F"?Gradient(60,"FF6575","EF173D","B20330"):
            Gradient(60,tint,color,Blend(color,"0F1016",.70));
    }
    internal void DrawMark(DrawingContext d,Mark m,double size){
        d.PushTransform(new ScaleTransform(size/28,size/28));
        var color=m.own?m.color:main;
        if(m.fill){
            d.DrawRoundedRectangle(MarkPaint(m),Line(B("62FFF4FF"),.85),new Rect(.5,.5,27,27),8,8);
        }
        var fg=m.fill?(Light(light && !m.own?Blend(color,"FFFFFF",.86):color)>182?B("211720"):Brushes.White):B(ink);
        if(m.shape==1)d.DrawGeometry(null,Line(fg,2.3),G("M7 9L12 14L7 19M14 19H21"));
        else{
            d.PushTransform(new TranslateTransform(2,2));
            d.PushTransform(new ScaleTransform(m.shape==0?.94:.79,m.shape==0?.94:.79,12,12));
            if(m.shape==0)d.DrawGeometry(fg,null,G(CodexMark));
            else for(int i=0;i<6;i++){
                d.PushTransform(new RotateTransform(i*60,12,12));
                d.DrawGeometry(null,Line(fg,1.7),G("M8.97 10.25v7l4.88 2.82a5.4 5.4 0 0 0 7.57-6.96"));d.Pop();
            }
            d.Pop();d.Pop();
        }
        d.Pop();
    }
    internal Illustration Logo(Mark m,double size){
        return new Illustration((d,w,h)=>DrawMark(d,m,Math.Min(w,h))){Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
    }
    internal Illustration Meter(double? fraction){
        return new Illustration((d,w,h)=>{
            d.DrawRoundedRectangle(B(edge),null,new Rect(0,0,w,h),h/2,h/2);
            if(fraction>0)d.DrawRectangle(band,null,new Rect(0,0,Math.Min(1,fraction.Value)*w,h));
        }){Height=5,VerticalAlignment=VerticalAlignment.Center};
    }
    internal Illustration Dial(int? percent){
        return new Illustration((d,w,h)=>{
            double k=w/100;
            d.PushTransform(new ScaleTransform(k,k));
            var center=new Point(50,50);
            d.DrawEllipse(null,new Pen(B(edge),5),center,43,43);
            var pen=new Pen(band,5);
            if(percent==100)d.DrawEllipse(null,pen,center,43,43);
            else if(percent>0){
                double angle=percent.Value*Math.PI/50;
                var arc=new StreamGeometry();
                using(var ctx=arc.Open()){
                    ctx.BeginFigure(new Point(50,7),false,false);
                    ctx.ArcTo(new Point(50+43*Math.Sin(angle),50-43*Math.Cos(angle)),new Size(43,43),0,angle>Math.PI,SweepDirection.Clockwise,true,false);
                }
                d.DrawGeometry(null,pen,arc);
            }
            for(int i=0;i<60;i++){
                double a=i*Math.PI/30;
                d.DrawEllipse(B("88"+tone),null,new Point(50+48.5*Math.Cos(a),50+48.5*Math.Sin(a)),.8,.8);
            }
            d.Pop();
        });
    }
}
}
