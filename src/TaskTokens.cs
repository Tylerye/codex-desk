using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Runtime.Serialization;

namespace HarnessPanel {
static partial class Counters {
    // Counter snapshots are cumulative for the conversation. The oldest sample
    // in this turn supplies the baseline immediately before its first call.
    internal sealed class TurnUsage {
        long? latest,earliest,baseline,firstCall;
        bool invalid;
        internal void Include(long? cumulative,long? call){
            if(!cumulative.HasValue || !call.HasValue || call<0 || cumulative<call){invalid=true;return;}
            if(cumulative==earliest){if(call!=firstCall)invalid=true;return;}
            if(baseline.HasValue && cumulative!=baseline){invalid=true;return;}
            if(!latest.HasValue)latest=cumulative;
            earliest=cumulative;firstCall=call;baseline=cumulative-call;
        }
        internal void Before(long? total,long? call){
            if(!total.HasValue || !call.HasValue || call<0 || total<call){invalid=true;return;}
            if(total==earliest && call==firstCall)baseline=total;
            else if(total!=baseline || total==earliest)invalid=true;
        }
        internal long? Result {
            get{return !invalid && latest>baseline?latest-baseline:null;}
        }
    }

    // Read only bounded blocks backwards. Overlap lets a counter straddle a
    // block boundary, even if the intervening non-counter lines are very large.
    internal static long? TaskTotal(string file,long length,DateTime modified,DateTime latest,DateTime since,DateTime now,Row recover=null){
        const int overlap=16384;
        var usage=new TurnUsage();
        bool seen=false,completed=false,before=false;
        Counter newest=null;
        DateTime measured=DateTime.MinValue;
        Func<long?> finish=()=>{
            if(!before || !seen || length!=new FileInfo(file).Length || File.GetLastWriteTimeUtc(file)!=modified)return null;
            var result=usage.Result;
            if(recover!=null && result.HasValue && newest!=null && newest.info.last_token_usage.input_tokens>0){
                recover.input=newest.info.last_token_usage.input_tokens;
                recover.cache=newest.info.last_token_usage.cached_input_tokens;
                if(newest.info.model_context_window>0)recover.window=newest.info.model_context_window;
                recover.time=measured;
            }
            return result;
        };
        try{
            lock(Tail)using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(stream.Length!=length || File.GetLastWriteTimeUtc(file)!=modified)return null;
                try{
                    long end=length;
                    while(end>0 && length-end<16*1024*1024){
                        long origin=Math.Max(0,end-(Tail.Length-overlap));
                        int needed=(int)Math.Min(length-origin,Tail.Length);
                        stream.Position=origin;
                        for(int used=0;used<needed;){
                            int count=stream.Read(Tail,used,needed-used);
                            if(count==0)return null;
                            used+=count;
                        }
                        int cursor=needed;
                        while(cursor>0){
                            int start=Array.LastIndexOf(Tail,(byte)10,cursor-1)+1;
                            int len=cursor-start;cursor=start-1;
                            if(origin+start>=end || start==0 && origin!=0 || len<Marker.Length || Tail[start]!=123)continue;
                            var m=Header.Match(Encoding.ASCII.GetString(Tail,start,Math.Min(180,len)));
                            if(!m.Success)continue;
                            DateTime stamp;
                            if(!DateTime.TryParse(m.Groups[1].Value,CultureInfo.InvariantCulture,
                                DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out stamp) ||
                                (!before && stamp<since) || stamp>now.AddSeconds(3))return null;
                            string kind=m.Groups[2].Value;
                            if(before && kind!="token_count")continue;
                            if(kind=="task_started"){
                                if(!seen)return null;
                                before=true;continue;
                            }
                            if(kind=="turn_aborted")return null;
                            if(kind=="task_complete"){
                                if(seen || completed)return null;
                                completed=true;continue;
                            }
                            if(!seen && (recover==null?stamp!=latest:!completed || stamp>latest) || len>overlap)return null;
                            int off=m.Value.IndexOf("\"payload\":",StringComparison.Ordinal)+10;
                            int tail=start+len-1;
                            if(Tail[tail]==13)tail--;
                            if(tail<=start+off || Tail[tail]!=125 || Tail[tail-1]!=125)return null;
                            Counter sample;
                            using(var data=new MemoryStream(Tail,start+off,tail-start-off,false))
                                sample=(Counter)Decoder.ReadObject(data);
                            if(sample==null || sample.info==null || sample.info.total_token_usage==null ||
                               sample.info.last_token_usage==null)return null;
                            if(before){
                                usage.Before(sample.info.total_token_usage.total_tokens,sample.info.last_token_usage.total_tokens);
                                return finish();
                            }
                            if(!seen){newest=sample;measured=stamp;}
                            usage.Include(sample.info.total_token_usage.total_tokens,sample.info.last_token_usage.total_tokens);
                            seen=true;
                        }
                        // The first byte may itself start a line. Include it in the preceding block.
                        if(origin==0)return finish();
                        end=origin+1;
                    }
                }finally{Array.Clear(Tail,0,Tail.Length);}
            }
        }catch(Exception e){
            if(!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException ||
                 e is InvalidOperationException || e is SerializationException || e is FormatException ||
                 e is OverflowException || e is System.Xml.XmlException))throw;
        }
        return null;
    }
}
}
