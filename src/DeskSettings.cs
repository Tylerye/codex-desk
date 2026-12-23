using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Input;

namespace HarnessPanel {
[DataContract] sealed class Mark {
    [DataMember] public int shape=1;
    [DataMember] public bool fill=true,own;
    [DataMember] public string color="EF173D";
    public bool Valid(){return shape>=0 && shape<=2 && DeskSettings.Hex(color);}
    public Mark Copy(){return (Mark)MemberwiseClone();}
}
[DataContract] sealed class Appearance {
    [DataMember] public int palette,font;
    [DataMember] public bool light;
    [DataMember] public string primary="FA0736",shine="FF725F";
    public bool Valid(){return palette>=0 && palette<Art.Colors.GetLength(0) && font>=0 && font<4 && DeskSettings.Hex(primary) && DeskSettings.Hex(shine);}
    public Appearance Copy(){return (Appearance)MemberwiseClone();}
}
[DataContract] sealed class SavedTheme {
    [DataMember(IsRequired=true)] public Appearance appearance;
    [DataMember(IsRequired=true)] public Mark[] icons;
    internal bool Valid(){
        return appearance!=null && appearance.Valid() && icons!=null && icons.Length==2 && icons.All(i=>i!=null && i.Valid());
    }
    internal void Apply(DeskSettings settings){
        settings.theme=appearance.Copy();
        settings.marks=icons.Select(i=>i.Copy()).ToArray();
    }
}
[DataContract] sealed class ThemeLibrary {
    [DataMember(IsRequired=true)] public int version=1;
    [DataMember(IsRequired=true)] public SavedTheme[] slots=new SavedTheme[5];
    byte[] original;
    string path;
    internal bool unreadable;
    internal static ThemeLibrary Load(string settingsPath){
        if(settingsPath==null)return new ThemeLibrary();
        try{
            var path=Path.Combine(Path.GetDirectoryName(settingsPath),"themes-v1.json");
            var bytes=DeskSettings.ReadBytes(path);
            if(bytes==null)return new ThemeLibrary{path=path};
            if(bytes.Length>32768)throw new IOException();
            using(var data=new MemoryStream(bytes,false)){
                var saved=(ThemeLibrary)new DataContractJsonSerializer(typeof(ThemeLibrary)).ReadObject(data);
                if(saved==null || saved.version!=1 || saved.slots==null || saved.slots.Length!=5 ||
                   saved.slots.Any(t=>t!=null && !t.Valid()))throw new IOException();
                saved.original=bytes;saved.path=path;return saved;
            }
        }catch{return new ThemeLibrary{unreadable=true};}
    }
    internal bool Store(int index,DeskSettings settings){
        if(unreadable || index<0 || index>=slots.Length)return false;
        var next=new ThemeLibrary{slots=(SavedTheme[])slots.Clone()};
        next.slots[index]=new SavedTheme{appearance=settings.theme.Copy(),icons=settings.marks.Select(i=>i.Copy()).ToArray()};
        if(!next.slots[index].Valid())return false;
        try{
            if(path!=null)using(var data=new MemoryStream()){
                new DataContractJsonSerializer(typeof(ThemeLibrary)).WriteObject(data,next);
                var bytes=data.ToArray();
                DeskSettings.Write(path,bytes,original);original=bytes;
            }
            slots=next.slots;return true;
        }catch{return false;}
    }
}
[DataContract] sealed class Selection {
    [DataMember] public string owner,chosen;
    [DataMember(EmitDefaultValue=false)] public long fiveAlert,weekAlert;
    [DataMember] public List<string> folded=new List<string>();
    internal void Remember(string hash){
        folded.Remove(hash);folded.Add(hash);Trim();
    }
    internal void Trim(){
        if(folded!=null && folded.Count>128)folded.RemoveRange(0,folded.Count-128);
    }
}
[Flags] enum SettingsSection { Appearance=1, Voice=2, Startup=4, Suggestions=8 }
[DataContract] sealed class DeskSettings {
    // A missing value is an older installation. Zero means the user closed all four.
    [DataMember(EmitDefaultValue=false)] int? openSections;
    internal SettingsSection Expanded {
        get{return openSections>=0 && openSections<=15?(SettingsSection)openSections.Value:
            SettingsSection.Appearance|SettingsSection.Voice;}
        set{openSections=(int)value;}
    }
    internal bool IsOpen(SettingsSection section){return (Expanded&section)!=0;}
    [DataMember] public int version=1;
    [DataMember] public Appearance theme=new Appearance();
    [DataMember] public Mark[] marks={new Mark(),new Mark()};
    [DataMember] public string[] keys={"LeftShift","RightShift"};
    [DataMember] public bool[] enabled={false,false};
    [DataMember] public bool pin,placed;
    // Opt-outs keep tray defaults consistent for pre-1.0.4 settings.
    [DataMember(EmitDefaultValue=false)] public bool minimizeToTaskbar,exitOnClose,showOnStartup,trayExplained;
    [DataMember(EmitDefaultValue=false)] public bool notifyLimit,notifyTray;
    [DataMember(EmitDefaultValue=false)] public bool suggestProfile,preferSmaller;
    // Missing view follows the original responsive layout. Explicit choices survive a narrow display.
    [DataMember(EmitDefaultValue=false)] public bool? accountGrid;
    [DataMember(EmitDefaultValue=false)] public bool groupPlans;
    [DataMember(EmitDefaultValue=false)] public int accountOrder,pollMinutes;
    internal int Order {get{return accountOrder>=0 && accountOrder<=3?accountOrder:0;}}
    internal int Minutes {get{return pollMinutes==2 || pollMinutes==3 || pollMinutes==5?pollMinutes:1;}}
    [DataMember(EmitDefaultValue=false)] public int warningPercent;
    internal int Warning {get{return warningPercent==10 || warningPercent==20?warningPercent:5;}}
    [DataMember(EmitDefaultValue=false)] public bool checkUpdates;
    [DataMember(EmitDefaultValue=false)] public long lastCheck;
    [DataMember(EmitDefaultValue=false)] public string lastButton;
    [DataMember] public double left,top;
    [DataMember] public List<Selection> selections=new List<Selection>();
    public static readonly string[] Names={"Рубин","Янтарь","Нефрит","Графит","Свой градиент","Черный","Linear","Север"};
    public static readonly string[] Faces={"Onest","Segoe UI","Bahnschrift","Calibri"};
    public static readonly string[] Shapes={"Контур Codex","Терминал","Эмблема ChatGPT"};
    public static readonly string[] Modules={"Codex","Skydive"};
    public void MatchPalette(){
        // Remember custom swatches, but a new palette takes precedence for both icons.
        foreach(var mark in marks)mark.own=false;
    }
    public static string DefaultKey(int i){return i==0?"LeftShift":"RightShift";}
    public static bool Hex(string s){return s!=null && Regex.IsMatch(s,@"\A[0-9a-fA-F]{6}\z");}
    public static string Opaque(string s){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s??""))).Replace("-","");
    }
    public Selection For(Guid id){
        string key=Opaque(id.ToString("N"));
        var item=selections.FirstOrDefault(x=>x.owner==key);
        if(item==null){
            if(selections.Count>=100)selections.RemoveAt(0);
            item=new Selection{owner=key};selections.Add(item);
        }
        return item;
    }
    static bool Hash(string s){return s!=null && Regex.IsMatch(s,@"\A[0-9A-F]{64}\z");}
    internal bool Valid(){
        return version==1 && theme!=null && theme.Valid() && marks!=null && marks.Length==2 &&
          marks.All(x=>x!=null && x.Valid()) && keys!=null && keys.Length==2 && enabled!=null && enabled.Length==2 &&
          Shortcuts.Problem(keys[0],keys[1])==null && Shortcuts.Problem(keys[1],keys[0])==null &&
          Math.Abs(left)<1000000 && Math.Abs(top)<1000000 && selections!=null && selections.Count<=100 &&
          selections.All(x=>x!=null && Hash(x.owner) && (x.chosen==null || Hash(x.chosen)) &&
             x.folded!=null && x.folded.Count<=128 && x.folded.All(Hash));
    }
    public static string FileName(bool demo){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexDesk",demo?"demo-v2.json":"desk-v2.json");
    }
    static void Check(string path){
        DeskPaths.RejectLinks(Path.GetDirectoryName(path));
        if(File.Exists(path) && ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 || new FileInfo(path).Length>1048576))
            throw new IOException();
    }
    string originalPath;
    byte[] original;
    internal bool Unreadable {get;private set;}
    internal static byte[] ReadBytes(string path){
        Check(path);
        try{
            using(var input=File.OpenRead(path)){
                if(input.Length>1048576)throw new IOException();
                var bytes=new byte[(int)input.Length];
                int offset=0;
                while(offset<bytes.Length){
                    int read=input.Read(bytes,offset,bytes.Length-offset);
                    if(read==0)throw new EndOfStreamException();
                    offset+=read;
                }
                return bytes;
            }
        }catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
    }
    public static DeskSettings Load(string path){return ReadSettings(path,false);}
    internal static DeskSettings ReadSettings(string path,bool migrate){
        if(path==null)return new DeskSettings();
        try{
            byte[] bytes=ReadBytes(path);
            string name=Path.GetFileName(path);
            bool legacy=false;
            if(bytes==null && (name=="desk-v2.json" || name=="demo-v2.json")){
                bytes=ReadBytes(Path.Combine(Path.GetDirectoryName(path),name.Replace("-v2","-v1")));
                legacy=bytes!=null;
            }
            if(bytes==null)return new DeskSettings();
            using(var f=new MemoryStream(bytes,false)){
                var obj=(DeskSettings)new DataContractJsonSerializer(typeof(DeskSettings)).ReadObject(f);
                if(obj!=null && obj.selections!=null)foreach(var item in obj.selections)if(item!=null)item.Trim();
                if(obj!=null && obj.Valid()){
                    if(legacy && migrate)Write(path,bytes,null);
                    obj.original=legacy&&!migrate?null:bytes;
                    obj.originalPath=path;
                    return obj;
                }
            }
        }catch{}
        // A failed read is never permission to replace settings with defaults.
        return new DeskSettings{Unreadable=true};
    }
    internal static void Write(string path,byte[] bytes,byte[] expected){
        Check(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool owned=false;
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;
                f.Write(bytes,0,bytes.Length);f.Flush(true);
            }
            if(expected==null)File.Move(temp,path);
            else{
                string backup=path+".bak";Check(backup);
                byte[] live=ReadBytes(path);
                if(live==null || !live.SequenceEqual(expected))throw new IOException();
                File.Replace(temp,path,backup);
            }
            owned=false;
        }finally{if(owned)try{File.Delete(temp);}catch(IOException){}}
    }
    public bool Save(string path){
        if(path==null)return true;
        if(Unreadable)return false;
        try{
            if(selections!=null)foreach(var item in selections)if(item!=null)item.Trim();
            if(!Valid())return false;
            using(var f=new MemoryStream()){
                new DataContractJsonSerializer(typeof(DeskSettings)).WriteObject(f,this);
                var bytes=f.ToArray();
                if(bytes.Length>1048576)return false;
                Write(path,bytes,path==originalPath?original:null);
                originalPath=path;original=bytes;
            }
            return true;
        }catch{return false;}
    }
}

