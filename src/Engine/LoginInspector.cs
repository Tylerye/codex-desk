using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HarnessPanel;

// Read-only preflight. No native controller, network, registration, browser or writes.
// The active credential remains inside the bridge. Only a label and a comparison key
// are sent to the panel. Neither one authenticates the user with the service.
internal static class LoginInspector {
    internal sealed record Login(string Account,string? Email,string? Plan=null){
        public string Key => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Account+"\n"+Email?.ToUpperInvariant())));
    }
    internal sealed record Inspection(Login Identity,Guid Active,bool Empty,Guid Expected=default,
        Guid Existing=default,string? RecoveryKey=null,Guid[]? Previous=null){
        internal bool Allows(Guid expected,string? key)=>Active==Guid.Empty && Expected==expected &&
            expected!=Guid.Empty && RecoveryKey!=null && RecoveryKey==key;
        internal bool Preserved(Guid saved,IEnumerable<Guid> profiles){
            var ids=profiles.ToHashSet();
            return Previous!=null && Previous.All(ids.Contains) && ids.Contains(saved) &&
                (Existing==Guid.Empty ? !Previous.Contains(saved) && ids.Count==Previous.Length+1 :
                    saved==Existing && ids.Count==Previous.Length);
        }
    }

    static string? Field(JsonElement obj,string name) =>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(name,out var e) && e.ValueKind==JsonValueKind.String
        && !string.IsNullOrWhiteSpace(e.GetString())?e.GetString():null;

    internal static Login Decode(Stream input){
        using var doc=JsonDocument.Parse(input);
        var tokens=doc.RootElement.GetProperty("tokens");
        string? account=Field(tokens,"account_id"),email=null,plan=null;
        if(Field(tokens,"id_token") is string token){
            var parts=token.Split('.');
            if(parts.Length!=3)throw new InvalidDataException();
            var s=parts[1].Replace('-','+').Replace('_','/');
            byte[] claims=Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'='));
            try{
                using var json=JsonDocument.Parse(claims);
                email=Field(json.RootElement,"email");
                if(json.RootElement.TryGetProperty("https://api.openai.com/auth",out var auth)){
                    var subject=Field(auth,"chatgpt_account_id");
                    account??=subject;
                    if(subject!=null && account==subject)plan=PlanLabel(Field(auth,"chatgpt_plan_type"));
                }
            }finally{CryptographicOperations.ZeroMemory(claims);}
        }
        if(account==null || account.Length>1024 || account.Any(char.IsControl)
            || email is {Length:>320} || email?.Any(char.IsControl)==true)throw new InvalidDataException();
        return new Login(account,email,plan);
    }
    // Display metadata only. Unknown values never cross the bridge.
    static string? PlanLabel(string? plan)=>plan?.ToLowerInvariant() switch {
        "free"=>"Free", "plus"=>"Plus", "pro"=>"Pro", "go"=>"Go",
        "team"=>"Team", "business"=>"Business", "enterprise"=>"Enterprise", "edu"=>"Edu", _=>null
    };
    internal static string? SavedPlan(string store,Guid id,string? email){
        if(id==Guid.Empty || string.IsNullOrWhiteSpace(email))return null;
        try{
            using var file=Open(Path.Combine(store,"accounts",id.ToString("D"),"auth.json"));
            var profile=Decode(file);
            return email.Equals(profile.Email,StringComparison.OrdinalIgnoreCase)?profile.Plan:null;
        }catch(Exception){return null;}
    }

    public static FileStream Open(string path){
        DeskPaths.RejectLinks(Path.GetDirectoryName(path)!);
        var file=new FileInfo(path);
        if(file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length is <2 or >524288)throw new IOException();
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
    }
    public static Inspection Inspect(Stream input,string store,bool legacy,Guid target=default){
        var login=Decode(input);
        string registry=Path.Combine(store,"accounts.json");
        DeskPaths.RejectLinks(store);
        void RequireCleanStore(){
            string dir=Path.Combine(store,"accounts");
            DeskPaths.RejectLinks(dir);
            if(legacy || Directory.Exists(registry) || File.Exists(dir) ||
               Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())throw new InvalidDataException();
        }
        if(!File.Exists(registry)){
            RequireCleanStore();
            if(Directory.Exists(store) && Directory.EnumerateFileSystemEntries(store,"accounts.json").Any())
                throw new InvalidDataException();
            return new Inspection(login,Guid.Empty,true);
        }
        using var stream=Open(registry);
        using var doc=JsonDocument.Parse(stream);
        var root=doc.RootElement;
        var rows=root.GetProperty("accounts").EnumerateArray().ToArray();
        if(rows.Length==0 && (!root.TryGetProperty("activeAccountID",out var activeField) || activeField.ValueKind==JsonValueKind.Null)){
            RequireCleanStore();
            return new Inspection(login,Guid.Empty,true);
        }
        if(rows.Length is 0 or >100 || !Guid.TryParse(Field(root,"activeAccountID"),out var active) || active==Guid.Empty)
            throw new InvalidDataException();
        var ids=new HashSet<Guid>();
        int matches=0;
        Guid existing=Guid.Empty;
        bool safe=login.Email is {Length:>0 and <=320};
        bool verified=false,targetFound=target==Guid.Empty;
        foreach(var row in rows){
            Guid id=row.GetProperty("id").GetGuid();
            if(id==Guid.Empty || !ids.Add(id))throw new InvalidDataException();
            string? account=Field(row,"accountID"),email=Field(row,"email");
            if(id==target)targetFound=true;
            if(account==null && id==active){
                using var saved=Open(Path.Combine(store,"accounts",id.ToString("D"),"auth.json"));
                account=Decode(saved).Account;
            }
            if(account==null || email==null || email.Any(char.IsControl))safe=false;
            if(account==login.Account && (email==null || login.Email==null || email.Equals(login.Email,StringComparison.OrdinalIgnoreCase))){
                matches++;verified|=id==active;existing=id;
            }
        }
        if(target!=Guid.Empty){
            var address=Field(rows.Single(r=>r.GetProperty("id").GetGuid()==target),"email");
            if(address==null || rows.Count(r=>address.Equals(Field(r,"email"),StringComparison.OrdinalIgnoreCase))!=1)
                throw new InvalidDataException();
        }
        if(verified && matches==1 && targetFound)return new Inspection(login,active,false);
        if(matches>1 || verified || matches==0 && rows.Length>=100)safe=false;
        // Bind the explicit action to the exact list the user saw, including its active ID.
        string? key=safe?Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "connect-current\n"+login.Key+"\n"+root.GetRawText()))):null;
        return new Inspection(login,Guid.Empty,false,active,existing,key,ids.ToArray());
    }
    internal static bool Saved(string store,Guid active,Guid added){
        try{
            if(added==Guid.Empty || active==added)return false;
            using var registry=Open(Path.Combine(store,"accounts.json"));
            using var doc=JsonDocument.Parse(registry);
            var root=doc.RootElement;
            if(root.GetProperty("activeAccountID").GetGuid()!=active)return false;
            var row=root.GetProperty("accounts").EnumerateArray().Single(r=>r.GetProperty("id").GetGuid()==added);
            using var input=Open(Path.Combine(store,"accounts",added.ToString("D"),"auth.json"));
            var identity=Decode(input);
            string? account=Field(row,"accountID"),email=Field(row,"email");
            return (account!=null || email!=null && identity.Email!=null) &&
                (account==null || account==identity.Account) &&
                (email==null || identity.Email==null || email.Equals(identity.Email,StringComparison.OrdinalIgnoreCase));
        }catch{return false;}
    }
    public static int Preview(string home,string store,bool legacy){
        try{
            string path=Path.Combine(home,"auth.json");
            if(!File.Exists(path))return 28;
            using var input=Open(path);
            var info=Inspect(input,store,legacy);
            var label=Convert.ToBase64String(Encoding.UTF8.GetBytes(info.Identity.Email??"Вход Codex"));
            if(!info.Empty && info.Active==Guid.Empty){
                if(info.Identity.Email==null)return 28;
                Console.WriteLine($"mismatch {info.Expected:N} {info.RecoveryKey??"-"} {label} {info.Existing:N}");
                return 0;
            }
            Console.WriteLine($"identity {info.Active:N} {info.Identity.Key} {label}");
            return 0;
        }catch{return 30;}
    }
    internal static int Test(){
        if(PlanLabel("pro")!="Pro" || PlanLabel("PLUS")!="Plus" || PlanLabel("free")!="Free" ||
           PlanLabel("unknown")!=null || PlanLabel(null)!=null)return 1;
        var claims=new Dictionary<string,object>{
            ["email"]="test@example.com",["https://api.openai.com/auth"]=new {chatgpt_plan_type="pro",chatgpt_account_id="test"}};
        var fixture=Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(claims)).TrimEnd('=');
        using var data=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {tokens=new {account_id="test",id_token="test."+fixture+".fixture"}}));
        var login=Decode(data);
        if(login.Plan!="Pro" || login.Account!="test" || login.Email!="test@example.com" || login.Key.Length!=64)return 1;
        using var bad=new MemoryStream("{}"u8.ToArray());
        try{Decode(bad);return 1;}catch(KeyNotFoundException){}
        var tmp=Directory.CreateTempSubdirectory("Desk-Inspect-");
        string registry=Path.Combine(tmp.FullName,"accounts.json");
        try{
            var id=Guid.NewGuid();
            Inspection Read(bool legacy=false){data.Position=0;return Inspect(data,tmp.FullName,legacy);}
            if(!Read().Empty || File.Exists(registry))return 1;
            try{Read(true);return 1;}catch(InvalidDataException){}
            var profile=new {id,accountID="test",email="test@example.com"};
            var expected=JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{profile}});
            File.WriteAllText(registry,expected);
            if(Read().Active!=id || File.ReadAllText(registry)!=expected)return 1;
            File.WriteAllText(registry,JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{profile,profile}}));
            try{Read();return 1;}catch(InvalidDataException){}
            File.WriteAllText(registry,expected.Replace("test@example.com","other@example.com"));
            if(Read().Active!=Guid.Empty)return 1;
            var old=new {id,accountID="old",email="old@example.com"};
            var second=Guid.NewGuid();
            var known=new {id=second,accountID="test",email="test@example.com"};
            File.WriteAllText(registry,JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{old}}));
            var first=Read();
            if(!first.Allows(id,first.RecoveryKey) || first.Allows(second,first.RecoveryKey) ||
               first.Allows(id,login.Key) || !first.Preserved(second,[id,second]) || first.Preserved(second,[second]))return 1;
            File.WriteAllText(registry,JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{old,known}}));
            var saved=Read();
            if(saved.Allows(id,first.RecoveryKey) || saved.Existing!=second || !saved.Preserved(second,[id,second]) ||
               saved.Preserved(second,[id,second,Guid.NewGuid()]))return 1;
            File.WriteAllText(registry,JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{old,known,
                new {id=Guid.NewGuid(),accountID="test",email="test@example.com"}}}));
            if(Read().RecoveryKey!=null)return 1;
            File.WriteAllText(registry,"{?");
            try{Read();return 1;}catch(JsonException){}
        }finally{File.Delete(registry);tmp.Delete(false);}
        return 0;
    }
}
