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
        Guid Existing=default,string? RecoveryKey=null,Guid[]? Previous=null,string? Proof=null,bool Conflict=false){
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
        static bool Valid(string? value)=>!string.IsNullOrEmpty(value) && !value.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c));
        if(input.Length>524288 || doc.RootElement.TryGetProperty("auth_mode",out var mode) && mode.GetString() is not (null or "chatgpt") ||
           !Valid(Field(tokens,"access_token")) || !Valid(Field(tokens,"refresh_token")) || !Valid(Field(tokens,"id_token")) ||
           tokens.TryGetProperty("account_id",out var explicitId) && explicitId.ValueKind!=JsonValueKind.Null && !Valid(explicitId.GetString()))
            throw new InvalidDataException();
        string? account=Field(tokens,"account_id"),email=null,plan=null;
        if(Field(tokens,"id_token") is string token){
            var parts=token.Split('.');
            if(parts.Length!=3 || parts.Any(string.IsNullOrEmpty))throw new InvalidDataException();
            var s=parts[1].Replace('-','+').Replace('_','/');
            byte[] claims=Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'='));
            try{
                using var json=JsonDocument.Parse(claims);
                email=Field(json.RootElement,"email");
                if(json.RootElement.TryGetProperty("https://api.openai.com/auth",out var auth)){
                    var subject=Field(auth,"chatgpt_account_id");
                    if(account!=null && subject!=null && account!=subject)throw new InvalidDataException();
                    account??=subject;
                    if(subject!=null && account==subject)plan=PlanLabel(Field(auth,"chatgpt_plan_type"));
                }
            }finally{CryptographicOperations.ZeroMemory(claims);}
        }
        if(account==null || !Valid(account) || account.Length>1024 || !Valid(email) || email is {Length:>320})throw new InvalidDataException();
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
    public static Inspection Inspect(Stream input,string store,bool legacy,Guid target=default,string? expectedTarget=null,bool damaged=false){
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
        if(rows.Length==0 || !Guid.TryParse(Field(root,"activeAccountID"),out var active) || active==Guid.Empty)
            throw new InvalidDataException();
        var ids=new HashSet<Guid>();
        int matches=0;
        Guid existing=Guid.Empty;
        bool safe=login.Email is {Length:>0 and <=320};
        bool verified=false,targetFound=target==Guid.Empty,legacyActive=false;
        var unique=new HashSet<string>();
        string? proof=null;
        foreach(var row in rows){
            Guid id=row.GetProperty("id").GetGuid();
            if(id==Guid.Empty || !ids.Add(id))throw new InvalidDataException();
            string? account=Field(row,"accountID"),email=Field(row,"email");
            if(id==target)targetFound=true;
            if(account==null){
                if(row.TryGetProperty("accountID",out var oldId) && oldId.ValueKind!=JsonValueKind.Null)throw new InvalidDataException();
                using var saved=Open(Path.Combine(store,"accounts",id.ToString("D"),"auth.json"));
                var derived=Decode(saved);
                if(email==null || !email.Equals(derived.Email,StringComparison.OrdinalIgnoreCase) ||
                    id==active && derived.Key!=login.Key)throw new InvalidDataException();
                account=derived.Account;
                legacyActive|=id==active;
            }
            if(email==null || email.Any(char.IsControl))safe=false;
            if(!unique.Add(new Login(account,email).Key))safe=false;
            if(account==login.Account && (email==null || login.Email==null || email.Equals(login.Email,StringComparison.OrdinalIgnoreCase))){
                matches++;verified|=id==active;existing=id;
            }
        }
        if(target!=Guid.Empty){
            var row=rows.Single(r=>r.GetProperty("id").GetGuid()==target);
            var address=Field(row,"email");
            var space=Field(row,"accountID");
            var evidence=Evidence(store,target);
            proof=evidence.Proof;
            if(proof==null || address==null || space==null || target==active || expectedTarget==null ||
                new Login(space,address).Key!=expectedTarget ||
                rows.Count(r=>space==Field(r,"accountID") && address.Equals(Field(r,"email"),StringComparison.OrdinalIgnoreCase))!=1 ||
                (damaged?!evidence.Placeholder:evidence.Identity?.Key!=expectedTarget))throw new InvalidDataException();
        }
        bool conflict=false;
        input.Position=0;
        string liveHash=Convert.ToHexString(SHA256.HashData(input));
        if(verified && matches==1 && targetFound && (legacyActive || Saved(store,Guid.Empty,active))){
            if(!safe)throw new InvalidDataException();
            string dir=Path.Combine(store,"accounts",active.ToString("D"));
            using var savedFile=Open(Path.Combine(dir,"auth.json"));
            string savedHash=Convert.ToHexString(SHA256.HashData(savedFile));
            if(liveHash!=savedHash){
                string? common=null;
                var path=Path.Combine(dir,".desk-common");
                if(File.Exists(path)){
                    using var file=Open(path);
                    if(file.Length==64)common=Encoding.ASCII.GetString(new BinaryReader(file).ReadBytes(64));
                }
                conflict=common!=liveHash && common!=savedHash;
            }
            if(!conflict)return new Inspection(login,active,false,Proof:proof);
        }
        if(matches==1){
            var evidence=Evidence(store,existing);
            proof=evidence.Proof;
            if(proof==null || !evidence.Placeholder && evidence.Identity?.Key!=login.Key)safe=false;
        }
        if(matches>1 || matches==0 && rows.Length>=100)safe=false;
        // Bind the explicit action to the exact list the user saw, including its active ID.
        string? key=safe?Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "connect-current\n"+login.Key+"\n"+liveHash+"\n"+root.GetRawText()+"\n"+proof))):null;
        return new Inspection(login,Guid.Empty,false,active,existing,key,ids.ToArray(),proof,conflict);
    }
    internal sealed record EvidenceResult(string? Proof,Login? Identity,bool Placeholder){
        internal string? Ticket=>Proof==null?null:Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Proof)));
    }
    // Never interpret a decoder failure as permission to delete or repair a file.
    internal static EvidenceResult Evidence(string store,Guid id){
        var blocked=new EvidenceResult(null,null,false);
        try{
            using var registry=Open(Path.Combine(store,"accounts.json"));
            string prefix=Convert.ToHexString(SHA256.HashData(registry))+":"+id.ToString("D").ToUpperInvariant()+":";
            var dir=Path.Combine(store,"accounts",id.ToString("D"));
            DeskPaths.RejectLinks(dir);
            if(!Directory.Exists(dir))return blocked;
            string path=Path.Combine(dir,"auth.json");
            try{
                if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)return blocked;
                using var input=Open(path);
                string proof=prefix+Convert.ToHexString(SHA256.HashData(input));
                input.Position=0;
                using var doc=JsonDocument.Parse(input);
                if(doc.RootElement.ValueKind==JsonValueKind.Object && !doc.RootElement.EnumerateObject().Any())
                    return new(proof,null,true);
                input.Position=0;
                return new(proof,Decode(input),false);
            }catch(FileNotFoundException){return new(prefix+"-",null,true);}
        }catch(Exception){return blocked;}
    }
    internal static bool Damaged(string store,Guid id)=>Evidence(store,id).Placeholder;
    internal static bool Saved(string store,Guid active,Guid added){
        try{
            if(added==Guid.Empty || active==added)return false;
            using var registry=Open(Path.Combine(store,"accounts.json"));
            using var doc=JsonDocument.Parse(registry);
            var root=doc.RootElement;
            if(root.GetProperty("activeAccountID").GetGuid()!=(active==Guid.Empty?added:active))return false;
            var row=root.GetProperty("accounts").EnumerateArray().Single(r=>r.GetProperty("id").GetGuid()==added);
            using var input=Open(Path.Combine(store,"accounts",added.ToString("D"),"auth.json"));
            var identity=Decode(input);
            string? account=Field(row,"accountID"),email=Field(row,"email");
            return account!=null && account==identity.Account && email!=null && identity.Email!=null &&
                email.Equals(identity.Email,StringComparison.OrdinalIgnoreCase);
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
                Console.WriteLine($"{(info.Conflict?"conflict":"mismatch")} {info.Expected:N} {info.RecoveryKey??"-"} {label} {info.Existing:N}");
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
        using var data=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {tokens=new {account_id="test",access_token="example",refresh_token="example",id_token="test."+fixture+".fixture"}}));
        var login=Decode(data);
        using(var embedded=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new {
            auth_mode="chatgpt",tokens=new {access_token="example",refresh_token="example",id_token="test."+fixture+".fixture"}}))){
            if(Decode(embedded)!=login)return 1;
        }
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
            if(Read().RecoveryKey!=null)return 1; // missing directory
            var folder=tmp.CreateSubdirectory(Path.Combine("accounts",id.ToString("D")));
            if(Read().Existing!=id || Read().Active!=Guid.Empty || Read().RecoveryKey==null)return 1;
            File.WriteAllBytes(Path.Combine(folder.FullName,"auth.json"),data.ToArray());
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
            tmp.CreateSubdirectory(Path.Combine("accounts",second.ToString("D")));
            var saved=Read();
            if(saved.Allows(id,first.RecoveryKey) || saved.Existing!=second || !saved.Preserved(second,[id,second]) ||
               saved.Preserved(second,[id,second,Guid.NewGuid()]))return 1;
            File.WriteAllText(registry,JsonSerializer.Serialize(new {activeAccountID=id,accounts=new[]{old,known,
                new {id=Guid.NewGuid(),accountID="test",email="test@example.com"}}}));
            if(Read().RecoveryKey!=null)return 1;
            File.WriteAllText(registry,"{?");
            try{Read();return 1;}catch(JsonException){}
        }finally{tmp.Delete(true);}
        return 0;
    }
}
