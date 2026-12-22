using System;
using System.IO;
namespace HarnessPanel {
static partial class Tests {
    static void CheckTaskTokens(){
        Func<int,int,int,string> count=(sec,total,call)=>Event("token_count",sec).Replace("\"token_count\"",
            "\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":"+total+"},\"last_token_usage\":{\"input_tokens\":10,\"total_tokens\":"+call+"}}");
        string file=Path.Combine(Path.GetTempPath(),"Desk-Task-"+Guid.NewGuid().ToString("N")+".jsonl");
        try{
            Func<string,long?> total=text=>{
                File.WriteAllText(file,text);
                var f=new FileInfo(file);
                return Counters.TaskTotal(file,f.Length,f.LastWriteTimeUtc,now.AddSeconds(-1),now.AddMinutes(-1),now);
            };
            string start=Event("task_started",-20);
            string earlier=Event("task_started",-38)+count(-31,900,900)+Event("task_complete",-30);
            string first=count(-15,1000,100);
            string last=count(-1,1234,234);
            string end=Event("task_complete",0);
            Check(total(earlier+start+first+Event("user_message",-10)+last+end)==334,"include steering within turn only");
            Check(total(start+first+first+last)==334,"deduplicate counters while running");
            Check(total(earlier+start+count(-1,1134,234)+end)==234,"single call");
            Check(total(earlier+start+last+end)==null,"gap before first call");
            string previous=Event("task_started",-38)+count(-31,900,300)+Event("task_complete",-30);
            string older=Event("task_started",-55)+count(-45,900,300)+Event("task_complete",-44);
            foreach(bool replay in new[]{false,true}){
                File.WriteAllText(file,older+Event("task_started",-10)+(replay?count(-6,900,300):"")+count(-1,940,40)+end);
                var info=new FileInfo(file);
                foreach(int seconds in new[]{20,60,8}){
                    var amount=Counters.TaskTotal(file,info.Length,info.LastWriteTimeUtc,now.AddSeconds(-1),now.AddSeconds(-seconds),now);
                    Check(amount==(seconds==8?(long?)null:40),"session boundary "+seconds+" replay="+replay);
                }
            }
            Check(total(previous+start+count(-5,900,300)+count(-1,940,40)+end)==40,"replayed previous snapshot");
            Check(total(previous+start+count(-1,900,300)+end)==null,"only replay");
            Check(total(previous+start+count(-1,900,60)+end)==null,"conflicting replay");
            Check(total(start+count(-5,900,30)+count(-1,900,60)+end)==null,"conflicting duplicate");
            Check(total(start+count(-5,11,11)+count(-1,43,32)+end)==43,"two calls");
            File.WriteAllText(file,start+first+last+new string('x',540000)+"\n"+end);
            var g=new FileInfo(file);
            var recovered=new Row();
            Check(Counters.TaskTotal(file,g.Length,g.LastWriteTimeUtc,now,now.AddMinutes(-1),now,recovered)==334 &&
                recovered.input==10 && recovered.time==now.AddSeconds(-1),"recover outside tail");
            Check(total(first+last+end)==null,"missing start hides estimate");
            Check(total(start+first+count(-1,10,10))==null,"reset hides estimate");
            Check(total(start+first+count(-1,1300,100))==null,"missing usage sample");
            Check(total(start+first+last+Event("turn_aborted",0))==null,"aborted turn");
            Check(total(start+first+last+end+start)==null,"new turn starts empty");
            Check(total(start+first+new string('x',1100000)+"\n"+last+end)==334,"cross several blocks");
            foreach(int shift in new[]{-160,-24,-3,-2,-1,0,1,2,3,30,160}){
                int gap=524288-16384-last.Length-end.Length-first.Length-1+shift;
                Check(total(start+first+new string('x',gap)+"\n"+last+end)==334,"split counter "+shift);
            }
        }finally{File.Delete(file);}
    }
}
}
