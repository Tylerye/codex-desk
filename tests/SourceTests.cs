using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace HarnessPanel {
static partial class Tests {
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_exec(IntPtr db,byte[] query,IntPtr callback,IntPtr context,IntPtr error);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);
    static void ExecuteTestSql(IntPtr db,string sql){
        if(sqlite3_exec(db,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=0)
            throw new Exception("fixture SQL");
    }
    static void LocalFixtures(string sample){
        var dir=Path.Combine(Path.GetTempPath(),"Desk-Unit-"+Guid.NewGuid().ToString("N"));
        var files=Path.Combine(dir,"sessions","2026","12","19");
        var path=Path.Combine(dir,"state_5.sqlite");
        string config=Path.Combine(dir,"local.json");
        var names=Enumerable.Range(0,12).Select(i=>Path.Combine(files,"rollout-2026-12-19T19-00-00-"+i+".jsonl")).ToArray();
        if(Directory.Exists(dir))throw new IOException();
        Directory.CreateDirectory(files);
        try{
            var settings=new DeskSettings();
            settings.accountGrid=false;settings.groupPlans=true;settings.accountOrder=2;settings.pollMinutes=5;
            settings.theme.primary="BB9911";settings.theme.font=2;settings.keys[1]="Ctrl+F9";settings.enabled[0]=true;
            settings.marks[1].own=true;settings.marks[1].color="010203";
            var selection=settings.For(aId);selection.chosen=DeskSettings.Opaque("thread1");
            selection.folded.Add(DeskSettings.Opaque("Project example"));
            Check(settings.Save(config),"write preferences");Check(settings.Save(config),"replace preferences");
            var fresh=DeskSettings.Load(config);
            Check(fresh.accountGrid==false && fresh.groupPlans && fresh.Order==2 && fresh.Minutes==5,"account presentation preferences round trip");
            var beforeLock=File.ReadAllBytes(config);
            DeskSettings blocked;
            using(var held=new FileStream(config,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                blocked=DeskSettings.Load(config);
                for(int repeat=0;repeat<3;repeat++)Check(!fresh.Save(config),"locked write refused");
            }
            blocked.left=19;
            Check(blocked.Unreadable && !blocked.Save(config) && beforeLock.SequenceEqual(File.ReadAllBytes(config)),"unreadable preferences protected");
            Check(Directory.GetFiles(dir,"local.json.*.tmp").Length==0,"no abandoned preference drafts");
            fresh.left=42;
            Check(fresh.Save(config) && beforeLock.SequenceEqual(File.ReadAllBytes(config+".bak")) && !settings.Save(config),"stale settings writer");
            fresh=DeskSettings.Load(config);
            string previous=Path.Combine(dir,"desk-v1.json"),next=Path.Combine(dir,"desk-v2.json");
            try{
                settings.pin=true;settings.warningPercent=20;
                Check(settings.Save(previous),"legacy options");
                var original=File.ReadAllBytes(previous);
                Check(DeskSettings.Load(next).pin && !File.Exists(next),"read only preference preview");
                var upgrade=DeskSettings.ReadSettings(next,true);
                Check(original.SequenceEqual(File.ReadAllBytes(next)),"first launch preserves full previous file");
                Check(upgrade.keys[1]=="Ctrl+F9" && upgrade.pin && upgrade.Warning==20,"migrate once");
                upgrade.theme.palette=7;upgrade.minimizeToTaskbar=upgrade.exitOnClose=upgrade.showOnStartup=true;
                Check(!upgrade.notifyTray && !upgrade.notifyLimit,"opt-in migration");
                upgrade.notifyLimit=upgrade.notifyTray=true;
                upgrade.For(aId).fiveAlert=12345;
                upgrade.checkUpdates=upgrade.trayExplained=true;upgrade.Expanded=SettingsSection.Startup;
                Check(upgrade.Save(next) && original.SequenceEqual(File.ReadAllBytes(previous)),"rollback retains old file");
                var old=DeskSettings.Load(previous);
                old.pin=false;Check(old.Save(previous),"old version saves again");
                var latest=DeskSettings.Load(next);
                Check(latest.notifyLimit && latest.notifyTray && latest.For(aId).fiveAlert==12345,"notification settings survive restart");
                Check(latest.theme.palette==7 && latest.pin && latest.keys[1]=="Ctrl+F9" && latest.Warning==20 &&
                    latest.minimizeToTaskbar && latest.exitOnClose && latest.showOnStartup && latest.checkUpdates &&
                    latest.trayExplained && latest.Expanded==SettingsSection.Startup,"v2 survives rollback and relaunch");
            }finally{File.Delete(previous);File.Delete(next);}
            Check(fresh.keys[1]=="Ctrl+F9" && fresh.enabled[0] && fresh.marks[1].color=="010203" &&
                fresh.theme.primary=="BB9911" && fresh.For(aId).chosen==selection.chosen,"roundtrip");
            Check(!File.ReadAllText(config).Contains("Project example") && fresh.For(bId).chosen==null,"no titles / scoped state");
            fresh.keys[0]=fresh.keys[1];Check(!fresh.Save(config),"corrupt settings rejected");
            File.WriteAllText(config,"{}");Check(DeskSettings.Load(config).enabled.All(v=>!v) && !DeskSettings.Load(config).Save(config) && File.ReadAllText(config)=="{}","safe defaults");
            IntPtr db;
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,6,IntPtr.Zero)!=0)throw new IOException();
            try{
                ExecuteTestSql(db,@"CREATE TABLE threads(id TEXT,rollout_path TEXT,name TEXT,title TEXT,model TEXT,
                  reasoning_effort TEXT,cwd TEXT,project_id TEXT,originator TEXT,archived INTEGER,creator_account_id TEXT,updated_at INTEGER);
                  CREATE TABLE projects(id TEXT,name TEXT);
                  CREATE TABLE project_roots(project_id TEXT,path TEXT);
                  INSERT INTO projects VALUES ('1','Root'),('2','Nested'),('3','Same name');
                  INSERT INTO project_roots VALUES ('1','D:\Sandbox'),('2','D:\Sandbox\Inner');");
                long time=(long)(now-new DateTime(1970,1,1)).TotalSeconds;
                for(int i=0;i<names.Length;i++){
                    var folder=i==2?@"D:\Sandbox2":@"D:\Sandbox\inner\work";
                    ExecuteTestSql(db,"INSERT INTO threads VALUES ('"+i+"','"+names[i].Replace("'","''")+"',"+
                        (i==3?"NULL":"'Chat "+i+"'")+",'Title','gpt-6.3-astra','medium','"+folder+"',"+
                        (i==0?"'3'":"NULL")+",'Codex Desktop',0,'creator',"+(time-i)+")");
                    File.WriteAllText(names[i],Event("task_started",-10)+sample);
                    File.SetLastWriteTimeUtc(names[i],now);
                }
            }finally{sqlite3_close(db);}
            var since=now.AddMinutes(-2);
            var reader=new Source.Reader();
            var s=reader.Read(dir,since,now,null);
            Check(s.quota==null,"unattributed chat events cannot become workspace quotas");
            Check(s.rows.Count==8 && reader.FilesRead==8,"bounded reads");
            Check(s.rows.Single(x=>x.id=="0").project=="Same name","project id has precedence");
            Check(s.rows.Single(x=>x.id=="1").project=="Nested","longest matching root");
            Check(s.rows.Single(x=>x.id=="2").project=="Без проекта","path boundary");
            Check(s.rows.Single(x=>x.id=="3").title=="Title","fallback title");
            Check(s.rows.All(x=>x.effort=="Medium" && x.model=="GPT-6.3 Astra"),"metadata");
            s=reader.Read(dir,since,now,"0");Check(s.rows.Count==12 && reader.FilesRead==12,"rotate beyond eight");
            s=reader.Read(dir,since,now,"0");Check(reader.FilesRead==12,"unchanged tails skipped");
            var state=new DeskState();state.Apply(s,new Selection());
            state.chosen="0";
            File.AppendAllText(names[0],Event("task_complete",-1));
            s=reader.Read(dir,since,now,"0");state.Apply(s,new Selection());
            Check(reader.FilesRead==13 && state.Selected.finished && state.Selected.input==100,"selected completed with active neighbors");
            s=reader.Read(dir,since,now.AddMinutes(9),"0");
            Check(s.rows.Count==12 && s.rows.Single(x=>x.id=="0").finished && s.rows.Any(x=>x.quiet),"quiet vs finished");
            s=reader.Read(dir,since,now.AddMinutes(15),"0");
            Check(s.rows.Count==0 && s.status==Source.Waiting,"15 minutes hides stale rows including the selection");
            File.WriteAllText(names[0],Event("task_started",0));
            s=reader.Read(dir,since,now,"0");
            Check(s.rows.Single(x=>x.id=="0").input==null,"truncated new turn");
            File.AppendAllText(names[0],Event("turn_aborted",1));
            s=reader.Read(dir,since,now.AddSeconds(1),"0");
            Check(s.rows.Single(x=>x.id=="0").aborted,"cancelled turn");
            s=new Source.Reader().Read(dir,now.AddSeconds(2),now.AddSeconds(3),"0");
            Check(s.rows.Count==0,"no prior session rows");
            var task=sample.Replace("\"last_token_usage\":{\"input_tokens\":100",
                "\"total_token_usage\":{\"total_tokens\":500},\"last_token_usage\":{\"total_tokens\":134,\"input_tokens\":100");
            File.WriteAllText(names[0],Event("task_started",-10)+task+Event("task_complete",-1));
            var completed=new Source.Reader().Read(dir,since,now,"0");
            Check(completed.rows.Single(x=>x.id=="0").taskTokens==134,"task total attaches only to selected chat");
            File.WriteAllText(names[0],Event("task_started",-10)+task+new string('x',540000)+"\n"+Event("task_complete",-1));
            var deep=new Source.Reader().Read(dir,since,now,"0").rows.Single(x=>x.id=="0");
            Check(deep.finished && deep.taskTokens==134 && deep.input==100,"completed turn with long tail");
            var quota=new Snapshot();quota.MergeQuota(new Row{time=now,five=0});
            quota.MergeQuota(new Row{time=now.AddSeconds(-1),week=55,five=80});
            Check(quota.quota.five==0 && quota.quota.week==55,"independent windows");
        }finally{
            foreach(string file in names)File.Delete(file);
            File.Delete(config);File.Delete(config+".bak");File.Delete(Path.Combine(dir,"desk-v1.json.bak"));File.Delete(Path.Combine(dir,"desk-v2.json.bak"));File.Delete(path);
            for(string p=files;p!=dir;p=Path.GetDirectoryName(p))Directory.Delete(p,false);
            Directory.Delete(dir,false);
        }
    }
}
}
