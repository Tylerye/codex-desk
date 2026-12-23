using CodexAccountSwitcher.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

// Invoked only by --clean-test with a temporary store and synthetic identities.
// Desktop operations are denied for negative cases and simulated for the switch round trip.
internal static class HostRegression {
    internal static async Task<int> Run(string host,string home,string store,Guid first,Guid second){
        var live=Path.Combine(home,"auth.json");
        var registry=Path.Combine(store,"accounts.json");
        var other=Path.Combine(store,"accounts",second.ToString("D"),"auth.json");
        var original=File.ReadAllBytes(live);
        var target=File.ReadAllBytes(other);
        var key=new LoginInspector.Login("second","shared@example.com").Key;
        using(var file=LoginInspector.Open(live)){
            if(LoginInspector.Inspect(file,store,false,second,key).Active!=first)return 80;
            file.Position=0;
            try{LoginInspector.Inspect(file,store,false,second,new string('0',64));return 81;}catch(InvalidDataException){}
        }
        var isolated=Path.Combine(Path.GetDirectoryName(home)!,"locked");
        Directory.CreateDirectory(isolated);
        var empty=Path.Combine(isolated,"accounts.json");
        File.WriteAllText(empty,"{\"accounts\":[]}");
        using(var held=LoginInspector.Open(empty)){
            await using var blocked=new CoreClient(host,isolated,home);
            await blocked.InitializeAsync(true).WaitAsync(TimeSpan.FromSeconds(15));
            if(blocked.State.Error==null)return 82;
        }
        if(Directory.EnumerateFileSystemEntries(Path.Combine(isolated,"accounts")).Any())return 83;
        await using(var retry=new CoreClient(host,isolated,home)){
            await retry.InitializeAsync(true).WaitAsync(TimeSpan.FromSeconds(15));
            if(retry.State.Accounts.Length!=1)return 84;
        }
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            File.WriteAllText(live,"{\"tokens\":{\"account_id\":\"unexpected\"}}");
            await core.CommandAsync("switch",second).WaitAsync(TimeSpan.FromSeconds(15));
            if(core.State.Accounts.Length!=2 || core.State.Error==null || Guard.Closed)return 85;
        }
        File.WriteAllBytes(live,original);
        if(Directory.GetDirectories(Path.Combine(store,"accounts")).Length!=2)return 86;
        File.WriteAllBytes(other,original);
        if(LoginInspector.Saved(store,first,second))return 87;
        using(var file=LoginInspector.Open(live)){
            try{LoginInspector.Inspect(file,store,false,second,key);return 88;}catch(InvalidDataException){}
        }
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await core.CommandAsync("switch",second).WaitAsync(TimeSpan.FromSeconds(15));
            if(core.State.Error==null || Guard.Closed || core.State.ActiveAccountID!=first)return 89;
        }
        var savedFirst=Path.Combine(store,"accounts",first.ToString("D"),"auth.json");
        byte[] Broken(byte[] data,string field,JsonNode? value){
            var json=JsonNode.Parse(data)!;
            json["tokens"]![field]=value;
            return JsonSerializer.SerializeToUtf8Bytes(json);
        }
        foreach(var bytes in new[]{Broken(target,"access_token",""),Broken(target,"refresh_token","  "),
            Broken(Broken(target,"access_token",new JsonArray()),"refresh_token",new JsonObject()),
            Broken(target,"id_token",null),Broken(target,"refresh_token",null),"{}"u8.ToArray()}){
            File.WriteAllBytes(other,bytes);
            using var file=LoginInspector.Open(live);
            try{LoginInspector.Inspect(file,store,false,second,key);return 101;}catch(InvalidDataException){}
            await using var core=new CoreClient(host,store,home);
            await core.InitializeAsync();
            await core.CommandAsync("switch",second);
            if(core.State.Error==null || !File.ReadAllBytes(live).SequenceEqual(original))return 102;
        }
        if(Guard.CloseRequests!=0)return 94;
        File.WriteAllBytes(other,target);
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync();
            var bad=Broken(original,"id_token",null);
            Guard.Fixture=Guard.Confirmed=true;
            Guard.SimulatedClose=()=>File.WriteAllBytes(live,bad);
            try{
                await core.CommandAsync("switch",second).WaitAsync(TimeSpan.FromSeconds(15));
                if(Guard.CloseRequests!=1 || core.State.Error==null || !File.ReadAllBytes(savedFirst).SequenceEqual(original) ||
                   !File.ReadAllBytes(live).SequenceEqual(bad))return 103;
            }finally{
                Guard.Fixture=Guard.Confirmed=Guard.Closed=false;
                Guard.SimulatedClose=null;
                File.WriteAllBytes(live,original);
            }
        }
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync();
            Guard.Fixture=Guard.Confirmed=true;
            Guard.SimulatedClose=()=>File.WriteAllBytes(other,Broken(target,"access_token",""));
            try{
                await core.CommandAsync("switch",second).WaitAsync(TimeSpan.FromSeconds(15));
                if(Guard.CloseRequests!=2 || Guard.Closed || core.State.Error==null ||
                   !File.ReadAllBytes(live).SequenceEqual(original) || !File.ReadAllBytes(savedFirst).SequenceEqual(original))return 116;
            }finally{
                Guard.Fixture=Guard.Confirmed=Guard.Closed=false;
                Guard.SimulatedClose=null;
                File.WriteAllBytes(other,target);
            }
        }
        var foreign=Broken(original,"account_id","third");
        var renewed=Broken(original,"access_token","renewed");
        // Recovery must bind both versions. Changing either side invalidates the decision.
        var mark=Path.Combine(Path.GetDirectoryName(savedFirst)!,".desk-common");
        var markBytes=File.ReadAllBytes(mark);
        var desktopChange=Broken(original,"access_token","desktop");
        File.WriteAllBytes(savedFirst,renewed);
        using(var input=LoginInspector.Open(live)){
            if(LoginInspector.Inspect(input,store,false).Active!=first)return 150;
        }
        File.Delete(mark);
        string? approvedKey;
        using(var input=LoginInspector.Open(live)){
            var conflict=LoginInspector.Inspect(input,store,false);
            if(!conflict.Conflict || conflict.Existing!=first || conflict.RecoveryKey==null)return 151;
            approvedKey=conflict.RecoveryKey;
        }
        File.WriteAllBytes(mark,markBytes);
        File.WriteAllBytes(live,desktopChange);
        using(var input=LoginInspector.Open(live)){
            var conflict=LoginInspector.Inspect(input,store,false);
            if(!conflict.Conflict || conflict.Allows(first,approvedKey))return 152;
            await using var restored=new CoreClient(host,store,home);
            await restored.InitializeAsync(true,conflict.Proof);
            if(!restored.State.ActiveIdentityConfirmed || !File.ReadAllBytes(savedFirst).SequenceEqual(desktopChange))return 153;
        }
        File.WriteAllBytes(savedFirst,original);
        File.WriteAllBytes(live,original);
        File.WriteAllBytes(mark,markBytes);
        var listBytes=File.ReadAllBytes(registry);
        foreach(var replacement in new[]{foreign,renewed}){
            await using(var core=new CoreClient(host,store,home)){
                await core.InitializeAsync();
                Guard.Fixture=Guard.Confirmed=true;
                Guard.SimulatedClose=()=>File.WriteAllBytes(savedFirst,replacement);
                int calls=Guard.CloseRequests;
                try{
                    await core.CommandAsync("switch",second).WaitAsync(TimeSpan.FromSeconds(15));
                    if(Guard.CloseRequests!=calls+1 || Guard.Closed || core.State.Error==null ||
                       !File.ReadAllBytes(live).SequenceEqual(original) || !File.ReadAllBytes(registry).SequenceEqual(listBytes))return 121;
                }finally{Guard.Fixture=Guard.Confirmed=Guard.Closed=false;Guard.SimulatedClose=null;}
            }
            if(!File.ReadAllBytes(savedFirst).SequenceEqual(replacement))return 122;
            File.WriteAllBytes(savedFirst,original);
        }
        var unsupported=JsonNode.Parse(foreign)!;
        unsupported["auth_mode"]="unsupported";
        foreach(var ambiguous in new[]{foreign,Broken(foreign,"refresh_token",""),Broken(foreign,"access_token",""),
            JsonSerializer.SerializeToUtf8Bytes(unsupported),"{?"u8.ToArray(),"{\"unknown\":true}"u8.ToArray()}){
            File.WriteAllText(other,"{}");
            File.WriteAllText(savedFirst,"{}");
            using var input=LoginInspector.Open(live);
            var approved=LoginInspector.Inspect(input,store,false);
            if(approved.RecoveryKey==null)return 123;
            File.WriteAllBytes(savedFirst,ambiguous);
            input.Position=0;
            if(LoginInspector.Inspect(input,store,false).RecoveryKey!=null)return 124;
            await using(var recover=new CoreClient(host,store,home)){
                await recover.InitializeAsync(true,approved.Proof);
                if(recover.State.ActiveIdentityConfirmed || !File.ReadAllBytes(savedFirst).SequenceEqual(ambiguous))return 125;
            }
            File.WriteAllBytes(savedFirst,original);
            input.Position=0;
            var proof=LoginInspector.Inspect(input,store,false,second,key,true).Proof;
            await using(var core=new CoreClient(host,store,home)){
                await core.InitializeAsync();
                File.WriteAllBytes(other,ambiguous);
                if(LoginInspector.Damaged(store,second))return 126;
                await core.RemoveAsync(second,true,proof);
                if(core.State.Error==null || !File.ReadAllBytes(other).SequenceEqual(ambiguous) ||
                    !File.ReadAllBytes(registry).SequenceEqual(listBytes))return 127;
            }
            File.WriteAllBytes(other,target);
        }
        using(var input=LoginInspector.Open(live)){
            var prior=LoginInspector.Inspect(input,store,false,second,key);
            var changed=JsonNode.Parse(listBytes)!;
            changed["accounts"]!.AsArray().Single(x=>x!["id"]!.GetValue<Guid>()==second)!["accountID"]="third";
            var updated=JsonSerializer.SerializeToUtf8Bytes(changed);
            File.WriteAllBytes(registry,updated);
            File.WriteAllBytes(other,foreign);
            await using(var core=new CoreClient(host,store,home)){
                await core.InitializeAsync();
                if(!core.State.ActiveIdentityConfirmed)return 128;
                await core.RemoveAsync(second,false,prior.Proof);
                if(core.State.Error==null || !File.ReadAllBytes(other).SequenceEqual(foreign) ||
                   !File.ReadAllBytes(registry).SequenceEqual(updated))return 129;
            }
            File.WriteAllBytes(registry,listBytes);
            File.WriteAllBytes(other,target);
        }
        // A change to another admissible placeholder also invalidates consent.
        File.WriteAllText(other,"{}");
        using(var input=LoginInspector.Open(live)){
            var prior=LoginInspector.Inspect(input,store,false,second,key,true);
            File.WriteAllText(other,"{ }");
            await using var core=new CoreClient(host,store,home);
            await core.InitializeAsync();
            await core.RemoveAsync(second,true,prior.Proof);
            if(core.State.Error==null || File.ReadAllText(other)!="{ }")return 134;
        }
        File.WriteAllBytes(other,target);
        File.WriteAllText(savedFirst,"{}");
        using(var input=LoginInspector.Open(live)){
            var prior=LoginInspector.Inspect(input,store,false);
            File.WriteAllText(savedFirst,"{ }");
            input.Position=0;
            if(LoginInspector.Inspect(input,store,false).Allows(first,prior.RecoveryKey))return 135;
            await using var core=new CoreClient(host,store,home);
            await core.InitializeAsync(true,prior.Proof);
            if(core.State.ActiveIdentityConfirmed || File.ReadAllText(savedFirst)!="{ }")return 136;
        }
        File.WriteAllBytes(savedFirst,original);
        foreach(bool shared in new[]{false,true}){
            var old=JsonNode.Parse(listBytes)!;
            old["accounts"]!.AsArray().Single(x=>x!["id"]!.GetValue<Guid>()==first)!.AsObject().Remove("accountID");
            var legacy=JsonSerializer.SerializeToUtf8Bytes(old);
            File.WriteAllBytes(registry,legacy);
            foreach(var wrong in new[]{foreign,target}){
                File.WriteAllBytes(savedFirst,wrong);
                using var input=LoginInspector.Open(live);
                try{LoginInspector.Inspect(input,store,shared);return 130;}catch(InvalidDataException){}
                await using var reject=new CoreClient(host,store,home);
                await reject.InitializeAsync();
                if(!File.ReadAllBytes(registry).SequenceEqual(legacy))return 131;
            }
            File.WriteAllBytes(savedFirst,original);
            for(int pass=0;pass<2;pass++){
                using var input=LoginInspector.Open(live);
                if(LoginInspector.Inspect(input,store,shared).Active!=first)return 132;
                await using var core=new CoreClient(host,store,home);
                await core.InitializeAsync();
                if(!core.State.ActiveIdentityConfirmed || core.State.Accounts.Length!=2 ||
                   !LoginInspector.Saved(store,Guid.Empty,first) || !LoginInspector.Saved(store,first,second))return 133;
            }
            File.WriteAllBytes(registry,listBytes);
        }
        Console.WriteLine("Post-close drift, ambiguous copies, pre-init removal and legacy migration OK");
        foreach(var (file,bytes,id,damaged) in new[]{(savedFirst,original,first,false),(other,target,second,false),
            (other,target,second,true),(savedFirst,original,first,false)}){
            File.WriteAllBytes(live,bytes);
            if(damaged)
                File.WriteAllText(file,"{}");
            else File.Delete(file);
            using var input=LoginInspector.Open(live);
            var pre=LoginInspector.Inspect(input,store,false);
            if(pre.Existing!=id || pre.Active!=Guid.Empty || !pre.Allows(pre.Expected,pre.RecoveryKey))return 104;
            await using(var refused=new CoreClient(host,store,home)){
                await refused.InitializeAsync();
                if(refused.State.ActiveIdentityConfirmed)return 105;
            }
            await using var recover=new CoreClient(host,store,home);
            await recover.InitializeAsync(true,pre.Proof);
            if(recover.State.ActiveAccountID!=id || !recover.State.ActiveIdentityConfirmed ||
                !File.ReadAllBytes(file).SequenceEqual(bytes) || !pre.Preserved(id,recover.State.Accounts.Select(x=>x.Profile.Id)))return 106;
        }
        using(var locked=new FileStream(other,FileMode.Open,FileAccess.Read,FileShare.None)){
            File.WriteAllBytes(live,target);
            using var input=LoginInspector.Open(live);
            if(LoginInspector.Damaged(store,second) || LoginInspector.Inspect(input,store,false).RecoveryKey!=null)return 107;
            await using var blocked=new CoreClient(host,store,home);
            await blocked.InitializeAsync(true);
            if(blocked.State.ActiveIdentityConfirmed)return 119;
        }
        File.WriteAllBytes(live,original);
        if(!File.ReadAllBytes(other).SequenceEqual(target))return 120;
        foreach(bool changeList in new[]{true,false}){
            var before=File.ReadAllBytes(registry);
            var third=Guid.NewGuid();
            var thirdFile=Path.Combine(store,"accounts",third.ToString("D"),"auth.json");
            await using(var core=new CoreClient(host,store,home)){
                await core.InitializeAsync();
                var bound=LoginInspector.Evidence(store,second).Proof;
                if(changeList){
                    var list=JsonNode.Parse(before)!;
                    var extra=list["accounts"]![0]!.DeepClone();
                    extra["id"]=third;extra["accountID"]="third";
                    Directory.CreateDirectory(Path.GetDirectoryName(thirdFile)!);
                    File.WriteAllBytes(thirdFile,Broken(original,"account_id","third"));
                    list["accounts"]!.AsArray().Add(extra);
                    File.WriteAllBytes(registry,JsonSerializer.SerializeToUtf8Bytes(list));
                }else File.WriteAllBytes(other,original);
                var external=File.ReadAllBytes(registry);
                await core.RemoveAsync(second,false,bound);
                if(core.State.Error==null || !File.ReadAllBytes(registry).SequenceEqual(external) ||
                    !File.ReadAllBytes(other).SequenceEqual(changeList?target:original))return 108;
            }
            if(changeList){
                if(!LoginInspector.Saved(store,first,third) || !LoginInspector.Saved(store,first,second))return 117;
                File.Delete(thirdFile);Directory.Delete(Path.GetDirectoryName(thirdFile)!);
            }
            File.WriteAllBytes(registry,before);
            File.WriteAllBytes(other,target);
        }
        File.WriteAllBytes(other,target);
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Guard.Fixture=true;
            try{
                foreach(var id in new[]{second,first}){
                    var previousPoll=core.State.PollID;
                    Guard.Confirmed=true;
                    await core.CommandAsync("switch",id).WaitAsync(TimeSpan.FromSeconds(15));
                    if(previousPoll==Guid.Empty || core.State.PollID==previousPoll)return 118;
                    if(core.State.ActiveAccountID!=id || Guard.Closed || Guard.Confirmed)return 95;
                    using var file=LoginInspector.Open(live);
                    if(LoginInspector.Inspect(file,store,false).Active!=id)return 96;
                }
            }finally{Guard.Confirmed=false;Guard.Fixture=false;}
        }
        var cache=Path.Combine(store,"usage-cache-v2.json");
        var poll=Guid.NewGuid();
        var oldPoll=Guid.NewGuid();
        var stamp=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        void Cache(Guid tag)=>File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new[]{
            new {profileID=first,pollID=tag,fetchedAt=stamp,usage=new {remainingPercent=45,resetsAt=stamp.AddHours(2)}},
            new {profileID=second,pollID=oldPoll,fetchedAt=stamp,usage=new {remainingPercent=45,resetsAt=stamp.AddHours(2)}}
        }}));
        Cache(oldPoll);
        if(Bridge.CachedFor(poll,store).Count!=0)return 109;
        Cache(poll);
        if(!Bridge.CachedFor(poll,store).SetEquals([first]) || Bridge.CachedFor(Guid.NewGuid(),store).Count!=0)return 110;
        var sample=new {profileID=first,pollID=poll,fetchedAt=stamp,usage=new {remainingPercent=45,resetsAt=stamp.AddHours(2)}};
        var broken=new {profileID=second,pollID=poll,fetchedAt="broken",usage=sample.usage};
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new object[]{sample,broken}}));
        if(!Bridge.CachedFor(poll,store).SetEquals([first]))return 151;
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new object[]{sample,broken with {profileID=first}}}));
        if(Bridge.CachedFor(poll,store).Count!=0)return 152;
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new[]{sample,sample}}));
        if(Bridge.CachedFor(poll,store).Count!=0)return 141;
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new[]{sample with {usage=new {remainingPercent=120,resetsAt=stamp.AddHours(2)}}}}));
        if(Bridge.CachedFor(poll,store).Count!=0)return 142;
        var both=new {remainingPercent=37,resetsAt=stamp.AddDays(1),monthDays=30,
            monthRemainingPercent=77,monthResetsAt=stamp.AddDays(25)};
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new object[]{
            new {profileID=first,pollID=poll,fetchedAt=stamp,usage=both},
            new {profileID=second,pollID=poll,fetchedAt=stamp,usage=sample.usage}
        }}));
        var periods=new Dictionary<Guid,string?>{{first,"Free"},{second,"Free"}};
        if(!Bridge.CachedFor(poll,store,periods).SetEquals([first]))return 155;
        periods[second]="Pro";
        if(!Bridge.CachedFor(poll,store,periods).SetEquals([first,second]))return 156;
        Cache(oldPoll);
        if(Bridge.CachedFor(poll,store).Count!=0)return 111;
        File.WriteAllBytes(cache,JsonSerializer.SerializeToUtf8Bytes(new {entries=new[]{
            new {profileID=second,fetchedAt="2026-01-01T00:00:00Z",usage=new {remainingPercent=72,resetsAt="2026-01-02T00:00:00Z"}}
        }}));
        using(var held=LoginInspector.Open(registry)){
            await using var core=new CoreClient(host,store,home);
            await core.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await core.RemoveAsync(second,false,LoginInspector.Evidence(store,second).Proof).WaitAsync(TimeSpan.FromSeconds(15));
            if(core.State.Error==null || !File.Exists(other))return 90;
        }
        using(var doc=JsonDocument.Parse(File.ReadAllBytes(cache))){
            if(doc.RootElement.GetProperty("entries").GetArrayLength()!=1)return 91;
        }
        var folder=Path.GetDirectoryName(other)!;
        var nested=Directory.CreateDirectory(Path.Combine(folder,"nested")).FullName;
        var locks=new[]{Path.Combine(folder,"0000.tmp"),Path.Combine(folder,"zzzz.tmp"),Path.Combine(nested,"z.tmp")};
        foreach(var item in locks)File.WriteAllText(item,"fixture "+Path.GetFileName(item));
        string Tree()=>String.Join(";",Directory.GetFiles(folder,"*",SearchOption.AllDirectories).OrderBy(p=>p)
            .Select(p=>Path.GetRelativePath(folder,p)+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p)))));
        var tree=Tree();
        var beforeRemoval=File.ReadAllBytes(registry);
        foreach(var blocked in locks.Append(other)){
            await using var core=new CoreClient(host,store,home);
            await core.InitializeAsync();
            var proof=LoginInspector.Evidence(store,second).Proof;
            using(var held=new FileStream(blocked,FileMode.Open,FileAccess.Read,FileShare.Read)){
                await core.RemoveAsync(second,false,proof);
                if(core.State.Error==null)return 112;
            }
            if(Tree()!=tree || !File.ReadAllBytes(registry).SequenceEqual(beforeRemoval))return 143;
        }
        // Interrupted after staging but before commit: the next open must restore the complete tree.
        var stage=Path.Combine(store,"accounts",".desk-remove-"+second.ToString("D").ToUpperInvariant());
        File.WriteAllText(stage+".proof",LoginInspector.Evidence(store,second).Proof);
        Directory.Move(folder,stage);
        await using(var core=new CoreClient(host,store,home)){
            await core.InitializeAsync();
            if(Directory.Exists(stage) || Tree()!=tree || !LoginInspector.Saved(store,first,second))return 144;
        }
        if(File.Exists(stage+".proof"))return 145;
        var two=File.ReadAllBytes(registry);
        var oldCache=File.ReadAllBytes(cache);
        foreach(bool missing in new[]{true,false}){
            if(missing)File.Delete(other);else File.WriteAllText(other,"{}");
            using var input=LoginInspector.Open(live);
            if(LoginInspector.Inspect(input,store,false,second,key,true).Active!=first)return 113;
            await using(var core=new CoreClient(host,store,home)){
                await core.InitializeAsync();
                await core.RemoveAsync(second,false,LoginInspector.Evidence(store,second).Proof);
                if(core.State.Error==null || !File.ReadAllBytes(registry).SequenceEqual(two))return 114;
                await core.RemoveAsync(second,true,LoginInspector.Evidence(store,second).Proof);
                if(core.State.Accounts.Length!=1 || Directory.Exists(Path.GetDirectoryName(other)))return 115;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(other)!);
            File.WriteAllBytes(other,target);
            File.WriteAllBytes(registry,two);
            File.WriteAllBytes(cache,oldCache);
        }
        var future=JsonSerializer.SerializeToUtf8Bytes(new {schema=2,entries=new[]{sample}});
        File.WriteAllBytes(cache,future);
        await using(var blockedCache=new CoreClient(host,store,home)){
            await blockedCache.InitializeAsync();
            await blockedCache.RemoveAsync(second,false,LoginInspector.Evidence(store,second).Proof);
            if(blockedCache.State.Error!="Quota cache unavailable." || !File.ReadAllBytes(cache).SequenceEqual(future) ||
               !File.ReadAllBytes(registry).SequenceEqual(two) || !File.Exists(other))return 153;
        }
        var partial=JsonSerializer.SerializeToUtf8Bytes(new {entries=new object[]{
            new {profileID=first,fetchedAt="2026-01-01T00:00:00Z",usage=new {remainingPercent=45,resetsAt="2026-01-02T00:00:00Z"}},broken
        }});
        File.WriteAllBytes(cache,partial);
        await using(var retry=new CoreClient(host,store,home)){
            await retry.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(15));
            await retry.RemoveAsync(second,false,LoginInspector.Evidence(store,second).Proof).WaitAsync(TimeSpan.FromSeconds(15));
            if(retry.State.Accounts.Length!=1 || File.Exists(other))return 92;
        }
        using(var doc=JsonDocument.Parse(File.ReadAllBytes(cache))){
            var kept=doc.RootElement.GetProperty("entries");
            if(kept.GetArrayLength()!=1 || kept[0].GetProperty("profileID").GetGuid()!=first)return 93;
            if(!Directory.EnumerateFiles(store,"usage-cache.invalid-*.bak").Any(p=>File.ReadAllBytes(p).SequenceEqual(partial)))return 154;
        }
        Console.WriteLine("Host regression OK: preflight, post-close mutation, recovery, concurrent changes, cache, removal and rollback");
        return 0;
    }
}