static class Shortcuts {
    static readonly HashSet<string> reserved=new HashSet<string>{
        "Ctrl+Space","Ctrl+Shift+D","Alt+F4","Ctrl+A","Ctrl+C","Ctrl+V","Ctrl+X","Ctrl+Z","Ctrl+S","Ctrl+W",
        "Ctrl+R","Win+L","Ctrl+Alt+Delete","Alt+Tab","Alt+Left","Alt+Right","Ctrl+Shift+Escape","Alt+Space",
        "LeftWin","RightWin","LWin","RWin","Escape","Tab","BrowserBack","BrowserForward"
    };
    internal static bool Modifier(Key k){
        return k==Key.LeftCtrl || k==Key.RightCtrl || k==Key.LeftShift || k==Key.RightShift || k==Key.LeftAlt ||
               k==Key.RightAlt || k==Key.LWin || k==Key.RWin;
    }
    internal static string Compose(Key k,ModifierKeys mods){
        if(Modifier(k)){
            ModifierKeys own=k==Key.LeftShift || k==Key.RightShift?ModifierKeys.Shift:
                k==Key.LeftCtrl || k==Key.RightCtrl?ModifierKeys.Control:
                k==Key.LeftAlt || k==Key.RightAlt?ModifierKeys.Alt:ModifierKeys.Windows;
            mods &= ~own;
        }
        return ((mods&ModifierKeys.Control)!=0?"Ctrl+":"")+((mods&ModifierKeys.Alt)!=0?"Alt+":"")+
               ((mods&ModifierKeys.Shift)!=0?"Shift+":"")+((mods&ModifierKeys.Windows)!=0?"Win+":"")+k;
    }
    internal static VoiceKey Binding(string s){
        Key key;
        if(!Enum.TryParse(s.Split('+').Last(),out key))throw new ArgumentException();
        int mask=(s.Contains("Ctrl+")?VoiceKey.Ctrl:0)|(s.Contains("Alt+")?VoiceKey.Alt:0)|(s.Contains("Shift+")?VoiceKey.Shift:0);
        return new VoiceKey(KeyInterop.VirtualKeyFromKey(key),mask);
    }
    internal static string Problem(string s,string other){
        if(string.IsNullOrEmpty(s) || s.Length>64 || !Regex.IsMatch(s,@"\A(Ctrl\+)?(Alt\+)?(Shift\+)?(Win\+)?[A-Z][A-Za-z0-9]*\z"))
            return "Выбери другую клавишу";
        Key key;
        if(!Enum.TryParse(s.Split('+').Last(),out key) || key==Key.None || key==Key.System || key==Key.Tab ||
           key==Key.Escape || key==Key.ImeProcessed || key==Key.DeadCharProcessed || KeyInterop.VirtualKeyFromKey(key)==0)
            return "Клавиша недоступна";
        if(s==other)return "Уже назначено другому модулю";
        if(reserved.Contains(s) || s.Contains("Win+"))return "Занято штатным сочетанием";
        if(Modifier(key) && s.Contains("+"))return "Добавь обычную клавишу к сочетанию";
        try{
            var left=Binding(s);
            if(other!=null){
                var right=Binding(other);
                if(left.key==right.key && left.mods==right.mods)return "Уже назначено другому модулю";
            }
        }catch{return "Занято штатным сочетанием";}
        return null;
    }
    internal static bool Printable(string s){
        return s!=null && Regex.IsMatch(s,@"^(Shift\+)?([A-Z]|D[0-9]|NumPad[0-9]|Oem\w+|Space|Return|Back)$");
    }
    internal static string Label(string key){
        return Regex.Replace((key??"").Replace("LeftShift","Левый Shift").Replace("RightShift","Правый Shift")
            .Replace("LeftCtrl","Левый Ctrl").Replace("RightCtrl","Правый Ctrl").Replace("LeftAlt","Левый Alt")
            .Replace("RightAlt","Правый Alt").Replace("Space","Пробел").Replace("Return","Enter").Replace("+"," + "),@"\bD([0-9])$","$1");
    }
}
}
